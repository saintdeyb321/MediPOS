import { IDBFactory } from 'fake-indexeddb'
import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { MemoryRouter } from 'react-router'
import { RuntimeProvider } from '../../app/providers/runtime'
import { AppRoutes } from '../../app/router/routes'
import { checkoutStorageKey } from '../../shared/api/posOffline'
import { ApiError, HttpClient } from '../../shared/api/http'
import { createMediPosService } from '../access'
import { offlinePosPath } from './integratedPosControls'
import { offlineStorage } from './storage'
import { id, item, lease } from './offline.test.support'
import { queuePosOfflineSale } from './workflow'

beforeEach(() => {
  vi.stubEnv('VITE_MB03_POS_OFFLINE', 'true')
  vi.stubEnv('VITE_MB02_DIRECT_POSTING', 'true')
  vi.stubGlobal('indexedDB', new IDBFactory())
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator), {
    locks: { request: async (_: string, _options: unknown, run: (lock: object) => Promise<unknown>) => run({}) },
  }))
})
afterEach(() => { vi.unstubAllEnvs(); vi.unstubAllGlobals(); localStorage.clear() })

function runtime() {
  const fetcher = vi.fn<typeof fetch>().mockRejectedValue(new TypeError('Synthetic transport loss'))
  const http = new HttpClient(fetcher)
  return { fetcher, http, service: createMediPosService(http), preview: false }
}

const path = '/boticas/' + id(2) + '/sucursales/' + id(3)
it('admits only the bare canonical POS on proven transport loss and with both flags', () => {
  const lost = new ApiError(0, 'client.network_error')
  expect(offlinePosPath(path + '/ventas', '', lost)).toEqual({ tenantId: id(2), branchId: id(3) })
  expect(offlinePosPath(path + '/inventario', '', lost)).toBeNull()
  expect(offlinePosPath(path + '/ventas', '?confirmPending=1', lost)).toBeNull()
  for (const status of [401, 403, 409, 429, 503]) expect(offlinePosPath(path + '/ventas', '', new ApiError(status, 'client.network_error'))).toBeNull()
  expect(offlinePosPath(path + '/ventas', '', new ApiError(0, 'client.timeout'))).toBeNull()
  vi.stubEnv('VITE_MB03_POS_OFFLINE', 'false')
  expect(offlinePosPath(path + '/ventas', '', lost)).toBeNull()
})

it('loads POS on the original route, stores only a confirmed intent, and recovers the same event after F5', async () => {
  const l = lease()
  await offlineStorage.prepare(l, [item()], true)
  const app = runtime()
  const mount = (url = path + '/ventas') => render(<RuntimeProvider runtime={app}>
    <MemoryRouter initialEntries={[url]}><AppRoutes /></MemoryRouter>
  </RuntimeProvider>)
  function add(search: HTMLElement) {
    fireEvent.change(search, { target: { value: 'UNIT' } })
    fireEvent.click(screen.getByRole('button', { name: 'Base' }))
  }
  const first = mount()
  await screen.findByRole('heading', { name: 'Punto de venta sin conexión' })
  add(await screen.findByRole('textbox', { name: 'Buscar en catálogo descargado' }))
  expect(await offlineStorage.outbox(l)).toHaveLength(0)
  first.unmount()
  const second = mount()
  const search = await screen.findByRole('textbox', { name: 'Buscar en catálogo descargado' })
  expect(screen.queryByRole('textbox', { name: 'Cantidad 1' })).toBeNull()
  add(search)
  fireEvent.change(screen.getByRole('textbox', { name: 'Importe declarado, sin procesamiento externo' }), { target: { value: '0.0001' } })
  fireEvent.click(screen.getByRole('checkbox', { name: /autorizo guardar este evento/ }))
  const send = screen.getByRole('button', { name: 'Guardar una vez en outbox local' })
  fireEvent.click(send); fireEvent.click(send)
  await screen.findByRole('cell', { name: 'Pendiente: sin confirmar' })
  const [original] = await offlineStorage.outbox(l)
  second.unmount()
  const third = mount()
  await screen.findByRole('cell', { name: 'Pendiente: sin confirmar' })
  expect(await offlineStorage.outbox(l)).toEqual([original])
  expect(app.fetcher.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(false)
  third.unmount()
  mount('/boticas/' + id(2) + '/sucursales/' + id(99) + '/ventas')
  await screen.findByText('No hay una preparación vigente')
  expect(screen.queryByText('Unit branch')).toBeNull()
})

it('keeps the original online intention and rejects an explicit 403 without adding an event', async () => {
  const l = lease()
  await offlineStorage.prepare(l, [item()], true)
  const { service } = runtime()
  const attempt = () => queuePosOfflineSale(l, [{ item: item(), unitId: id(9), quantity: '1' }], 'cash', '0.0001', service, new AbortController().signal)
  const key = checkoutStorageKey(l.userId, l.membershipId, l.tenantId, l.branchId)
  localStorage.setItem(key, id(99))
  await expect(attempt()).rejects.toThrow(/venta original/)
  expect(localStorage.getItem(key)).toBe(id(99))
  localStorage.removeItem(key)
  vi.spyOn(service, 'session').mockRejectedValue(new ApiError(403, 'auth.origin_denied'))
  await expect(attempt()).rejects.toMatchObject({ status: 403 })
  expect(await offlineStorage.lease()).toBeNull()
  expect(await offlineStorage.outbox(l, true)).toEqual([])
})
