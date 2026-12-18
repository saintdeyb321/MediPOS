import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { id, json, mountOperation, operationServer, workspace } from '../../test/operations'
import { ApiError, HttpClient } from '../../shared/api/http'
import { saveTenantExport, tenantExport } from './api'
import { OwnerExportSection } from './index'
import { TenantExportPanel } from './TenantExportPanel'
import type { TenantExportCapability } from './TenantExportPanel'

const root = '/api/tenants/' + workspace.tenantId + '/branches/' + workspace.branchId + '/exports/'
const requestId = id(600)
const cap: TenantExportCapability = {
  userId: workspace.session.userId, membershipId: workspace.access.membershipId,
  tenantId: workspace.tenantId, branchId: workspace.branchId, formats: ['structure', 'commercial-parts'],
}
const fakeZip = new Uint8Array(32)
fakeZip.set([0x50, 0x4b, 3, 4])
async function sha(bytes: Uint8Array<ArrayBuffer>) {
  const digest = await crypto.subtle.digest('SHA-256', bytes)
  return Array.from(new Uint8Array(digest), value => value.toString(16).padStart(2, '0')).join('')
}
const media = (bytes: Uint8Array<ArrayBuffer>, type: string) => new Response(bytes, { headers: { 'Content-Type': type } })
const scopeKey = 'medipos-tenant-export-v1/' + [cap.userId, cap.membershipId, cap.tenantId, cap.branchId].join('/')

beforeEach(async () => {
  sessionStorage.clear()
  const { webcrypto } = await vi.importActual<{ webcrypto: Crypto }>('node:crypto')
  vi.stubGlobal('crypto', webcrypto)
})
afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
  sessionStorage.clear()
})

it.each(['flags off', 'another branch', 'worker'])('issues no export call with %s', mode => {
  const fake = operationServer()
  const capability = mode === 'flags off' ? null : mode === 'another branch' ? { ...cap, branchId: id(6) } : cap
  mountOperation(fake, <TenantExportPanel capability={capability} />, '', {
    ...workspace, access: { ...workspace.access, role: mode === 'worker' ? 'cashier' : 'owner' },
  })
  expect(screen.queryByRole('button', { name: 'Solicitar exportación' })).not.toBeInTheDocument()
  expect(fake.fetcher).not.toHaveBeenCalled()
})

it.each(['owner', 'empty', 'other membership', '404', '403'] as const)('uses real capability delivery as the only source of formats (%s)', async scenario => {
  const fake = operationServer()
  fake.fetcher.mockImplementation(async () => {
    if (scenario === '403' || scenario === '404') return json({ code: 'synthetic.denied' }, Number(scenario))
    return json({ ...cap, membershipId: scenario === 'other membership' ? id(890) : cap.membershipId, formats: scenario === 'empty' ? [] : cap.formats })
  })
  mountOperation(fake, <OwnerExportSection />)
  if (scenario === 'owner') expect(await screen.findByRole('button', { name: 'Solicitar exportación' })).toBeEnabled()
  else if (scenario === 'empty' || scenario === 'other membership') {
    await waitFor(() => expect(fake.fetcher).toHaveBeenCalledTimes(1))
    expect(screen.queryByRole('heading', { name: 'Exportación del negocio' })).not.toBeInTheDocument()
  } else {
    await waitFor(() => expect(fake.fetcher).toHaveBeenCalledTimes(1))
    expect(screen.queryByRole('button', { name: 'Solicitar exportación' })).not.toBeInTheDocument()
  }
  expect(fake.fetcher.mock.calls[0]?.[0]).toBe(root + 'capabilities')
  expect(fake.writes()).toHaveLength(0)
})

