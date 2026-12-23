import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { id, json, mountOperation, operationServer, purchase, storedLine, time, workspace } from '../../test/operations'
import { SupplyPage } from './SupplyPage'
import { consolidatedKey, scopedKey, tenantKey } from '../../shared/api/contracts'
import { branchDirectoryKey } from '../access'

beforeEach(() => sessionStorage.clear())
afterEach(() => { vi.unstubAllEnvs(); vi.unstubAllGlobals(); localStorage.clear() })

it('receives reviewed lots with one POST and recovers a lost acknowledgement on reload', async () => {
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator), {
    locks: { request: async (_key: string, _options: unknown, work: (lock: object) => Promise<void>) => work({}) },
  }))
  const fake = operationServer()
  fake.state.detail = { ...fake.state.detail, revision: '17' }
  const fallback = fake.fetcher.getMockImplementation()!
  let intention: string | null = null
  fake.fetcher.mockImplementation(async (input, init) => {
    const path = String(input)
    if (path.endsWith('/stock-intakes/v2') && init?.method === 'POST') {
      intention = new Headers(init?.headers).get('Idempotency-Key')
      throw new TypeError('Lost acknowledgement')
    }
    if (path.endsWith('/operations/' + intention)) return json({ requestId: intention, kind: 'stock-intake-v1', resultJson: JSON.stringify({ id: purchase.id }) })
    if (path.includes('/products?')) return json([fake.state.detail.product])
    if (path.includes('/branches?')) return json([workspace.branch])
    if (path.includes('/stock-intakes/identifier?')) return json({ identifier: '16-10-2026-CP0001' })
    if (path.includes('/stock-intakes/history?')) return historyResponse(intention, purchase.id, '16-10-2026-CP0001')
    if (path.endsWith('/stock-intakes/' + purchase.id)) return json({
      intake: { id: purchase.id, kind: 'purchase', date: '2026-12-18', supplierName: null, documentReference: null, total: 0.25, isDistributed: false, version: 1 },
      lines: [], destinations: [],
    })
    return fallback(input, init)
  })
  const before = mountOperation(fake, <SupplyPage />)
  fireEvent.click(screen.getByRole('button', { name: 'Nuevo ingreso' }))
  advanceToProducts()
  await pickProduct()
  fireEvent.change(screen.getByRole('combobox', { name: 'Presentación de ingreso' }), { target: { value: id(12) } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Cantidad' }), { target: { value: '2' } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Costo por presentación (S/)' }), { target: { value: '0.125' } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Lote fabricante' }), { target: { value: 'BATCH-UNIT' } })
  fireEvent.change(screen.getByLabelText('Vencimiento'), { target: { value: '2027-12-31' } })
  expect(fake.writes()).toHaveLength(0)
  saveLine()
  const save = screen.getByRole('button', { name: 'Guardar ingreso' })
  await waitFor(() => expect(save).toBeEnabled())
  fireEvent.click(save)
  await screen.findByText('Ingreso por conciliar')
  await waitFor(() => expect(fake.writes()).toHaveLength(1))
  expect(String(fake.writes()[0]?.[1]?.body)).toContain('"expectedProductVersion":17')
  expect(String(fake.writes()[0]?.[1]?.body)).toContain('"cost":0.125')
  before.unmount()
  const client = new QueryClient()
  const affected = [scopedKey(workspace, 'stock'), scopedKey(workspace, 'pos-products'),
    scopedKey(workspace, 'notifications'), scopedKey(workspace, 'notification-count'),
    consolidatedKey(workspace, 'owner-report'), tenantKey(workspace, 'purchase-costs'), tenantKey(workspace, 'purchase-payables'),
    scopedKey({ ...workspace, branchId: id(98) }, 'transfers'), scopedKey({ ...workspace, branchId: id(98) }, 'stock')]
  const outside = [scopedKey({ ...workspace, tenantId: id(99) }, 'transfers'), scopedKey({ ...workspace, tenantId: id(99) }, 'stock')]
  for (const key of [...affected, ...outside]) client.setQueryData(key, { fixture: true })
  mountOperation(fake, <QueryClientProvider client={client}><SupplyPage /></QueryClientProvider>)
  const verified = await screen.findByRole('button', { name: 'Ver ingreso confirmado' })
  await waitFor(() => affected.forEach(key => expect(client.getQueryState(key)?.isInvalidated).toBe(true)))
  outside.forEach(key => expect(client.getQueryState(key)?.isInvalidated).toBe(false))
  fireEvent.click(verified)
  fireEvent.click(await screen.findByRole('button', { name: 'Ver' }))
  await waitFor(() => expect(screen.getByTestId('location').textContent).toContain('ingreso=' + purchase.id))
  expect(await screen.findByRole('heading', { name: 'Detalle del ingreso' })).toBeVisible()
  expect(fake.writes()).toHaveLength(1)
}, 15_000)

