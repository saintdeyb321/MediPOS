import { array, branchPath, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope } from '../../shared/api/contracts'
import { parseExactJson } from '../../shared/api/exactJson'
import { ApiError, HttpClient } from '../../shared/api/http'

export const exportFormats = ['structure', 'commercial', 'commercial-parts'] as const
export type ExportFormat = typeof exportFormats[number]

const capabilityDecoder = object({
  userId: uuid, membershipId: uuid, tenantId: uuid, branchId: uuid, formats: array(oneOf(...exportFormats)),
})
export type TenantExportCapability = Omit<ReturnType<typeof capabilityDecoder>, 'formats'> & { formats: readonly ExportFormat[] }

export async function readExportCapability(http: HttpClient, scope: BranchScope, signal: AbortSignal) {
  return capabilityDecoder(await http.request(branchPath(scope) + '/exports/capabilities', { signal }))
}
const partSize = 1024 * 1024
const maxParts = 128
// SubtleCrypto verifies the complete archive in memory. Leave larger deliveries
// for a bounded streaming client rather than exposing a partial download.
export const browserExportLimit = 32 * partSize

const partDecoder = object({ number: uint, bytes: uint, sha256: text })
const manifestDecoder = object({ version: uint, expiresAt: utc, bytes: uint, sha256: text, parts: array(partDecoder) })
type Manifest = ReturnType<typeof manifestDecoder>
const digestPattern = /^[a-f0-9]{64}$/i
const integrityError = () => new ApiError(0, 'export.integrity')

function validateManifest(raw: unknown) {
  let manifest: Manifest
  try {
    if (!(raw instanceof Uint8Array)) throw integrityError()
    manifest = manifestDecoder(parseExactJson(new TextDecoder('utf-8', { fatal: true }).decode(raw)))
  } catch { throw integrityError() }
  if (manifest.version !== 1 || !manifest.parts.length || manifest.parts.length > maxParts ||
    !digestPattern.test(manifest.sha256) ||
    manifest.parts.some((part, index) => part.number !== index + 1 || part.bytes < 1 || part.bytes > partSize ||
      index < manifest.parts.length - 1 && part.bytes !== partSize || !digestPattern.test(part.sha256)) ||
    manifest.parts.reduce((total, part) => total + part.bytes, 0) !== manifest.bytes) throw integrityError()
  if (manifest.bytes > browserExportLimit) throw new ApiError(0, 'export.browser_limit')
  return manifest
}

async function verifyDigest(bytes: Uint8Array<ArrayBuffer>, expected: string, signal: AbortSignal) {
  signal.throwIfAborted()
  const hash = new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))
  signal.throwIfAborted()
  const actual = Array.from(hash, byte => byte.toString(16).padStart(2, '0')).join('')
  if (actual !== expected.toLowerCase()) throw integrityError()
}

function checkZip(bytes: Uint8Array) {
  if (bytes.length < 22 || bytes[0] !== 0x50 || bytes[1] !== 0x4b || bytes[2] !== 3 || bytes[3] !== 4) throw integrityError()
}

export async function tenantExport(
  http: HttpClient, scope: BranchScope, format: ExportFormat, requestId: string, create: boolean, signal: AbortSignal,
) {
  const root = branchPath(scope) + '/exports/' + format
  const original = root + '/' + uuid(requestId)
  const path = create ? root : original
  const request = create ? {
    method: 'POST' as const, intention: { id: requestId, branchId: scope.branchId }, timeoutMs: 60_000,
  } : {}
  if (format !== 'commercial-parts') {
    const raw = await http.request(path, {
      ...request, signal, binary: { mediaType: 'application/zip', maxBytes: 8 * partSize },
    })
    if (!(raw instanceof Uint8Array)) throw integrityError()
    checkZip(raw)
    return { bytes: new Uint8Array(raw), expiresAt: null, verified: false }
  }

  const manifest = validateManifest(await http.request(path, {
    ...request, signal, binary: { mediaType: 'application/json', maxBytes: 64 * 1024 },
  }))
  const ensureUnexpired = () => {
    // Local time may only stop the download. The server checks expiry and
    // authority again for the manifest and each part.
    if (Date.now() >= Date.parse(manifest.expiresAt)) throw new ApiError(404, 'export.unavailable')
  }
  ensureUnexpired()
  const bytes = new Uint8Array(manifest.bytes)
  let offset = 0
  for (const part of manifest.parts) {
    ensureUnexpired()
    const raw = await http.request(original + '/parts/' + part.number, {
      signal, binary: { mediaType: 'application/octet-stream', maxBytes: part.bytes },
    })
    if (!(raw instanceof Uint8Array) || raw.length !== part.bytes) throw integrityError()
    await verifyDigest(new Uint8Array(raw), part.sha256, signal)
    bytes.set(raw, offset)
    offset += raw.length
  }
  await verifyDigest(bytes, manifest.sha256, signal)
  ensureUnexpired()
  checkZip(bytes)
  return { bytes, expiresAt: manifest.expiresAt, verified: true }
}
