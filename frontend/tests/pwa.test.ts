// @vitest-environment node
import { expect, it } from 'vitest'
import { runInNewContext } from 'node:vm'
import { workerSource } from '../build/pwa.js'

it('never intercepts private APIs, auth, non-GET or cross-origin requests and caches only static shell assets', async () => {
  const handlers = new Map<string, (event: { request: { url: string; method: string; mode?: string }; respondWith: (p: Promise<unknown>) => void }) => void>()
  const requests: string[] = []
  const self = { location: { origin: 'https://medipos.test' }, addEventListener: (name: string, fn: (event: { request: { url: string; method: string; mode?: string }; respondWith: (p: Promise<unknown>) => void }) => void) => handlers.set(name, fn) }
  const fetcher = (r: { url: string }) => { requests.push(r.url); return Promise.resolve('network') }
  runInNewContext(workerSource(['/index.html', '/assets/app-HASH.js'], 'test'), { self, URL, fetch: fetcher, caches: { open: async () => ({ match: async () => 'shell' }) } })
  let intercepted = 0
  const respondWith = () => { intercepted++ }
  for (const path of ['/api/me/tenants', '/auth/me', '/auth/google/callback', '/platform/tenants', '/health/ready', '/openapi/v1.json', '/API/me/tenants', '/AUTH/me', '/%61pi/me/tenants', '/auth%2fme', '/%2Fapi/me/tenants', '/unknown-target', '/boticas/not-a-uuid/sucursales']) handlers.get('fetch')!({ request: { url: 'https://medipos.test' + path, method: 'GET', mode: 'navigate' }, respondWith })
  handlers.get('fetch')!({ request: { url: 'https://other.test/assets/app-HASH.js', method: 'GET' }, respondWith })
  handlers.get('fetch')!({ request: { url: 'https://medipos.test/assets/app-HASH.js', method: 'POST' }, respondWith })
  expect(intercepted).toBe(0); expect(requests).toEqual([])
  handlers.get('fetch')!({ request: { url: 'https://medipos.test/assets/app-HASH.js', method: 'GET' }, respondWith })
  expect(intercepted).toBe(1)
})

it('falls back to the static shell only on unreachable application navigation and preserves HTTP denials', async () => {
  type Request = { url: string; method: string; mode: 'navigate' }
  type FetchEvent = { request: Request; respondWith: (response: Promise<unknown>) => void }
  let handle!: (event: FetchEvent) => void
  let online = true
  const denied = new Response('denied', { status: 403 })
  const cacheReads: string[] = []
  const self = { location: { origin: 'https://medipos.test' }, addEventListener: (name: string, fn: typeof handle) => { if (name === 'fetch') handle = fn } }
  runInNewContext(workerSource(['/index.html'], 'test'), {
    self, URL, Response,
    fetch: async () => { if (!online) throw new TypeError('Synthetic offline'); return denied },
    caches: { open: async () => ({ match: async (path: string) => { cacheReads.push(path); return 'shell' } }) },
  })
  const navigate = (path: string) => {
    let result: Promise<unknown> | undefined
    handle({ request: { url: self.location.origin + path, method: 'GET', mode: 'navigate' }, respondWith: response => { result = response } })
    return result
  }
  const branch = '/boticas/00000000-0000-0000-0000-000000000001/sucursales/00000000-0000-0000-0000-000000000002'
  expect(await navigate(branch + '/ventas')).toBe(denied)
  expect(cacheReads).toEqual([])
  online = false
  expect(await navigate('/contingencia')).toBe('shell')
  expect(await navigate(branch + '/transferencias/sencillo')).toBe('shell')
  expect(await navigate(branch + '//ventas')).toBeUndefined()
  expect(cacheReads).toEqual(['/index.html', '/index.html'])
})