it('searches across the supplier directory on the server without writing', async () => {
  const fake = operationServer()
  mountOperation(fake, <SupplyPage />, '?nueva=1')
  fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar proveedor' }), { target: { value: '20123456786' } })
  await waitFor(() => {
    const request = fake.fetcher.mock.calls.find(([url]) => String(url).includes('/suppliers?') && String(url).includes('q=20123456786'))
    expect(String(request?.[0])).toContain('offset=0')
  })
  expect(fake.writes()).toHaveLength(0)
})

async function pickProduct() {
  fireEvent.change(screen.getByRole('combobox', { name: 'Buscar producto' }), { target: { value: 'ingrediente' } })
  fireEvent.click(await screen.findByRole('option', { name: /Producto sintético unitario/ }, { timeout: 4000 }))
  await screen.findByRole('dialog', { name: 'Editar partida' })
}

function saveLine() {
  fireEvent.click(within(screen.getByRole('dialog', { name: 'Editar partida' })).getByRole('button', { name: /^Guardar$/ }))
}

function advanceToProducts() {
  fireEvent.click(screen.getByRole('button', { name: 'Siguiente' }))
  fireEvent.click(screen.getByRole('button', { name: 'Siguiente' }))
}

function historyResponse(intention: string | null, receipt: string, identifier: string) {
  return json(intention ? { rows: [{ id: receipt, source: 'intake', branchId: null, date: '2026-10-16',
    identifier, supplierName: null, total: null, currency: 'PEN', distribution: 'pending', hasUnknownCost: true }], total: 1 } : { rows: [], total: 0 })
}

it('restores a prior draft without sending a write', async () => {
  const fake = operationServer()
  fake.state.purchases = [purchase]
  fake.state.lines = [storedLine]
  mountOperation(fake, <SupplyPage />, '?purchase=' + purchase.id)
  await screen.findByRole('region', { name: 'Recepción persistida' })
  expect(screen.getByRole('button', { name: 'Reemplazar líneas del borrador' })).toBeVisible()
  expect(fake.writes()).toHaveLength(0)
})