it('persists the original commitment before POST and recovers only that ID after reload', async () => {
  const fake = operationServer()
  const original = fake.fetcher.getMockImplementation()!
  let intent = ''
  fake.fetcher.mockImplementation(async (path, init) => {
    if (path === root + 'structure' && init?.method === 'POST') {
      const headers = new Headers(init.headers)
      intent = headers.get('Idempotency-Key')!
      expect(headers.get('X-CSRF-TOKEN')).toBeTruthy()
      expect(headers.get('X-MediPOS-Branch')).toBe(cap.branchId)
      expect(init.body).toBeUndefined()
      expect(init.cache).toBe('no-store')
      expect(JSON.parse(sessionStorage.getItem(scopeKey)!)).toEqual({ requestId: intent, format: 'structure' })
      throw new TypeError('Synthetic lost response')
    }
    if (path === root + 'structure/' + intent) return media(fakeZip, 'application/zip')
    return original(path, init)
  })
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
  const url = vi.fn(() => 'blob:synthetic-tenant-export')
  const revoke = vi.fn()
  vi.stubGlobal('URL', Object.assign(class extends URL {}, { createObjectURL: url, revokeObjectURL: revoke }))
  const first = mountOperation(fake, <TenantExportPanel capability={cap} />)
  fireEvent.click(screen.getByRole('button', { name: 'Solicitar exportación' }))
  await screen.findByRole('heading', { name: 'No pudimos entregar el archivo original' })
  expect(fake.writes()).toHaveLength(1)
  expect(url).not.toHaveBeenCalled()
  first.unmount()
  const second = mountOperation(fake, <TenantExportPanel capability={cap} />)
  fireEvent.click(screen.getByRole('button', { name: 'Consultar exportación original' }))
  await screen.findByText('Descarga solicitada.')
  expect(fake.writes()).toHaveLength(1)
  expect(fake.fetcher.mock.calls.filter(([path]) => path === root + 'structure/' + intent)).toHaveLength(1)
  expect(click).toHaveBeenCalledTimes(1)
  expect(sessionStorage.getItem(scopeKey)).toContain(intent)
  expect(screen.queryByRole('button', { name: 'Solicitar exportación' })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Confirmar que recibí el archivo' }))
  expect(sessionStorage.getItem(scopeKey)).toBeNull()
  second.unmount()
  expect(revoke).toHaveBeenCalledWith('blob:synthetic-tenant-export')
})

it('keeps a denied recovery scoped to the same intent and refuses further delivery', async () => {
  const fake = operationServer()
  sessionStorage.setItem(scopeKey, JSON.stringify({ requestId, format: 'commercial-parts' }))
  fake.fetcher.mockImplementation(async () => json({ code: 'export.authority_changed' }, 403))
  mountOperation(fake, <TenantExportPanel capability={cap} />)
  const button = screen.getByRole('button', { name: 'Consultar exportación original' })
  fireEvent.click(button)
  await screen.findByRole('heading', { name: 'No pudimos entregar el archivo original' })
  expect(button).toBeDisabled()
  expect(fake.fetcher).toHaveBeenCalledTimes(1)
  expect(String(fake.fetcher.mock.calls[0]?.[0])).toBe(root + 'commercial-parts/' + requestId)
  expect(sessionStorage.getItem(scopeKey)).toContain(requestId)
})

it.each(['complete', 'order', 'part hash', 'archive hash', 'expired', 'too large', 'denied part'])('checks %s multipart delivery', async scenario => {
  const first = new Uint8Array(1024 * 1024)
  first.set(fakeZip)
  const tail = new Uint8Array([2, 5, 8])
  const all = new Uint8Array(first.length + tail.length)
  all.set(first)
  all.set(tail, first.length)
  const parts = [
    { number: 1, bytes: first.length, sha256: await sha(first) },
    { number: 2, bytes: tail.length, sha256: await sha(tail) },
  ]
  if (scenario === 'order') parts.reverse()
  if (scenario === 'part hash') parts[1]!.sha256 = '0'.repeat(64)
  if (scenario === 'too large') {
    parts.splice(0, 2, ...Array.from({ length: 33 }, (_, index) => ({ number: index + 1, bytes: first.length, sha256: '0'.repeat(64) })))
  }
  const manifest = {
    version: 1, bytes: parts.reduce((total, part) => total + part.bytes, 0),
    expiresAt: scenario === 'expired' ? '2020-01-01T00:00:00Z' : '2099-01-01T00:00:00Z',
    sha256: scenario === 'archive hash' ? '0'.repeat(64) : await sha(all), parts,
  }
  const original = root + 'commercial-parts/' + requestId
  const transport = vi.fn<typeof fetch>().mockImplementation(async path => {
    if (path === original) return json(manifest)
    if (path === original + '/parts/1') return media(first, 'application/octet-stream')
    if (path === original + '/parts/2' && scenario === 'denied part') return json({ code: 'export.authority_changed' }, 403)
    return media(tail, 'application/octet-stream')
  })
  const delivery = tenantExport(new HttpClient(transport), workspace, 'commercial-parts', requestId, false, new AbortController().signal)
  if (scenario === 'complete') {
    const result = await delivery
    expect(result.verified).toBe(true)
    expect(await sha(result.bytes)).toBe(await sha(all))
  } else {
    const code = { expired: 'export.unavailable', 'too large': 'export.browser_limit', 'denied part': 'export.authority_changed' }[scenario as 'expired' | 'too large' | 'denied part'] ?? 'export.integrity'
    await expect(delivery).rejects.toMatchObject({ code })
  }
  expect(transport.mock.calls.map(([path]) => path)).toEqual(
    ['order', 'expired', 'too large'].includes(scenario) ? [original] : [original, original + '/parts/1', original + '/parts/2'],
  )
  expect(transport.mock.calls.every(([, opts]) => opts?.method === 'GET' && opts.cache === 'no-store')).toBe(true)
})

it('stops over-limit binary reads even when the body has no Content-Length', async () => {
  const fetcher = vi.fn<typeof fetch>().mockResolvedValue(media(fakeZip, 'application/zip'))
  await expect(new HttpClient(fetcher).request(root + 'structure/' + requestId, {
    binary: { mediaType: 'application/zip', maxBytes: 4 },
  })).rejects.toMatchObject({ code: 'client.unexpected_response' })
  expect(fetcher).toHaveBeenCalledTimes(1)
})

it('aborts a suppressed delivery on workspace change and preserves the original request in its own scope', async () => {
  const fake = operationServer()
  sessionStorage.setItem(scopeKey, JSON.stringify({ requestId, format: 'structure' }))
  let finish!: (response: Response) => void
  const response = new Promise<Response>(resolve => { finish = resolve })
  fake.fetcher.mockImplementation(() => response)
  const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
  const view = mountOperation(fake, <TenantExportPanel capability={cap} />)
  fireEvent.click(screen.getByRole('button', { name: 'Consultar exportación original' }))
  await waitFor(() => expect(fake.fetcher).toHaveBeenCalledTimes(1))
  const requestSignal = fake.fetcher.mock.calls[0]?.[1]?.signal
  view.changeContext({ ...workspace, branchId: id(8) })
  expect(requestSignal?.aborted).toBe(true)
  finish(media(fakeZip, 'application/zip'))
  expect(click).not.toHaveBeenCalled()
  expect(sessionStorage.getItem(scopeKey)).toContain(requestId)
})


it.each(['complete', 'corrupt-tail', 'revoked-before-commit', 'cancelled'])('streams a 33 MiB original to a transactional sink (%s)', async scenario => {
  const { createHash } = await vi.importActual<{ createHash: (algorithm: string) => { update: (bytes: Uint8Array) => unknown; digest: (encoding: 'hex') => string } }>('node:crypto')
  const part = new Uint8Array(1024 * 1024)
  part.set([0x50, 0x4b, 3, 4])
  const sha256 = await sha(part)
  const reference = createHash('sha256')
  const parts = Array.from({ length: 33 }, (_, index) => {
    reference.update(part)
    return { number: index + 1, bytes: part.length, sha256 }
  })
  const manifest = { version: 1, expiresAt: '2099-01-01T00:00:00Z', bytes: part.length * parts.length, sha256: reference.digest('hex'), parts }
  const original = root + 'commercial-parts/' + requestId
  const http = new HttpClient(vi.fn())
  const request = vi.spyOn(http, 'request').mockImplementation(async path => {
    if (path === original) {
      if (scenario === 'revoked-before-commit' && close.mock.calls.length === 0 && write.mock.calls.length === 33)
        throw new ApiError(403, 'access.member_denied')
      return Uint8Array.from(new TextEncoder().encode(JSON.stringify(manifest)))
    }
    if (scenario === 'corrupt-tail' && path === original + '/parts/33') return new Uint8Array(part.length)
    return part
  })
  const controller = new AbortController()
  const write = vi.fn(async (bytes: Uint8Array) => {
    expect(bytes).toHaveLength(part.length)
    if (scenario === 'cancelled') controller.abort()
  })
  const close = vi.fn(async () => {})
  const abort = vi.fn(async () => {})
  const file = { createWritable: async () => ({ write, close, abort }) } as unknown as FileSystemFileHandle
  const delivery = saveTenantExport(http, workspace, requestId, false, controller.signal, file)
  if (scenario === 'complete') {
    await expect(delivery).resolves.toEqual({ bytes: null, expiresAt: manifest.expiresAt })
    expect(write).toHaveBeenCalledTimes(33)
    expect(close).toHaveBeenCalledTimes(1)
    expect(abort).not.toHaveBeenCalled()
    expect(request.mock.calls.at(-1)?.[0]).toBe(original)
  } else {
    await expect(delivery).rejects.toBeDefined()
    expect(close).not.toHaveBeenCalled()
    expect(abort).toHaveBeenCalledTimes(1)
  }
  expect(request.mock.calls.every(([path, options]) => path.startsWith(original) && options?.method === undefined)).toBe(true)
}, 15_000)
