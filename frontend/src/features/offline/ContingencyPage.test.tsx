import { IDBFactory } from 'fake-indexeddb'
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { RuntimeProvider } from '../../app/providers/runtime'
import { createMediPosService } from '../access'
import { HttpClient } from '../../shared/api/http'
import { beforeEach, expect, it, vi } from 'vitest'
import { ContingencyPage } from './ContingencyPage'
import { OfflinePage, OutboxTable } from './OfflinePage'
import { authorizeOfflineWrites, offlineStorage } from './storage'
import { envelope, id, item, lease } from './offline.test.support'
import { scopeKey } from './storage'
import { employeeServer, json, mountEmployees, workspace } from '../employees/employees.test.support'

beforeEach(() => vi.stubGlobal('indexedDB', new IDBFactory()))
it('requires a real online preparation instead of inventing a session, products or a cash session', async () => {
  const fake = employeeServer(); mountEmployees(fake, <ContingencyPage />)
  await screen.findByText(/No hay una preparación vigente/)
  expect(screen.queryByRole('searchbox', { name: 'Buscar en catálogo descargado' })).not.toBeInTheDocument()
  expect(fake.fetcher).not.toHaveBeenCalled()
})
it('keeps offline tools disabled when the local queue cannot be verified and recovers by reading again', async () => {
  const fake = employeeServer()
  const outbox = vi.spyOn(offlineStorage, 'outbox').mockRejectedValueOnce(new Error('Synthetic storage failure'))
  try {
    mountEmployees(fake, <OfflinePage />)
    await screen.findByText('No pudimos consultar la cola de este navegador.')
    const sync = screen.getByRole('button', { name: 'Conciliar pendientes originales' })
    expect(sync).toBeDisabled()
    expect(screen.queryByText('No hay eventos en esta cuenta y sucursal.')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Reintentar lectura local' }))
    await screen.findByText('No hay eventos en esta cuenta y sucursal.')
    expect(sync).toBeEnabled()
    expect(fake.writes()).toHaveLength(0)
  } finally { outbox.mockRestore() }
})
it('reconciles a lost conflict resolution only after observing the same resolved conflict', async () => {
  const fake = employeeServer()
  const at = '2026-10-16T12:00:00Z'
  const original = {
    id: id(40), syncEventId: id(41), clientEventId: id(42), deviceId: id(43), branchId: workspace.branchId,
    conflictType: 'stock', conflictCode: 'sync.insufficient_stock', status: 'open',
    clientOccurredAtUtc: at, clientLocalDate: '2026-10-16', clientTimeZoneId: 'America/Lima',
    receivedAtUtc: at, detectedAtUtc: at, processedAtUtc: null, resolvedAtUtc: null,
    resolvedByMembershipId: null, resolutionCode: null, resolutionNote: null, lines: [],
  }
  const resolved = {
    ...original, status: 'resolved', resolvedAtUtc: at, resolvedByMembershipId: workspace.access.membershipId,
    resolutionCode: 'reviewed_no_posting', resolutionNote: 'Consulta unitaria',
  }
  const unrelated = { ...resolved, id: id(44), conflictCode: 'sync.other_conflict' }
  let observeOriginal = false
  const originalFetch = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation((input, init) => {
    const url = new URL(String(input), 'https://unit.test')
    if (url.pathname.endsWith('/resolve')) return Promise.reject(new TypeError('Synthetic lost acknowledgement'))
    if (url.pathname.endsWith('/conflicts')) return Promise.resolve(json({
      items: url.searchParams.get('status') === 'open' ? [original] : [observeOriginal ? resolved : unrelated],
      offset: 0, limit: 20, hasMore: false,
    }))
    return originalFetch(input, init)
  })
  mountEmployees(fake, <OfflinePage />)
  fireEvent.change(await screen.findByLabelText('Nota de revisión del conflicto'), { target: { value: 'Consulta unitaria' } })
  fireEvent.click(screen.getByRole('checkbox', { name: /Revisé el conflicto/ }))
  fireEvent.click(screen.getByRole('button', { name: 'Resolver conflicto' }))
  await screen.findByText(/Consulta el conflicto original en Resueltos/)
  fireEvent.click(screen.getByRole('button', { name: 'Consultar conflictos originales' }))
  await screen.findByRole('heading', { name: /sync.other_conflict/ })
  expect(screen.queryByRole('button', { name: 'Conciliar el conflicto original' })).not.toBeInTheDocument()
  fireEvent.change(screen.getByRole('combobox', { name: 'Estado' }), { target: { value: 'open' } })
  expect(await screen.findByRole('button', { name: 'Resolver conflicto' })).toBeDisabled()
  observeOriginal = true
  fireEvent.click(screen.getByRole('button', { name: 'Consultar conflictos originales' }))
  // The cached unrelated page may revalidate when switching to Resueltos.
  fireEvent.click(await screen.findByRole('button', { name: 'Conciliar el conflicto original' }))
  expect(screen.getByText('Se verificó el conflicto original en Resueltos.')).toBeInTheDocument()
  expect(fake.writes()).toHaveLength(1)
})
it('links only a received accepted event to the existing authenticated sale/ticket route', () => {
  const l = lease(); const e = envelope(); const fake = employeeServer(); const base = `/boticas/${l.tenantId}/sucursales/${l.branchId}`
  mountEmployees(fake, <OutboxTable base={base} rows={[{ id: e.eventId, scope: scopeKey(l), envelope: e, status: 'accepted', attempts: 1, nextAttemptAt: 0,
    result: { eventId: e.eventId, status: 'accepted', resultCode: 'sync.sale_accepted', receiptId: id(30), resultReferenceId: id(31), receivedAtUtc: e.clientOccurredAtUtc, processedAtUtc: e.clientOccurredAtUtc, isReplay: false, retryable: false } }]} />)
  expect(screen.getByRole('link', { name: 'Consultar venta y ticket con conexión' })).toHaveAttribute('href', base + '/ventas?sale=' + id(31))
  expect(fake.fetcher).not.toHaveBeenCalled()
})
it('displays downloaded prices, queues one durable provisional event after consent, and never confirms it locally', async () => {
  const l = lease(); await offlineStorage.prepare(l, [item(undefined, '0.01')], true)
  authorizeOfflineWrites(l, performance.now() + 60_000)
  const fake = employeeServer(); const view = mountEmployees(fake, <ContingencyPage />)
  fireEvent.change(await screen.findByRole('searchbox', { name: 'Buscar en catálogo descargado' }), { target: { value: 'sintético' } })
  await screen.findByRole('heading', { name: 'Producto sintético unitario' })
  expect(screen.getByText(/Catálogo preparado/).querySelector('time')).toHaveAttribute('datetime', new Date(l.preparedAt).toISOString())
  expect(screen.getByText(/Preparación hasta/).querySelector('time')).toHaveAttribute('datetime', new Date(l.expiresAt).toISOString())
  expect(screen.getByText(/Precio por unidad base: S\/ 0.01/)).toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Base' })); expect(screen.getByRole('button', { name: 'Base' })).toBeDisabled()
  fireEvent.change(screen.getByRole('textbox', { name: 'Importe declarado, sin procesamiento externo' }), { target: { value: '0.01' } })
  const save = screen.getByRole('button', { name: 'Guardar una vez en outbox local' }); expect(save).toBeDisabled()
  const connection = vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
  try {
    fireEvent.click(screen.getByRole('checkbox', { name: /autorizo guardar este evento pendiente y sincronizarlo/ })); fireEvent.click(save); fireEvent.click(save)
    await screen.findByRole('cell', { name: 'Pendiente: sin confirmar' })
  } finally { connection.mockRestore() }
  expect((await offlineStorage.outbox(l))).toHaveLength(1); expect(fake.writes()).toHaveLength(0)
  expect(screen.queryByText(/Aceptada por el servidor|VENTA REALIZADA/)).not.toBeInTheDocument()
  view.unmount(); mountEmployees(fake, <ContingencyPage />)
  await waitFor(() => expect(screen.getByRole('cell', { name: 'Pendiente: sin confirmar' })).toBeInTheDocument())
  expect((await offlineStorage.outbox(l))).toHaveLength(1); expect(fake.writes()).toHaveLength(0)
})

it('ignores a delayed storage error from a discarded render without touching the active outbox', async () => {
  const l = lease()
  await offlineStorage.prepare(l, [item()], true)
  const event = envelope()
  await offlineStorage.enqueue(l, event)
  let rejectRead!: (reason: Error) => void
  const oldRead = new Promise<never>((_resolve, reject) => { rejectRead = reject })
  const spy = vi.spyOn(offlineStorage, 'lease').mockImplementationOnce(() => oldRead)
  const fake = employeeServer()
  const http = new HttpClient(fake.fetcher)
  const view = render(<RuntimeProvider runtime={{ http, service: createMediPosService(http), preview: false }}>
    <MemoryRouter><ContingencyPage /></MemoryRouter>
  </RuntimeProvider>, { reactStrictMode: true })
  try {
    await screen.findByRole('cell', { name: 'Pendiente: sin confirmar' })
    await act(async () => rejectRead(new Error('Synthetic outdated storage error')))
    expect(screen.queryByText(/No se pudo leer de forma segura/)).not.toBeInTheDocument()
    expect(screen.getByRole('cell', { name: 'Pendiente: sin confirmar' })).toBeInTheDocument()
    expect((await offlineStorage.outbox(l)).map(row => row.id)).toEqual([event.eventId])
    expect(fake.writes()).toHaveLength(0)
  } finally {
    view.unmount()
    spy.mockRestore()
  }
})
