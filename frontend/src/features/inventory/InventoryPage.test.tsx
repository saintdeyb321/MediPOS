import { refocus } from '../../test/refocus'
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { id, json, lot, mountOperation, n, operationServer, time, workspace } from '../../test/operations'
import { InventoryPage } from './InventoryPage'

async function openAdjustment() {
  fireEvent.click(screen.getByRole('button', { name: 'Lotes' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Ajustar lote BATCH-UNIT' }))
  return within(screen.getByRole('dialog', { name: 'Ajustar lote' }))
}
async function pickProduct() {
  const input = screen.getByRole('combobox', { name: 'Buscar producto' })
  fireEvent.change(input, { target: { value: 'ingrediente' } })
  await screen.findByRole('option', { name: /Producto sintético unitario/ })
  fireEvent.keyDown(input, { key: 'ArrowDown' }); fireEvent.keyDown(input, { key: 'Enter' })
  fireEvent.click(await screen.findByRole('button', { name: 'Configurar mínimo' }))
  return screen.findByRole('dialog', { name: 'Configurar mínimo de stock' })
}
it('reads stock, lots and their dates without translating an error into empty inventory', async () => {
  const fake = operationServer(); mountOperation(fake, <InventoryPage />)
  expect(await screen.findByRole('cell', { name: '20' })).toBeInTheDocument()
  await openAdjustment(); expect(document.querySelector('time[datetime="2027-12-31"]')).toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('distinguishes an empty later page and shares one scoped name lookup across lot rows and tabs', async () => {
  const fake = operationServer()
  fake.state.lots = Array.from({ length: 20 }, (_, i) => ({ ...lot, inventoryLotId: id(100 + i), batchNumber: 'LOTE-' + i }))
  mountOperation(fake, <InventoryPage />)
  await screen.findAllByRole('button', { name: /Filtrar por Producto sintético/ })
  fireEvent.click(screen.getByRole('button', { name: 'Lotes' }))
  await screen.findByRole('button', { name: 'Ajustar lote LOTE-0' })
  const detailReads = () => fake.fetcher.mock.calls.filter(([path]) => String(path).endsWith('/products/' + lot.businessProductId))
  expect(detailReads()).toHaveLength(1)
  fireEvent.click(screen.getByRole('button', { name: 'Página siguiente' }))
  expect(await screen.findByText('No hay registros en esta página')).toBeVisible()
  expect(screen.queryByRole('link', { name: 'Ir a Compras' })).not.toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Página anterior' })).toBeEnabled()
  expect(detailReads()).toHaveLength(1)
  expect(fake.writes()).toHaveLength(0)
})

it.each([1, 20])('reads a full page of projected names with %i distinct products in one inventory request', async distinct => {
  const fake = operationServer()
  const respond = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation((route, init) => {
    const path = String(route)
    if (path.includes('/inventory/stock?')) return Promise.resolve(json(Array.from({ length: distinct }, (_, i) => ({
      businessProductId: id(100 + i), productName: 'Producto proyectado ' + i, quantityAvailableBase: n('20'),
    }))))
    if (path.includes('/inventory/lots?')) return Promise.resolve(json(Array.from({ length: 20 }, (_, i) => ({
      ...lot, inventoryLotId: id(200 + i), businessProductId: id(100 + i % distinct),
      batchNumber: 'LOTE-' + i, productName: 'Producto proyectado ' + (i % distinct),
    }))))
    return respond(route, init)
  })
  mountOperation(fake, <InventoryPage />)
  expect(await screen.findAllByRole('button', { name: /^Filtrar por Producto proyectado/ })).toHaveLength(distinct)
  fireEvent.click(screen.getByRole('button', { name: 'Lotes' }))
  expect(await screen.findAllByRole('button', { name: /^Filtrar por Producto proyectado/ })).toHaveLength(20)
  const reads = fake.fetcher.mock.calls.map(([path]) => String(path))
  expect(reads.filter(path => path.includes('/inventory/stock?'))).toHaveLength(1)
  expect(reads.filter(path => path.includes('/inventory/lots?'))).toHaveLength(1)
  expect(reads.filter(path => path.includes('/products/'))).toHaveLength(0)
  expect(fake.writes()).toHaveLength(0)
})

it('selects a single direct match by keyboard and filters by business product ID without a write', async () => {
  const fake = operationServer(); mountOperation(fake, <InventoryPage />)
  await screen.findByRole('cell', { name: '20' })
  const input = screen.getByRole('combobox', { name: 'Buscar producto' })
  fireEvent.change(input, { target: { value: 'ingrediente' } })
  fireEvent.keyDown(input, { key: 'Enter' })
  await screen.findByRole('option', { name: /Producto sintético unitario/ })
  fireEvent.keyDown(input, { key: 'ArrowDown' })
  expect(input.getAttribute('aria-activedescendant')).toBeTruthy()
  fireEvent.keyDown(input, { key: 'Enter' })
  await screen.findByRole('button', { name: /Quitar filtro/ })
  const calls = fake.fetcher.mock.calls.map(([path]) => String(path))
  expect(calls.filter(path => path.includes('/products/search'))).toHaveLength(1)
  expect(calls.some(path => /\/inventory\/stock\?[^ ]*productId=/.test(path))).toBe(true)
  expect(fake.writes()).toHaveLength(0)
})
it('distinguishes returned zero, absent balance and failed read', async () => {
  const fake = operationServer(); fake.state.lots = [{ ...lot, quantityAvailableBase: n('0.000000000000') }]
  const view = mountOperation(fake, <InventoryPage />); expect(await screen.findByRole('cell', { name: '0' })).toBeInTheDocument()
  view.unmount(); fake.state.lots = []; const empty = mountOperation(fake, <InventoryPage />)
  await screen.findByText(/Aún no hay existencias/); empty.unmount()
  fake.state.failStock = true; mountOperation(fake, <InventoryPage />)
  await screen.findByText('No pudimos consultar inventario'); expect(screen.queryByText(/Aún no hay existencias/)).not.toBeInTheDocument()
})
it('shows only page-scoped metrics next to the inventory table', async () => {
  const fake = operationServer(); fake.state.lots = [{ ...lot, quantityAvailableBase: n('0') }]
  mountOperation(fake, <InventoryPage />)
  const table = await screen.findByRole('region', { name: 'Tabla de existencias' })
  expect(within(table).getByRole('cell', { name: '0' })).toBeInTheDocument()
  expect(screen.getByText('Productos en esta página').nextElementSibling).toHaveTextContent('1')
  expect(screen.getByText('Sin stock en esta página').nextElementSibling).toHaveTextContent('1')
  expect(screen.getByRole('button', { name: 'Sobre el stock' })).toHaveAttribute('popovertarget')
  expect(fake.writes()).toHaveLength(0)
})
it('uses actual page offsets for stock and lots without inventing a total', async () => {
  const fake = operationServer(); fake.state.lots = Array.from({ length: 21 }, (_, index) => ({ ...lot, inventoryLotId: id(100 + index), businessProductId: id(10 + index), batchNumber: 'Batch ' + index }))
  mountOperation(fake, <InventoryPage />); const next = await screen.findByRole('button', { name: 'Página siguiente' }); await waitFor(() => expect(next).toBeEnabled()); fireEvent.click(next)
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/inventory/stock?offset=20&limit=20'))).toBe(true))
  fireEvent.click(screen.getByRole('button', { name: 'Lotes' })); await screen.findByRole('button', { name: 'Ajustar lote Batch 0' })
  fireEvent.click(screen.getByRole('button', { name: 'Página siguiente' })); await screen.findByRole('button', { name: 'Ajustar lote Batch 20' })
  expect(screen.queryByRole('button', { name: 'Ajustar lote Batch 0' })).not.toBeInTheDocument()
})
it.each(['1.000000000001', '-1.000000000001'])('records signed exact adjustment %s only after reason/review then re-reads instead of adding local stock', async quantity => {
  const fake = operationServer(); mountOperation(fake, <InventoryPage />); const form = await openAdjustment()
  const button = form.getByRole('button', { name: 'Registrar ajuste una vez' }); expect(button).toBeDisabled()
  fireEvent.change(form.getByRole('textbox', { name: /Variación en unidades base/ }), { target: { value: quantity } })
  expect(button).toBeDisabled()
  fireEvent.change(form.getByRole('textbox', { name: 'Motivo del ajuste' }), { target: { value: 'Motivo de prueba unitaria' } }); fireEvent.click(button); fireEvent.click(button)
  await screen.findByRole('heading', { name: 'Ajuste registrado por el servidor' })
  expect(fake.writes()).toHaveLength(1); expect(fake.writes()[0]?.[1]?.body).toContain('"quantityDeltaBase":' + quantity)
  await waitFor(() => expect(screen.getByRole('cell', { name: quantity.startsWith('-') ? '18.999999999999' : '21.000000000001' })).toBeInTheDocument())
  expect(screen.queryByRole('form', { name: 'Ajustar lote' })).not.toBeInTheDocument()
  expect(fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/inventory/lots?')).length).toBeGreaterThanOrEqual(2)
})
it('rejects zero, insufficient negative quantity and missing reason before dispatch', async () => {
  const fake = operationServer(); mountOperation(fake, <InventoryPage />); const form = await openAdjustment()
  fireEvent.change(form.getByRole('textbox', { name: 'Motivo del ajuste' }), { target: { value: 'Motivo unitario' } })
  for (const value of ['0', '-21', '0.00000000000000000000000000001']) {
    fireEvent.change(form.getByRole('textbox', { name: /Variación en unidades base/ }), { target: { value } })
    expect(form.getByRole('button', { name: 'Registrar ajuste una vez' })).toBeDisabled()
  }
  expect(fake.writes()).toHaveLength(0)
})
it('keeps an uncertain adjustment blocked after refreshing unchanged or changed balance and after reload', async () => {
  const fake = operationServer(); fake.state.loseAdjustment = true; const view = mountOperation(fake, <InventoryPage />); const form = await openAdjustment()
  fireEvent.change(form.getByRole('textbox', { name: /Variación en unidades base/ }), { target: { value: '1' } }); fireEvent.change(form.getByRole('textbox', { name: 'Motivo del ajuste' }), { target: { value: 'Motivo' } }); fireEvent.click(form.getByRole('button', { name: 'Registrar ajuste una vez' }))
  await waitFor(() => expect(screen.getByTestId('location').textContent).toContain('inventoryPending=adjustment'))
  await refocus(); await waitFor(() => expect(screen.getByRole('cell', { name: '21' })).toBeInTheDocument())
  expect(screen.getByRole('button', { name: 'Ajustar lote BATCH-UNIT' })).toBeDisabled(); expect(fake.writes()).toHaveLength(1)
  view.unmount(); mountOperation(fake, <InventoryPage />, '?inventoryPending=adjustment'); fireEvent.click(screen.getByRole('button', { name: 'Lotes' }))
  expect(await screen.findByRole('button', { name: 'Ajustar lote BATCH-UNIT' })).toBeDisabled(); expect(fake.writes()).toHaveLength(1)
})
it('sets exact minimum only as Owner, labels its absent GET truthfully, and filters with the selected product ID', async () => {
  const fake = operationServer(); mountOperation(fake, <InventoryPage />); const form = within(await pickProduct())
  expect(form.getByText(/El mínimo vigente no aparece en esta consulta/)).toBeInTheDocument()
  fireEvent.change(form.getByRole('textbox', { name: 'Mínimo de stock base' }), { target: { value: '1,000000000001' } }); fireEvent.click(form.getByRole('button', { name: 'Guardar mínimo' }))
  await screen.findByRole('heading', { name: 'Mínimo guardado por el servidor' })
  expect(fake.writes()[0]?.[1]?.body).toBe('{"minimumStockBase":1.000000000001}')
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/inventory/stock?') && String(path).includes('productId=' + id(10)))).toBe(true)
  expect(fake.fetcher.mock.calls.some(([path, init]) => String(path).endsWith('/stock-threshold') && init?.method === 'GET')).toBe(false)
})
it('preserves unknown minimum outcome without retry and restores its blocking marker', async () => {
  const fake = operationServer(); fake.state.loseMinimum = true; mountOperation(fake, <InventoryPage />); const form = within(await pickProduct())
  fireEvent.change(form.getByRole('textbox', { name: 'Mínimo de stock base' }), { target: { value: '0' } }); fireEvent.click(form.getByRole('button', { name: 'Guardar mínimo' }))
  await waitFor(() => expect(screen.getByTestId('location').textContent).toContain('inventoryPending=minimum'))
  expect(form.getByRole('button', { name: 'Guardar mínimo' })).toBeDisabled(); expect(fake.writes()).toHaveLength(1)
})
it('shows cost only as Owner, preserves null cost and does not grant Pharmacist minimum editing', async () => {
  const fake = operationServer(); fake.state.expiring = [{ inventoryLotId: id(30), branchId: id(5), businessProductId: id(10), productName: 'Producto sintético unitario', quantityAvailableBase: n('2'), expirationDate: '2026-10-20', costValue: null, potentialSaleValue: n('2.1234') }]
  const view = mountOperation(fake, <InventoryPage />); fireEvent.click(screen.getByRole('button', { name: 'Próximos a vencer (30 días)' }))
  expect(await screen.findByRole('columnheader', { name: 'Valor de costo' })).toBeInTheDocument(); expect(screen.getByRole('cell', { name: 'No disponible' })).toBeInTheDocument()
  view.unmount(); fake.state.expiring[0] = { ...fake.state.expiring[0]!, costValue: n('123.4567') }
  mountOperation(fake, <InventoryPage />, '', { ...workspace, access: { ...workspace.access, role: 'pharmacist' } }); fireEvent.click(screen.getByRole('button', { name: 'Próximos a vencer (30 días)' }))
  await screen.findByRole('table', { name: /Lotes próximos a vencer/ }); expect(document.querySelector('time[datetime="2026-10-20"]')).toBeInTheDocument(); expect(screen.queryByRole('columnheader', { name: 'Valor de costo' })).not.toBeInTheDocument(); expect(screen.queryByText('S/ 123.4567')).not.toBeInTheDocument()
  expect(screen.queryByRole('form', { name: 'Configurar stock mínimo' })).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})
it('denies Cashier before querying inventory', () => {
  const fake = operationServer(); mountOperation(fake, <InventoryPage />, '', { ...workspace, access: { ...workspace.access, role: 'cashier' } })
  expect(screen.getByText(/Inventario requiere Owner o Pharmacist/)).toBeInTheDocument(); expect(fake.fetcher).not.toHaveBeenCalled()
})
it.each([403, 409, 429])('shows HTTP %s from an adjustment without retry or success', async status => {
  const fake = operationServer(); fake.state.reject = status; mountOperation(fake, <InventoryPage />); const form = await openAdjustment()
  fireEvent.change(form.getByRole('textbox', { name: /Variación en unidades base/ }), { target: { value: '1' } }); fireEvent.change(form.getByRole('textbox', { name: 'Motivo del ajuste' }), { target: { value: 'Motivo' } }); fireEvent.click(form.getByRole('button', { name: 'Registrar ajuste una vez' }))
  await screen.findByText('No pudimos completar la operación de inventario'); expect(fake.writes()).toHaveLength(1)
  expect(screen.queryByRole('heading', { name: 'Ajuste registrado por el servidor' })).not.toBeInTheDocument()
})
it('aborts reads on context change without leaking the previous branch stock', async () => {
  const fake = operationServer(); let finish!: () => void; let signal: AbortSignal | null = null
  const normal = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (path, init) => {
    if (String(path).includes('/inventory/stock?') && String(path).includes('/branches/' + id(5))) { signal = init?.signal as AbortSignal; await new Promise<void>(resolve => { finish = resolve }); return json([{ businessProductId: id(10), quantityAvailableBase: n('999.1234') }]) }
    return normal(path, init)
  })
  const view = mountOperation(fake, <InventoryPage />); await waitFor(() => expect(finish).toBeTypeOf('function'))
  view.changeContext({ ...workspace, branchId: id(99), branch: { ...workspace.branch, id: id(99), name: 'Otra sede unitaria', createdAt: time } })
  expect(signal!.aborted).toBe(true); await act(async () => { finish() })
  expect(screen.queryByRole('cell', { name: '999.1234' })).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})

afterEach(() => { vi.unstubAllGlobals(); localStorage.clear() })

it.each(['manual', 'workbook'])('uses the same exact opening document for %s rows', async (source) => {
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator), {
    locks: { request: async (_key: string, _options: unknown, work: (lock: object) => Promise<void>) => work({}) },
  }))
  const fake = operationServer()
  const previous = fake.fetcher.getMockImplementation()!
  const row = { productCode: '0001', quantityBase: n('12.125000000001'), unitCostBase: n('0.5'), batchNumber: '0007', expirationDate: '2027-12-31' }
  fake.fetcher.mockImplementation(async (path, options) => {
    if (String(path).endsWith('/openings/preview')) return json([row])
    if (String(path).endsWith('/openings')) return json({ id: id(60) }, 201)
    return previous(path, options)
  })
  mountOperation(fake, <InventoryPage />)
  fireEvent.click(await screen.findByText('Registrar existencias iniciales'))
  if (source === 'manual') {
    fireEvent.click(screen.getByText('Agregar filas manualmente'))
    for (const [label, value] of [['Código del producto', row.productCode], ['Cantidad inicial en unidades base', row.quantityBase.literal],
      ['Costo por unidad base', row.unitCostBase.literal], ['Lote de apertura', row.batchNumber], ['Vencimiento del lote de apertura', row.expirationDate]] as const)
      fireEvent.change(screen.getByLabelText(label), { target: { value } })
    fireEvent.click(screen.getByRole('button', { name: 'Agregar al conteo' }))
  } else {
    fireEvent.change(screen.getByLabelText('Archivo de existencias iniciales'), { target: {
      files: [new File(['synthetic workbook transport'], 'opening.xlsx', { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })],
    } })
  }
  const review = await screen.findByRole('table', { name: 'Filas revisadas antes de registrar existencias' })
  expect(within(review).getByRole('cell', { name: '0.5000' })).toBeInTheDocument()
  if (source === 'workbook') {
    expect(screen.queryByText('Agregar filas manualmente')).not.toBeInTheDocument()
    expect(screen.getByText('Retira las filas del Excel antes de cambiar a captura manual.')).toBeVisible()
  }
  expect(fake.writes().filter(([path]) => String(path).endsWith('/openings'))).toHaveLength(0)
  const confirm = screen.getByRole('button', { name: 'Confirmar ingreso de existencias iniciales' })
  expect(confirm).toBeDisabled()
  fireEvent.change(screen.getByLabelText('Referencia del conteo o documento de apertura'), { target: { value: 'Conteo verificado' } })
  fireEvent.click(confirm)
  fireEvent.click(confirm)
  await screen.findByRole('button', { name: 'Actualizar inventario con la apertura confirmada' })
  const [request] = fake.writes().filter(([path]) => String(path).endsWith('/openings'))
  expect(fake.writes().filter(([path]) => String(path).endsWith('/openings'))).toHaveLength(1)
  expect(request?.[1]?.body).toBe('{"reference":"Conteo verificado","rows":[{"productCode":"0001","quantityBase":12.125000000001,"unitCostBase":0.5,"batchNumber":"0007","expirationDate":"2027-12-31"}]}')
  expect(new Headers(request?.[1]?.headers).get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/)
  expect(fake.writes().filter(([path]) => String(path).endsWith('/purchases'))).toHaveLength(0)
})

it('keeps the staged opening read-only after response loss and recovers the same key after reload', async () => {
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator), {
    locks: { request: async (_key: string, _options: unknown, work: (lock: object) => Promise<void>) => work({}) },
  }))
  const fake = operationServer()
  const fallback = fake.fetcher.getMockImplementation()!
  const row = { productCode: '0001', quantityBase: n('12.125000000001'), unitCostBase: n('0.5'), batchNumber: '0007', expirationDate: '2027-12-31' }
  let intent: string | null = null
  const receipts: string[] = []
  fake.fetcher.mockImplementation(async (path, options) => {
    if (String(path).endsWith('/openings/preview')) return json([row])
    if (String(path).endsWith('/openings')) {
      intent = new Headers(options?.headers).get('Idempotency-Key')
      throw new TypeError('Synthetic lost opening acknowledgement')
    }
    if (intent && String(path).endsWith('/operations/' + intent)) {
      receipts.push(intent)
      return json({ requestId: intent, kind: 'inventory-opening-v1', resultJson: JSON.stringify({ id: id(60) }) })
    }
    return fallback(path, options)
  })
  const view = mountOperation(fake, <InventoryPage />)
  fireEvent.click(screen.getByRole('button', { name: 'Registrar existencias iniciales' }))
  fireEvent.change(screen.getByLabelText('Archivo de existencias iniciales'), {
    target: { files: [new File(['Workbook fixture'], 'opening.xlsx')] },
  })
  await screen.findByRole('cell', { name: '0001' })
  fireEvent.change(screen.getByLabelText('Referencia del conteo o documento de apertura'), { target: { value: 'Conteo recuperable' } })
  fireEvent.click(screen.getByRole('button', { name: 'Confirmar ingreso de existencias iniciales' }))
  await screen.findByText('Revisa el archivo o la operación pendiente')
  expect(screen.getByRole('cell', { name: '0001' })).toBeVisible()
  expect(screen.getByRole('button', { name: 'Confirmar ingreso de existencias iniciales' })).toBeDisabled()
  expect(intent).toBeTruthy()
  view.unmount()

  mountOperation(fake, <InventoryPage />)
  fireEvent.click(screen.getByRole('button', { name: 'Revisar apertura pendiente' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Actualizar inventario con la apertura confirmada' }))
  expect(await screen.findByText('Existencias iniciales registradas.')).toBeVisible()
  expect(receipts).toEqual([intent])
  expect(fake.writes().filter(([path]) => String(path).endsWith('/openings'))).toHaveLength(1)
})
