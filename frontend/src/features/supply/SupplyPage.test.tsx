import { fireEvent, screen, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { id, json, mountOperation, operationServer, purchase, storedLine, time, workspace } from '../../test/operations'
import { SupplyPage } from './SupplyPage'
import { consolidatedKey, scopedKey, tenantKey } from '../../shared/api/contracts'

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
    if (path.endsWith('/purchase-receipts')) {
      intention = new Headers(init?.headers).get('Idempotency-Key')
      fake.state.purchases = [{ ...purchase, status: 'confirmed', confirmedAt: time, confirmedByActorId: workspace.session.userId }]
      fake.state.lines = [storedLine]
      throw new TypeError('Lost acknowledgement')
    }
    if (path.endsWith('/operations/' + intention)) return json({ requestId: intention, kind: 'purchase-receipt-v1', resultJson: JSON.stringify({ id: purchase.id }) })
    return fallback(input, init)
  })
  const before = mountOperation(fake, <SupplyPage />)
  fireEvent.click(screen.getByRole('button', { name: 'Nuevo ingreso' }))
  await pickProduct()
  fireEvent.change(screen.getByRole('combobox', { name: 'Presentación' }), { target: { value: id(12) } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Cantidad' }), { target: { value: '2' } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Costo por presentación (S/)' }), { target: { value: '0.125' } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Lote' }), { target: { value: 'BATCH-UNIT' } })
  fireEvent.change(screen.getByLabelText('Vencimiento del lote'), { target: { value: '2027-12-31' } })
  expect(fake.writes()).toHaveLength(0)
  fireEvent.click(screen.getByRole('button', { name: 'Confirmar recepción e ingresar stock' }))
  await screen.findByText('Recepción por conciliar')
  await waitFor(() => expect(fake.writes()).toHaveLength(1))
  expect(String(fake.writes()[0]?.[1]?.body)).toContain('"expectedProductVersion":17')
  expect(String(fake.writes()[0]?.[1]?.body)).toContain('"unitCost":0.125')
  before.unmount()
  const client = new QueryClient()
  const affected = [scopedKey(workspace, 'stock'), scopedKey(workspace, 'pos-products'),
    consolidatedKey(workspace, 'owner-report'), tenantKey(workspace, 'purchase-costs'), tenantKey(workspace, 'purchase-payables'),
    scopedKey({ ...workspace, branchId: id(98) }, 'transfers')]
  const outside = [scopedKey({ ...workspace, tenantId: id(99) }, 'transfers'), scopedKey({ ...workspace, branchId: id(98) }, 'stock')]
  for (const key of [...affected, ...outside]) client.setQueryData(key, { fixture: true })
  mountOperation(fake, <QueryClientProvider client={client}><SupplyPage /></QueryClientProvider>)
  const verified = await screen.findByRole('button', { name: 'Ver recepción confirmada' })
  await waitFor(() => affected.forEach(key => expect(client.getQueryState(key)?.isInvalidated).toBe(true)))
  outside.forEach(key => expect(client.getQueryState(key)?.isInvalidated).toBe(false))
  fireEvent.click(verified)
  await waitFor(() => expect(screen.getByTestId('location').textContent).toContain('purchase=' + purchase.id))
  expect(await screen.findByRole('heading', { name: 'MERCADERÍA REGISTRADA' })).toBeVisible()
  expect(fake.writes()).toHaveLength(1)
})

it('searches across the supplier directory on the server without writing', async () => {
  const fake = operationServer()
  mountOperation(fake, <SupplyPage />)
  fireEvent.click(screen.getByRole('tab', { name: 'Proveedores' }))
  fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar proveedor por nombre o RUC' }), { target: { value: '20123456786' } })
  await waitFor(() => {
    const request = fake.fetcher.mock.calls.find(([url]) => String(url).includes('/suppliers?') && String(url).includes('q=20123456786'))
    expect(String(request?.[0])).toContain('offset=0')
  })
  expect(fake.writes()).toHaveLength(0)
})

async function pickProduct() {
  fireEvent.click(screen.getByRole('button', { name: 'Buscar producto' }))
  fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar producto por nombre, ingrediente o código' }), { target: { value: 'ingrediente' } })
  fireEvent.click(await screen.findByRole('button', { name: 'Consultar Producto sintético unitario' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Usar producto consultado' }))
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

it.each(['manual', 'workbook'])('keeps exact opening quantities through %s capture and recovers after reload', async source => {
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
    if (path.endsWith('/purchase-workbook/preview')) return json({ products: [fake.state.detail], lines: [{ row: 2,
      sku: fake.state.detail.product.internalCode, presentation: 'Unidad', productId: fake.state.detail.product.id,
      unitId: id(12), quantity: '12.125000000001', cost: '0.5', batch: '0007', expiration: '2027-12-31', destinations: [], errors: [] }] })
    if (path.endsWith('/openings/reviewed')) {
      intention = new Headers(init?.headers).get('Idempotency-Key')
      throw new TypeError('Lost opening acknowledgement')
    }
    if (intention && path.endsWith('/operations/' + intention)) return json({ requestId: intention,
      kind: 'inventory-opening-v1', resultJson: JSON.stringify({ id: receipt }) })
    if (path.endsWith('/openings/' + receipt)) return json({ document: { id: receipt, branchId: workspace.branchId,
      createdAt: time, reference: 'Conteo verificado' }, lines: [] })
    return fallback(input, init)
  })
  const before = mountOperation(fake, <SupplyPage />, '?nueva=1&origen=opening')
  if (source === 'manual') {
    await pickProduct()
    fireEvent.change(screen.getByRole('combobox', { name: 'Presentación' }), { target: { value: id(12) } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Cantidad' }), { target: { value: '12.125000000001' } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Costo por presentación (S/)' }), { target: { value: '0.5' } })
    fireEvent.change(screen.getByRole('textbox', { name: 'Lote' }), { target: { value: '0007' } })
    fireEvent.change(screen.getByLabelText('Vencimiento del lote'), { target: { value: '2027-12-31' } })
  } else {
    fireEvent.change(screen.getByLabelText('Archivo Excel de compra'), { target: {
      files: [new File(['Synthetic workbook transport'], 'opening.xlsx')],
    } })
    await screen.findByText('1 líneas añadidas · 0 por revisar.')
  }
  const confirm = screen.getByRole('button', { name: 'Confirmar recepción e ingresar stock' })
  expect(confirm).toBeDisabled()
  fireEvent.change(screen.getByLabelText('Referencia de apertura'), { target: { value: 'Conteo verificado' } })
  const openings = () => fake.writes().filter(([path]) => String(path).endsWith('/openings/reviewed'))
  expect(openings()).toHaveLength(0)
  fireEvent.click(confirm)
  fireEvent.click(confirm)
  await screen.findByText('Apertura por conciliar')
  expect(openings()).toHaveLength(1)
  const body = String(openings()[0]?.[1]?.body)
  expect(body).toContain('"quantity":12.125000000001')
  expect(body).toContain('"batchNumber":"0007"')
  expect(body).toContain('"expectedProductVersion":17')
  expect(intention).toBeTruthy()
  before.unmount()
  mountOperation(fake, <SupplyPage />)
  fireEvent.click(await screen.findByRole('button', { name: 'Ver apertura confirmada' }))
  expect(await screen.findByRole('heading', { name: 'Conteo verificado' })).toBeVisible()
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