it.each(['manual', 'workbook'])('keeps exact existing-merchandise quantities through %s capture and recovers after reload', async source => {
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator), {
    locks: { request: async (_key: string, _options: unknown, work: (lock: object) => Promise<void>) => work({}) },
  }))
  const fake = operationServer()
  fake.state.detail = { ...fake.state.detail, revision: '17' }
  const fallback = fake.fetcher.getMockImplementation()!
  let intention: string | null = null
  const receipt = id(60)
  fake.fetcher.mockImplementation(async (input, init) => {
    const path = String(input)
    if (path.includes('/stock-intakes/workbook/preview?existing=true')) return json({ products: [fake.state.detail], lines: [{ row: 2,
      sku: fake.state.detail.product.internalCode, presentation: 'Unidad', productId: fake.state.detail.product.id,
      unitId: id(12), quantity: '12.125000000001', cost: '0.5', batch: '0007', expiration: '2027-12-31', destinations: [], errors: [] }] })
    if (path.endsWith('/stock-intakes/v2') && init?.method === 'POST') {
      intention = new Headers(init?.headers).get('Idempotency-Key')
      throw new TypeError('Lost opening acknowledgement')
    }
    if (intention && path.endsWith('/operations/' + intention)) return json({ requestId: intention,
      kind: 'stock-intake-v1', resultJson: JSON.stringify({ id: receipt }) })
    if (path.includes('/products?')) return json([fake.state.detail.product])
    if (path.includes('/branches?')) return json([workspace.branch])
    if (path.includes('/stock-intakes/identifier?')) return json({ identifier: '16-10-2026-CP0001' })
    if (path.includes('/stock-intakes/history?')) return historyResponse(intention, receipt, 'Conteo verificado')
    if (path.endsWith('/stock-intakes/' + receipt)) return json({
      intake: { id: receipt, kind: 'existing', date: '2026-12-18', supplierName: null, documentReference: 'Conteo verificado', total: null, isDistributed: false, version: 1 },
      lines: [], destinations: [],
    })
    return fallback(input, init)
  })
  const singleBranch = new QueryClient()
  singleBranch.setQueryData(branchDirectoryKey(workspace.tenantId, workspace.session), [workspace.branch])
  const before = mountOperation(fake, <QueryClientProvider client={singleBranch}><SupplyPage /></QueryClientProvider>, '?nueva=1&origen=opening')
  fireEvent.click(screen.getByRole('button', { name: 'Siguiente' }))
  if (source === 'manual') {
    await pickProduct()
    fireEvent.change(screen.getByRole('combobox', { name: 'Presentación de ingreso' }), { target: { value: id(12) } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Cantidad' }), { target: { value: '12.125000000001' } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Costo por presentación (S/)' }), { target: { value: '0.5' } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Lote fabricante' }), { target: { value: '0007' } })
    fireEvent.change(screen.getByLabelText('Vencimiento'), { target: { value: '2027-12-31' } })
    saveLine()
  } else {
    fireEvent.change(within(screen.getByRole('dialog', { name: 'Registrar existencias' })).getByLabelText('Archivo Excel de compra'), { target: {
      files: [new File(['Synthetic workbook transport'], 'opening.xlsx')],
    } })
    await screen.findByText('1 partidas importadas · 0 por corregir')
  }
  const confirm = screen.getByRole('button', { name: 'Guardar ingreso' })
  await waitFor(() => expect(confirm).toBeEnabled())
  const openings = () => fake.writes().filter(([path]) => String(path).endsWith('/stock-intakes/v2'))
  expect(openings()).toHaveLength(0)
  fireEvent.click(confirm)
  fireEvent.click(confirm)
  await screen.findByText('Ingreso por conciliar')
  expect(openings()).toHaveLength(1)
  const body = String(openings()[0]?.[1]?.body)
  expect(body).toContain('"quantity":12.125000000001')
  expect(body).toContain('"manufacturerBatch":"0007"')
  expect(body).toContain('"expectedProductVersion":17')
  expect(body).toContain('"nature":"existing"')
  expect(intention).toBeTruthy()
  before.unmount()
  mountOperation(fake, <SupplyPage />)
  fireEvent.click(await screen.findByRole('button', { name: 'Ver ingreso confirmado' }))
  expect(await screen.findByText('Conteo verificado')).toBeVisible()
  expect(openings()).toHaveLength(1)
  expect(fake.writes().filter(([path]) => String(path).endsWith('/purchase-receipts'))).toHaveLength(0)
})

it('keeps Cashier out of supply without a commercial request', () => {
  const fake = operationServer()
  mountOperation(fake, <SupplyPage />, '', { ...workspace, access: { ...workspace.access, role: 'cashier' } })
  expect(screen.getByText('Abastecimiento requiere acceso de operación.')).toBeVisible()
  expect(fake.writes()).toHaveLength(0)
})

it.each([true, false])('reconciles a lost draft confirmation only after observing the committed state (%s)', async committed => {
  const fake = operationServer()
  fake.state.purchases = [purchase]
  fake.state.lines = [storedLine]
  const fallback = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (input, init) => {
    if (init?.method !== 'POST' || !String(input).endsWith('/confirm')) return fallback(input, init)
    if (committed) fake.state.purchases = [{ ...purchase, status: 'confirmed', confirmedAt: time, confirmedByActorId: workspace.session.userId }]
    throw new TypeError('Lost confirmation')
  })
  mountOperation(fake, <SupplyPage />, '?purchase=' + purchase.id)
  const confirm = await screen.findByRole('button', { name: 'Confirmar recepción de mercadería' })
  await waitFor(() => expect(confirm).toBeEnabled())
  fireEvent.click(confirm)
  if (committed) {
    await screen.findByRole('heading', { name: 'MERCADERÍA REGISTRADA' })
    await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('receiptPending=confirm'))
  } else {
    await screen.findByRole('heading', { name: 'Recepción por conciliar' })
    expect(screen.getByTestId('location')).toHaveTextContent('receiptPending=confirm')
    expect(screen.getByRole('button', { name: 'Confirmar recepción de mercadería' })).toBeDisabled()
  }
  expect(fake.writes()).toHaveLength(1)
})
