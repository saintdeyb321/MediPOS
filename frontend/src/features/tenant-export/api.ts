import { array, branchPath, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope } from '../../shared/api/contracts'
import { parseExactJson } from '../../shared/api/exactJson'
import { ApiError, HttpClient } from '../../shared/api/http'
import { ArchiveSha256 } from './archiveSha256'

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
// Fallback for browsers without a native transactional download target.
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
  if (manifest.bytes < 22 || manifest.bytes > maxParts * partSize) throw integrityError()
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

  const result = await multipart(http, original, path, request, signal)
  return { bytes: result.bytes!, expiresAt: result.expiresAt, verified: true }
}

export async function saveTenantExport(http: HttpClient, scope: BranchScope, requestId: string, create: boolean,
  signal: AbortSignal, file: FileSystemFileHandle) {
  const root = branchPath(scope) + '/exports/commercial-parts'
  const original = root + '/' + uuid(requestId)
  const request = create ? { method: 'POST' as const, intention: { id: requestId, branchId: scope.branchId }, timeoutMs: 60_000 } : {}
  return multipart(http, original, create ? root : original, request, signal, file)
}

async function multipart(http: HttpClient, original: string, path: string, options: Parameters<HttpClient['request']>[1],
  signal: AbortSignal, file?: FileSystemFileHandle) {
  const manifestAt = async (address: string, request?: Parameters<HttpClient['request']>[1]) =>
    validateManifest(await http.request(address, { ...request, signal, binary: { mediaType: 'application/json', maxBytes: 64 * 1024 } }))
  const manifest = await manifestAt(path, options)
  const ensureUnexpired = () => {
    signal.throwIfAborted()
    if (Date.now() >= Date.parse(manifest.expiresAt)) throw new ApiError(404, 'export.unavailable')
  }
  ensureUnexpired()
  if (!file && manifest.bytes > browserExportLimit) throw new ApiError(0, 'export.browser_limit')
  const bytes = file ? null : new Uint8Array(manifest.bytes)
  const hash = new ArchiveSha256()
  let writer: FileSystemWritableFileStream | undefined
  let offset = 0
  try {
    for (const part of manifest.parts) {
      ensureUnexpired()
      const raw = await http.request(original + '/parts/' + part.number, {
        signal, binary: { mediaType: 'application/octet-stream', maxBytes: part.bytes },
      })
      if (!(raw instanceof Uint8Array) || raw.length !== part.bytes) throw integrityError()
      const chunk = new Uint8Array(raw)
      await verifyDigest(chunk, part.sha256, signal)
      if (offset === 0) checkZip(chunk)
      hash.update(chunk)
      if (bytes) bytes.set(chunk, offset)
      if (file) {
        writer ??= await file.createWritable({ keepExistingData: false })
        ensureUnexpired()
        await writer.write(chunk)
      }
      offset += chunk.length
    }
    if (offset !== manifest.bytes || hash.digest() !== manifest.sha256.toLowerCase()) throw integrityError()
    ensureUnexpired()
    if (writer) {
      // The same original must still be deliverable before committing the local file.
      const current = await manifestAt(original)
      if (current.sha256 !== manifest.sha256 || current.bytes !== manifest.bytes || current.expiresAt !== manifest.expiresAt)
        throw integrityError()
      ensureUnexpired()
      await writer.close()
      writer = undefined
    }
    return { bytes, expiresAt: manifest.expiresAt }
  } finally {
    if (writer) {
      try { await writer.abort() } catch { /* The browser retains the preexisting target on abort. */ }
    }
  }
}
