import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, expect, it, vi } from 'vitest'
import { MemoryRouter, Routes, Route, useLocation } from 'react-router'
import { RuntimeProvider } from '../../app/providers/runtime'
import { WorkspaceContext } from '../access'
import type { Workspace } from '../access'
import { createPreviewService } from '../../development/fixtures'
import { HttpClient } from '../../shared/api/http'
import { JsonNumber, parseExactJson, stringifyExactJson } from '../../shared/api/exactJson'
import { CategoriesPage } from './CategoriesPage'
import { ProductsPage } from './ProductsPage'
import { ContextualProductDialog } from './ContextualProductDialog'
import type { BusinessProduct, GlobalProduct, LocalProductInput, PricesInput, ProductUnit, UnitChange } from './api'

// Synthetic transport/component data only. No PostgreSQL, OIDC or commercial operation is executed here.
beforeEach(() => { sessionStorage.clear(); localStorage.clear() })
const id = (value: string) => `019a0162-0000-7000-8000-${value.padStart(12, '0')}`
const n = (value: string) => new JsonNumber(value)
const tenantId = id('2'); const branchId = id('5'); const timestamp = '2026-10-16T12:00:00Z'
const record: BusinessProduct = { id: id('10'), tenantId, globalProductId: null, internalCode: 'UNIT', productType: 'retail', name: 'Producto unitario', categoryId: id('8'),
  brandOrLaboratory: 'Marca unitaria', barcode: null, medicine: null, retailPrice: n('1.0000'), wholesalePrice: null, isActive: true, createdAt: timestamp }
const base: ProductUnit = { id: id('11'), name: 'Unidad', conversionToBase: n('1.000000000000'), isBaseUnit: true, isActive: true }
const box: ProductUnit = { id: id('12'), name: 'Caja de 10', conversionToBase: n('10.000000000000'), isBaseUnit: false, isActive: true }
const workspace: Workspace = { tenantId, branchId, tenantName: 'Negocio unitario', base: `/boticas/${tenantId}/sucursales/${branchId}`,
  session: { userId: id('1') }, branch: { id: branchId, tenantId, legalEntityId: id('4'), name: 'Sede unitaria', isMainHub: false, createdAt: timestamp },
  access: { userId: id('1'), tenantId, branchId, membershipId: id('3'), role: 'owner', membershipIsActive: true, branchAssigned: true, withinSchedule: true,
    licenseStatus: 'trial', licenseStartsAt: null, licenseExpiresAt: null, evaluatedAtUtc: timestamp } }
function json(data: unknown, status = 200) { return new Response(stringifyExactJson(data), { status, headers: { 'Content-Type': 'application/json' } }) }
function server() {
  const createdUnits = new Map<string, ProductUnit[]>()
  const state = { products: [{ ...record }], units: [base, box], unitVersion: 17, presentationPricingEnabled: false, loseUnits: false, globals: [] as GlobalProduct[], loseCreate: false, losePrices: false, loseIdentity: false, rejectStatus: false, failList: false, failCategories: false,
    receipts: new Map<string, { product: BusinessProduct; kind: string }>(), loseAdoption: false, missingReceipt: false }
  const fetcher = vi.fn<typeof fetch>().mockImplementation(async (input, init) => {
    const path = String(input); const method = init?.method ?? 'GET'
    if (path === '/auth/csrf') return json({ requestToken: 'unit-csrf' })
    if (method === 'GET' && path.includes('/operations/')) {
      const requestId = path.split('/').at(-1)!
      const result = state.receipts.get(requestId)
      return !result || state.missingReceipt ? json({ code: 'operation.not_observed' }, 404)
        : json({ requestId, kind: result.kind, resultJson: stringifyExactJson(result.product) })
    }
    if (path.includes('/categories?')) return state.failCategories ? json({ code: 'server.unavailable' }, 503) : json([{ id: id('8'), name: 'Categoría unitaria', isActive: true, createdAt: timestamp }, { id: id('9'), name: 'Medicamentos', tenantId: null, isActive: true, createdAt: timestamp }])
    if (path.endsWith('/catalog/capabilities')) return json({ presentationPricingEnabled: state.presentationPricingEnabled })
    if (path.includes('/global-products?')) return json(state.globals)
    if (path.includes('/inventory/availability?')) return json({ tenantId, branchId: new URL(path, 'https://unit.test').searchParams.get('branchId'), products: [] })
    if (path.includes('/stock-intakes/costs/')) return json({ cost: null })
    if (path.includes('/purchases/costs?')) return json([])
    if (path.includes('/products?')) {
      if (state.failList) return json({ code: 'server.unavailable' }, 503)
      const params = new URL(path, 'https://unit.test').searchParams
      const offset = Number(params.get('offset')); const limit = Number(params.get('limit'))
      const q = params.get('q')?.toLowerCase(); const category = params.get('categoryId'); const status = params.get('status'); const type = params.get('type')
      return json(state.products.filter(row => (!category || row.categoryId === category) && (!type || row.productType === type) &&
        (!status || status === 'all' || row.isActive === (status === 'active')) &&
        (!q || [row.name, row.internalCode, row.brandOrLaboratory, ...(row.medicine?.activeIngredients ?? [])].some(field => field.toLowerCase().includes(q))))
        .slice(offset, offset + limit))
    }
    if (method === 'POST' && path.endsWith('/products/local')) {
      const data = parseExactJson(String(init?.body)) as LocalProductInput
      const created: BusinessProduct = { ...data, internalCode: data.internalCode ?? 'MP-TEST-SERVER', id: id('20'), tenantId, globalProductId: null, createdAt: timestamp, medicine: data.medicine ? { ...data.medicine, activeIngredients: data.medicine.components.map(row => row.ingredient), normalizedStrength: data.medicine.components.map(row => row.strengthNormalized).join(' + ') } : null }
      state.products.push(created)
      createdUnits.set(created.id, [base])
      state.receipts.set(new Headers(init?.headers).get('Idempotency-Key')!, { product: created, kind: 'product-local-v1' })
      if (state.loseCreate) throw new TypeError('Unit-test lost response')
      return json(created, 201)
    }
    if (method === 'POST' && path.endsWith('/products/from-global')) {
      const data = parseExactJson(String(init?.body)) as { globalProductId: string; internalCode: string | null; retailPrice: JsonNumber; wholesalePrice: JsonNumber | null; isActive: boolean; barcode?: string | null }
      const source = state.globals.find(row => row.id === data.globalProductId)!
      const created = { ...source, ...data, internalCode: data.internalCode ?? 'MP-TEST-SERVER', barcode: data.barcode ?? source.barcode, id: id('20'), tenantId, createdAt: timestamp }
      state.products.push(created)
      createdUnits.set(created.id, [base])
      state.receipts.set(new Headers(init?.headers).get('Idempotency-Key')!, { product: created, kind: 'product-adoption-v1' })
      if (state.loseAdoption) throw new TypeError('Synthetic lost adoption acknowledgement')
      return json(created, 201)
    }
    const match = /\/products\/([^/?]+)(?:\/(local-data|prices|status|unit-configuration))?$/.exec(path)
    if (match) {
      const current = state.products.find(row => row.id === match[1])
      if (!current) return json({ code: 'catalog.product_not_found' }, 404)
      if (method === 'GET') return match[2] === 'unit-configuration' ? json({ version: state.unitVersion, presentationPricingEnabled: state.presentationPricingEnabled, units: current.id === record.id ? state.units : createdUnits.get(current.id) ?? [] }) : json({ product: current, revision: '17', units: current.id === record.id ? state.units : createdUnits.get(current.id) ?? [] })
      if (match[2] === 'local-data') {
        const { expectedRevision, ...data } = JSON.parse(String(init?.body))
        if (expectedRevision !== '17') return json({ code: 'catalog.concurrent_change' }, 409)
        Object.assign(current, data)
        if (state.loseIdentity) throw new TypeError('Unit-test lost identity response')
        return json(current)
      }
      if (match[2] === 'prices') {
        Object.assign(current, parseExactJson(String(init?.body)) as PricesInput)
        if (state.losePrices) throw new TypeError('Unit-test lost price response')
        return json(current)
      }
      if (match[2] === 'status') {
        if (state.rejectStatus) return json({ code: 'access.role_denied' }, 403)
        current.isActive = (parseExactJson(String(init?.body)) as { isActive: boolean }).isActive
        return json(current)
      }
      if (match[2] === 'unit-configuration') {
        const data = parseExactJson(String(init?.body)) as { expectedVersion: JsonNumber; units: UnitChange[] }
        if (data.expectedVersion.literal !== String(state.unitVersion)) return json({ code: 'catalog.concurrent_change' }, 409)
        state.units = data.units.map((row, index) => ({ ...row, id: row.id ?? id(String(30 + index)) })); state.unitVersion++
        if (state.loseUnits) throw new TypeError('Synthetic lost unit response')
        return json({ version: state.unitVersion, units: state.units })
      }
    }
    throw new Error('Unexpected catalog test route')
  })
  return { state, fetcher, writes: () => fetcher.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT') }
}
it('opens the category card and applies the filter from the first product page', async () => {
  const fake = server()
  render(<RuntimeProvider runtime={{ service: createPreviewService('owner'), http: new HttpClient(fake.fetcher), preview: false }}>
    <MemoryRouter initialEntries={['/categorias']}><WorkspaceContext.Provider value={workspace}><Routes>
      <Route path="/categorias" element={<CategoriesPage />} /><Route path={workspace.base + '/productos'} element={<ProductsPage />} />
    </Routes></WorkspaceContext.Provider></MemoryRouter></RuntimeProvider>)
  const category = await screen.findByRole('link', { name: 'Categoría unitaria' })
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/products?'))).toBe(false)
  fireEvent.click(category)
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([path]) =>
    String(path).includes('/products?') && String(path).includes('offset=0') && String(path).includes('categoryId=' + id('8')))).toBe(true))
  expect(fake.writes()).toHaveLength(0)
  expect(screen.queryByRole('button', { name: /Crear categoría/ })).not.toBeInTheDocument()
})

function Location() { return <output data-testid="location">{useLocation().search}</output> }
function mount(fake: ReturnType<typeof server>, search = '', context = workspace) {
  const tree = (current: Workspace) => <RuntimeProvider runtime={{ service: createPreviewService('owner'), http: new HttpClient(fake.fetcher), preview: false }}>
    <MemoryRouter initialEntries={['/productos' + search]}><WorkspaceContext.Provider value={current}><ProductsPage /><Location /></WorkspaceContext.Provider></MemoryRouter>
  </RuntimeProvider>
  const view = render(tree(context))
  return { ...view, changeContext: (current: Workspace) => view.rerender(tree(current)) }
}
async function selectProduct() { fireEvent.click(await screen.findByRole('button', { name: 'Editar Producto unitario' })); return screen.findByRole('dialog', { name: 'Editar producto' }) }

it('closes and reopens the pharmacist drawer for the same and another product without writes', async () => {
  const fake = server()
  const other = { ...record, id: id('14'), name: 'Otro producto', internalCode: 'OTHER' }
  const fallback = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation((input, init) => {
    const path = String(input)
    if (path.includes('/operational-products?')) return Promise.resolve(json([record, other]))
    if (path.includes('/operational-categories?') || path.includes('/lots?')) return Promise.resolve(json([]))
    return fallback(input, init)
  })
  mount(fake, '', { ...workspace, access: { ...workspace.access, role: 'pharmacist' } })
  const first = await screen.findByRole('button', { name: 'Ver Producto unitario' })
  fireEvent.click(first)
  const drawer = await screen.findByRole('dialog', { name: record.name })
  fireEvent.click(within(drawer).getByRole('button', { name: 'Existencias' }))
  expect(await within(drawer).findByText('No hay lotes en esta página.')).toBeVisible()
  fireEvent(drawer, new Event('cancel', { cancelable: true }))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  fireEvent.click(first)
  const reopened = screen.getByRole('dialog', { name: record.name })
  expect(within(reopened).getByRole('button', { name: 'Datos' })).toHaveAttribute('aria-pressed', 'true')
  fireEvent.click(within(reopened).getByRole('button', { name: 'Cerrar ' + record.name }))
  fireEvent.click(screen.getByRole('button', { name: 'Ver Otro producto' }))
  const second = within(screen.getByRole('dialog', { name: other.name }))
  expect(second.getByText('Marca unitaria')).toBeVisible()
  expect(second.queryByRole('textbox')).not.toBeInTheDocument()
  expect(second.queryByRole('button', { name: /costos|guardar|editar/i })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})

function mountIntake(fake: ReturnType<typeof server>, source: 'digemid' | 'manual') {
  const onSelectProduct = vi.fn()
  const view = render(<RuntimeProvider runtime={{ service: createPreviewService('owner'), http: new HttpClient(fake.fetcher), preview: false }}>
    <MemoryRouter initialEntries={['/abastecimiento?nueva=1']}><WorkspaceContext.Provider value={workspace}>
      <ContextualProductDialog open source={source} close={() => undefined} initialSearch={source === 'digemid' ? 'referencia' : ''} onSelectProduct={onSelectProduct} />
      <Location />
    </WorkspaceContext.Provider></MemoryRouter>
  </RuntimeProvider>)
  return { ...view, onSelectProduct }
}
async function openDigemid() {
  return within(await screen.findByRole('dialog', { name: 'Producto desde DIGEMID' }))
}
function fillNewPrice(form: ReturnType<typeof within>, value: string) {
  fireEvent.change(form.getByRole('textbox', { name: /Precio de venta (?:base )?\(S\/\)/ }), { target: { value } })
}
async function openTask(task: 'prices' | 'units' | 'status') {
  const detail = within(await selectProduct())
  if (task !== 'status') fireEvent.click(await detail.findByRole('button', { name: 'Precios' }))
  if (task === 'units') fireEvent.click(await detail.findByRole('button', { name: 'Presentaciones registradas' }))
  if (task === 'prices') await detail.findByRole('button', { name: 'Guardar precios' })
  if (task === 'status') {
    const state = await detail.findByRole('combobox', { name: 'Estado del producto' })
    expect(detail.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled()
    fireEvent.change(state, { target: { value: 'inactive' } })
  }
}
async function fillLocal(type: 'retail' | 'medicine' = 'retail') {
  const form = within(await screen.findByRole('dialog', { name: 'Producto manual' }))
  if (type === 'medicine') fireEvent.click(form.getByRole('button', { name: 'Medicamento' }))
  fireEvent.change(await form.findByRole('textbox', { name: 'Nombre del producto' }), { target: { value: 'Nuevo producto unitario' } })
  if (type === 'medicine') fireEvent.change(form.getByRole('textbox', { name: 'Laboratorio' }), { target: { value: 'Fabricante unitario' } })
  else {
    fireEvent.change(form.getByRole('combobox', { name: 'Categoría' }), { target: { value: id('8') } })
    fillNewPrice(form, '1.23')
  }
  return form
}
function expectNoCreationIntent(fake: ReturnType<typeof server>) {
  expect(fake.writes()).toHaveLength(0)
  expect(screen.getByTestId('location')).not.toHaveTextContent('catalogPending')
  expect(sessionStorage.getItem(`medipos-catalog-creation/${workspace.session.userId}/${tenantId}/${branchId}/${workspace.access.membershipId}`)).toBeNull()
}
it('lists real-shaped records without inventing stock and reads presentations/prices from the scoped detail', async () => {
  const fake = server(); mount(fake)
  const name = await screen.findByRole('button', { name: 'Editar Producto unitario' })
  expect(await within(name.closest('li')!).findByText('Categoría unitaria')).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: /Añadir producto/ })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Tabla' }))
  expect(screen.getByRole('table')).toBeVisible()
  expect(screen.getByRole('button', { name: 'Registrar existencias de Producto unitario' })).toBeEnabled()
  const detail = within(await selectProduct())
  const tabs = within(await detail.findByRole('navigation', { name: 'Secciones del producto' }))
  expect(tabs.getAllByRole('button').map(button => button.textContent)).toEqual(['Datos', 'Precios', 'Existencias', 'Costos'])
  const nameInput = detail.getByRole('textbox', { name: 'Nombre del producto' })
  fireEvent.change(nameInput, { target: { value: 'Borrador unitario' } })
  const reads = () => fake.fetcher.mock.calls.map(([path]) => String(path))
  const readsBranches = () => reads().some(path => path.includes('/inventory/availability?') && !path.includes('branchId='))
  expect(readsBranches()).toBe(false)
  expect(reads().some(path => path.includes('/costs') || path.endsWith('/unit-configuration'))).toBe(false)
  fireEvent.click(tabs.getByRole('button', { name: 'Existencias' }))
  expect(await detail.findByText('Sin existencias consultables.')).toBeVisible()
  expect(readsBranches()).toBe(true)
  fireEvent.click(tabs.getByRole('button', { name: 'Costos' }))
  expect(await detail.findByText('Sin costo registrado en los ingresos nuevos.')).toBeVisible()
  expect(reads().some(path => path.includes('/purchases/costs?'))).toBe(true)
  fireEvent.click(tabs.getByRole('button', { name: 'Datos' }))
  expect(nameInput).toBeVisible()
  expect(nameInput).toHaveValue('Borrador unitario')
  fireEvent.click(tabs.getByRole('button', { name: 'Precios' }))
  expect(detail.getByText('Unidad base: Unidad')).toBeVisible()
  expect(detail.queryByRole('button', { name: 'Guardar datos' })).not.toBeInTheDocument()
  fireEvent.click(await detail.findByRole('button', { name: 'Presentaciones registradas' }))
  expect(await detail.findByText(/S\/ 10.00 · Automático/)).toBeInTheDocument()
  const form = within(await screen.findByRole('form', { name: 'Guardar configuración de presentaciones' }))
  expect(form.getByRole('textbox', { name: 'Contenido 2' })).toBeDisabled()
  expect(form.queryByRole('button', { name: 'Quitar' })).not.toBeInTheDocument()
  expect(screen.queryByText('1.0000')).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('paginates with backend offset/limit and preserves true empty pages', async () => {
  const fake = server(); fake.state.products = Array.from({ length: 51 }, (_, index) => ({ ...record, id: id(String(100 + index)), name: `Fila unitaria ${index}` }))
  mount(fake)
  await screen.findByRole('button', { name: 'Editar Fila unitaria 0' })
  fireEvent.click(screen.getByRole('button', { name: 'Página siguiente' }))
  await screen.findByRole('button', { name: 'Editar Fila unitaria 50' })
  expect(screen.queryByRole('button', { name: 'Editar Fila unitaria 0' })).not.toBeInTheDocument()
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/products?offset=50&limit=50'))).toBe(true)
})
it('finds products beyond the original page, combines server filters and resets pagination', async () => {
  const fake = server()
  fake.state.products = Array.from({ length: 51 }, (_, index) => ({ ...record, id: id(String(100 + index)), name: `Fila unitaria ${index}` }))
  fake.state.products[50] = { ...fake.state.products[50]!, brandOrLaboratory: 'Marca %_ especial', isActive: false }
  mount(fake)
  await screen.findByRole('button', { name: 'Editar Fila unitaria 0' })
  expect(screen.queryByRole('button', { name: 'Editar Fila unitaria 50' })).not.toBeInTheDocument()
  fireEvent.change(screen.getByRole('combobox', { name: 'Estado' }), { target: { value: 'all' } })
  await waitFor(() => expect(screen.getByTestId('location')).toHaveTextContent('estado=all'))
  fireEvent.click(await screen.findByRole('button', { name: 'Página siguiente' }))
  await screen.findByRole('button', { name: 'Editar Fila unitaria 50' })
  const reads = () => fake.fetcher.mock.calls.map(([path]) => String(path)).filter(path => path.includes('/products?'))
  const count = reads().length
  fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar en mis productos' }), { target: { value: '%_' } })
  fireEvent.change(screen.getByRole('combobox', { name: 'Categoría' }), { target: { value: id('8') } })
  expect(reads()).toHaveLength(count)
  await waitFor(() => expect(reads().at(-1)).toContain(`offset=0&limit=50&q=%25_&categoryId=${id('8')}`))
  await screen.findByRole('button', { name: 'Editar Fila unitaria 50' })
  expect(screen.queryByRole('navigation', { name: 'Paginación' })).not.toBeInTheDocument()
  fireEvent.change(screen.getByRole('combobox', { name: 'Estado' }), { target: { value: 'active' } })
  await screen.findByText('Sin coincidencias en mis productos')
  fireEvent.click(screen.getByRole('button', { name: 'Restablecer filtros' }))
  await screen.findByRole('button', { name: 'Editar Fila unitaria 0' })
  expect(fake.writes()).toHaveLength(0)
}, 15_000)
it('restores an applied directory page and displays the same actions in table view', async () => {
  const fake = server()
  fake.state.products = Array.from({ length: 51 }, (_, index) => ({ ...record, id: id(String(100 + index)), name: 'Fila portátil ' + index, isActive: false }))
  mount(fake, '?q=port%C3%A1til&estado=inactive&catalogPage=50')
  await screen.findByRole('button', { name: 'Editar Fila portátil 50' })
  expect(screen.queryByRole('button', { name: 'Editar Fila portátil 0' })).not.toBeInTheDocument()
  expect(screen.getByRole('searchbox', { name: 'Buscar en mis productos' })).toHaveValue('portátil')
  expect(screen.queryByRole('link', { name: 'Importar Excel' })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Tabla' }))
  expect(within(screen.getByRole('table')).getByRole('button', { name: 'Editar Fila portátil 50' })).toBeVisible()
  expect(screen.getByTestId('location')).toHaveTextContent('catalogPage=50')
  expect(fake.writes()).toHaveLength(0)
})

it('aborts the previous filter and keeps administrative filters out of the global request', async () => {
  const fake = server()
  const transport = fake.fetcher.getMockImplementation()!
  let obsolete: AbortSignal | null | undefined
  fake.fetcher.mockImplementation((input, init) => {
    if (!String(input).includes('q=anterior')) return transport(input, init)
    obsolete = init?.signal
    return new Promise<Response>((_, reject) => obsolete?.addEventListener('abort', () => reject(obsolete?.reason), { once: true }))
  })
  const directory = mount(fake)
  await screen.findByRole('button', { name: 'Editar Producto unitario' })
  const search = screen.getByRole('searchbox', { name: 'Buscar en mis productos' })
  fireEvent.change(search, { target: { value: 'anterior' } })
  await waitFor(() => {
    expect(obsolete).toBeDefined()
    expect(screen.getByTestId('location')).toHaveTextContent('q=anterior')
  })
  fireEvent.change(search, { target: { value: 'unitario' } })
  await screen.findByRole('button', { name: 'Editar Producto unitario' })
  expect(obsolete?.aborted).toBe(true)
  directory.unmount(); mountIntake(fake, 'digemid')
  await (await openDigemid()).findByText('Sin referencias que coincidan.')
  const global = fake.fetcher.mock.calls.find(([path]) => String(path).includes('/global-products?'))
  expect(String(global?.[0]).split('?')[1]).toBe('offset=0&limit=20&q=referencia&adoption=true')
  expect(fake.writes()).toHaveLength(0)
})

it('creates a general product with a base unit and restores it to the intake grid', async () => {
  const fake = server(); const view = mountIntake(fake, 'manual'); const form = await fillLocal()
  expect(form.getByRole('textbox', { name: 'Precio de venta (S/)' })).toHaveValue('1.23')
  expect(form.queryByText(/Marca|Presentación|Mayorista/)).not.toBeInTheDocument()
  const button = form.getByRole('button', { name: 'Guardar' })
  expectNoCreationIntent(fake)
  fireEvent.click(button); fireEvent.click(button)
  await form.findByText('Producto guardado sin stock.')
  expect(fake.writes()).toHaveLength(1)
  expect(fake.writes()[0]?.[1]?.body).toContain('"retailPrice":1.23')
  expect(fake.writes()[0]?.[1]?.body).toContain('"medicine":null')
  expect(fake.writes()[0]?.[1]?.body).toContain('"initialUnits":[{"name":"Unidad"')
  expect(new Headers(fake.writes()[0]?.[1]?.headers).get('X-CSRF-TOKEN')).toBe('unit-csrf')
  expect(fake.state.products[1]?.brandOrLaboratory).toBe('')
  expect(new Headers(fake.writes()[0]?.[1]?.headers).has('X-MediPOS-Branch')).toBe(false)
  fireEvent.click(form.getByRole('button', { name: 'Agregar al ingreso' }))
  expect(view.onSelectProduct).toHaveBeenCalledOnce()
})
it('requires medicine identity and preserves the structured ingredient and exact presentation factor', async () => {
  const fake = server(); fake.state.presentationPricingEnabled = true; mountIntake(fake, 'manual'); const form = await fillLocal('medicine')
  fireEvent.click(form.getByRole('button', { name: 'Guardar' }))
  expectNoCreationIntent(fake)
  fireEvent.change(form.getByRole('textbox', { name: 'Principio activo 1' }), { target: { value: 'Ingrediente sintético de prueba' } })
  fireEvent.change(form.getByRole('textbox', { name: 'Concentración documentada 1' }), { target: { value: '25 µg' } })
  fireEvent.change(form.getByRole('textbox', { name: 'Forma farmacéutica' }), { target: { value: 'Forma de prueba' } })
  fireEvent.change(form.getByRole('combobox', { name: 'Unidad base de venta' }), { target: { value: 'Unidad' } })
  fillNewPrice(form, '1.23')
  fireEvent.click(form.getByRole('button', { name: 'Agregar presentación' }))
  fireEvent.change(form.getByRole('combobox', { name: 'Presentación 1' }), { target: { value: 'Caja' } })
  fireEvent.change(form.getByRole('textbox', { name: 'Contenido en unidad · 1' }), { target: { value: '12' } })
  const packPrice = form.getByRole('textbox', { name: 'Precio de presentación 1' })
  expect(packPrice).toHaveValue('14.76')
  fireEvent.change(packPrice, { target: { value: '14.50' } })
  fillNewPrice(form, '1.25')
  expect(packPrice).toHaveValue('14.50')
  fireEvent.click(form.getByRole('button', { name: 'Guardar' }))
  await form.findByText('Producto guardado sin stock.')
  expect(fake.writes()).toHaveLength(1)
  expect(fake.writes()[0]?.[1]?.body).toContain('"components":[{"ingredient":"Ingrediente sintético de prueba","strengthNormalized":"25 µg"}]')
  expect(fake.writes()[0]?.[1]?.body).toContain('"conversionToBase":12')
  expect(fake.writes()[0]?.[1]?.body).toMatch(/"retailPricePerPresentation":14\.5(?:0)?/)
  expect(fake.state.products[1]?.categoryId).toBe(id('9'))
}, 15_000)
it('queries unused references and adopts the selected record with one intent', async () => {
  const fake = server(); mountIntake(fake, 'digemid'); const form = await openDigemid()
  await form.findByText('Sin referencias que coincidan.')
  fake.state.globals = [{ ...record, id: id('90'), name: 'Referencia unitaria' }]
  fireEvent.change(form.getByRole('searchbox'), { target: { value: 'unitaria' } })
  fireEvent.click(await form.findByRole('button', { name: 'Añadir Referencia unitaria' }))
  expect(form.queryByRole('textbox', { name: 'Código interno' })).not.toBeInTheDocument()
  fillNewPrice(form, '2.00')
  expectNoCreationIntent(fake)
  const user = userEvent.setup()
  form.getByRole('button', { name: 'Guardar' }).focus()
  await user.keyboard('{Enter}')
  await form.findByText('Producto guardado sin stock.')
  expect(fake.writes()).toHaveLength(1)
  expect(String(fake.writes()[0]?.[0])).toMatch(/\/products\/from-global$/)
  expect(fake.state.products[1]?.globalProductId).toBe(id('90'))
  expect(fake.state.products[1]?.internalCode).toBe('MP-TEST-SERVER')
  expect(new Headers(fake.writes()[0]?.[1]?.headers).get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/)
})
it('blocks adoption of a medicine when the required reference profile is missing', async () => {
  const fake = server()
  fake.state.globals = [{ ...record, id: id('90'), categoryId: id('91'), productType: 'medicine', name: 'Referencia sin ficha', medicine: null }]
  mountIntake(fake, 'digemid')
  const dialog = await openDigemid()
  fireEvent.click(await dialog.findByRole('button', { name: 'Añadir Referencia sin ficha' }))
  expect(dialog.getByText('La referencia no contiene los datos obligatorios del medicamento.')).toBeVisible()
  expect(dialog.getByRole('button', { name: 'Guardar' })).toBeDisabled()
  expectNoCreationIntent(fake)
})
it.each(['manual', 'digemid'] as const)('recovers a lost %s acknowledgement from its original receipt', async source => {
  const fake = server(); fake.state.globals = [{ ...record, id: id('90'), name: 'Referencia recuperable' }]
  fake.state.loseAdoption = true; fake.state.loseCreate = true
  const view = mountIntake(fake, source)
  const form = source === 'manual' ? await fillLocal() : await openDigemid()
  if (source === 'digemid') {
    fireEvent.click(await form.findByRole('button', { name: 'Añadir Referencia recuperable' }))
    fillNewPrice(form, '2.35')
  }
  fireEvent.click(form.getByRole('button', { name: 'Guardar' }))
  await screen.findByRole('dialog', { name: 'Resultado del registro' })
  expect(fake.writes()).toHaveLength(1)
  view.unmount(); mountIntake(fake, source)
  fake.state.missingReceipt = true
  const consult = screen.getByRole('button', { name: 'Comprobar resultado' })
  fireEvent.click(consult)
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/catalog/operations/'))).toBe(true))
  await waitFor(() => expect(screen.getByRole('button', { name: 'Comprobar resultado' })).toBeEnabled())
  expect(screen.queryByRole('button', { name: 'Guardar' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(1)
  fake.state.missingReceipt = false
  fireEvent.click(screen.getByRole('button', { name: 'Comprobar resultado' }))
  await screen.findByText(/· MP-TEST-SERVER/)
  const confirm = screen.getByRole('button', { name: 'Confirmar registro' })
  expect(confirm).toBeDisabled()
  fireEvent.change(screen.getByRole('textbox', { name: 'Código interno verificado' }), { target: { value: 'MP-TEST-SERVER' } })
  fireEvent.click(confirm)
  await screen.findByText('Producto guardado sin stock.')
  expect(fake.writes()).toHaveLength(1)
  expect(screen.getByTestId('location')).not.toHaveTextContent('catalogPending')
})
it('updates prices and status through their official endpoints, refetching actual detail', async () => {
  const fake = server(); mount(fake); await openTask('prices')
  const form = within(screen.getByRole('dialog', { name: 'Editar producto' }))
  fireEvent.change(form.getByRole('textbox', { name: 'Precio minorista por unidad base (S/)' }), { target: { value: '2.12' } })
  fireEvent.click(form.getByRole('button', { name: 'Guardar precios' }))
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('catalogPending'))
  const prices = screen.getByRole('dialog', { name: 'Editar producto' })
  await waitFor(() => expect(within(prices).getByRole('textbox', { name: 'Precio minorista por unidad base (S/)' })).toHaveValue('2.12'))
  fireEvent.click(await within(prices).findByRole('button', { name: 'Cerrar Editar producto' }))
  expect(screen.queryByRole('dialog', { name: 'Editar producto' })).not.toBeInTheDocument()
  await openTask('status')
  const status = within(screen.getByRole('dialog', { name: 'Editar producto' }))
  fireEvent.click(status.getByRole('button', { name: 'Guardar cambios' }))
  await waitFor(() => expect(status.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled())
  expect(fake.writes()).toHaveLength(2)
  expect(String(fake.writes()[1]?.[0])).toMatch(/\/status$/)
  expect(fake.state.products[0]?.isActive).toBe(false)
})
it('does not retry uncertain prices or unlock after an early read without operator review', async () => {
  const fake = server(); fake.state.losePrices = true; mount(fake); await openTask('prices')
  fireEvent.change(screen.getByRole('textbox', { name: 'Precio minorista por unidad base (S/)' }), { target: { value: '2.00' } })
  fireEvent.click(screen.getByRole('button', { name: 'Guardar precios' }))
  const editor = () => within(screen.getByRole('dialog', { name: 'Editar producto' }))
  const recovery = () => within(screen.getByRole('dialog', { name: 'Resultado del cambio de producto' }))
  await waitFor(() => expect(editor().getByRole('button', { name: 'Comprobar resultado' })).toBeEnabled())
  expect(editor().getByRole('button', { name: 'Guardar precios' })).toBeDisabled()
  expect(editor().getByRole('textbox', { name: 'Precio minorista por unidad base (S/)' })).toHaveValue('2.00')
  fireEvent.click(editor().getByRole('button', { name: 'Comprobar resultado' }))
  await screen.findByText(/Producto consultado: Producto unitario/)
  fireEvent.change(recovery().getByRole('textbox', { name: 'Código interno de la solicitud original' }), { target: { value: 'OTRO-CODIGO' } })
  fireEvent.click(recovery().getByRole('checkbox', { name: /Verifiqué el código/ }))
  expect(recovery().getByRole('button', { name: /^Continuar$/ })).toBeDisabled()
  fireEvent.click(recovery().getByRole('button', { name: 'Cerrar Resultado del cambio de producto' }))
  fireEvent.click(editor().getByRole('button', { name: /^Volver a la página$/ }))
  expect(screen.queryByRole('dialog', { name: 'Editar producto' })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Comprobar resultado' }))
  expect(await recovery().findByRole('textbox', { name: 'Código interno de la solicitud original' })).toHaveValue('OTRO-CODIGO')
  fireEvent.change(recovery().getByRole('textbox', { name: 'Código interno de la solicitud original' }), { target: { value: 'UNIT' } })
  fireEvent.click(recovery().getByRole('checkbox', { name: /Verifiqué el código/ }))
  fireEvent.click(recovery().getByRole('button', { name: /^Continuar$/ }))
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('catalogPending'))
  expect(fake.writes()).toHaveLength(1)
})
it('initializes units with the version observed from the server and generated ids, never old PUT', async () => {
  const fake = server(); fake.state.units = []; mount(fake); await openTask('units')
  const form = within(await screen.findByRole('form', { name: 'Guardar configuración de presentaciones' }))
  fireEvent.change(form.getByRole('textbox', { name: 'Nombre de presentación 1' }), { target: { value: 'Unidad' } })
  fireEvent.click(form.getByRole('button', { name: 'Agregar presentación' }))
  fireEvent.change(form.getByRole('textbox', { name: 'Nombre de presentación 2' }), { target: { value: 'Caja' } })
  fireEvent.change(form.getByRole('textbox', { name: 'Contenido 2' }), { target: { value: '10' } })
  expect(screen.getByRole('button', { name: 'Guardar presentaciones' })).toBeEnabled()
  expect(form.getByRole('textbox', { name: 'Contenido 2' })).toHaveValue('10')
  fireEvent.click(screen.getByRole('button', { name: 'Guardar presentaciones' }))
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('catalogPending'))
  expect(fake.writes()).toHaveLength(1)
  expect(String(fake.writes()[0]?.[0])).toMatch(/\/unit-configuration$/)
  expect(fake.writes()[0]?.[1]?.body).toContain('"expectedVersion":17')
  expect(fake.state.units).toHaveLength(2)
})
it.each([false, true])('keeps presentation pricing opt-in and preserves the decimal/version (%s)', async enabled => {
  const fake = server()
  fake.state.presentationPricingEnabled = enabled
  mount(fake)
  await openTask('units')
  const form = within(await screen.findByRole('form', { name: 'Guardar configuración de presentaciones' }))
  const price = 'Precio minorista por presentación 2'
  if (enabled) {
    fireEvent.change(form.getByRole('textbox', { name: price }), { target: { value: '12.35' } })
    fireEvent.click(form.getByText('Mayorista', { selector: 'summary' }))
    fireEvent.change(form.getByRole('combobox', { name: 'Modalidad mayorista 2' }), { target: { value: 'unavailable' } })
  } else {
    expect(form.queryByRole('textbox', { name: price })).not.toBeInTheDocument()
    fireEvent.change(form.getByRole('textbox', { name: 'Nombre de presentación 2' }), { target: { value: 'Caja existente' } })
  }
  fireEvent.click(screen.getByRole('button', { name: 'Guardar presentaciones' }))
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('catalogPending'))
  expect(fake.writes()).toHaveLength(1)
  const body = String(fake.writes()[0]?.[1]?.body)
  expect(body).toContain('"expectedVersion":17')
  if (enabled) expect(body).toContain('"retail":12.35,"wholesaleMode":"unavailable","wholesale":null')
  else expect(body).not.toContain('presentationPrices')
})

it('preserves the reviewed unit revision when a concurrent change rejects the write', async () => {
  const fake = server()
  mount(fake)
  await openTask('units')
  const form = within(await screen.findByRole('form', { name: 'Guardar configuración de presentaciones' }))
  const name = form.getByRole('textbox', { name: 'Nombre de presentación 2' })
  fireEvent.change(name, { target: { value: 'Mi edición' } })
  fake.state.unitVersion = 18
  fake.state.units[1] = { ...box, name: 'Cambio concurrente' }
  fireEvent.click(screen.getByRole('button', { name: 'Guardar presentaciones' }))
  await screen.findAllByRole('alert')
  expect(name).toHaveValue('Mi edición')
  expect(fake.writes()).toHaveLength(1)
  expect(fake.writes()[0]?.[1]?.body).toContain('"expectedVersion":17')
  expect(fake.state.units[1]?.name).toBe('Cambio concurrente')
})

it('preserves ids on rename/deactivation and reconciles lost unit responses without resending', async () => {
  const fake = server(); fake.state.loseUnits = true; mount(fake); await openTask('units')
  const form = within(await screen.findByRole('form', { name: 'Guardar configuración de presentaciones' }))
  fireEvent.change(form.getByRole('textbox', { name: 'Nombre de presentación 2' }), { target: { value: 'Caja LAB' } })
  fireEvent.click(form.getByRole('checkbox', { name: 'Presentación activa 2' }))
  fireEvent.click(screen.getByRole('button', { name: 'Guardar presentaciones' }))
  await within(screen.getByRole('dialog', { name: 'Editar producto' })).findByRole('button', { name: 'Comprobar resultado' })
  await waitFor(() => expect(fake.state.units[1]?.name).toBe('Caja LAB'))
  expect(fake.state.units[1]?.id).toBe(box.id); expect(fake.state.units[1]?.isActive).toBe(false)
  expect(fake.writes()).toHaveLength(1)
  expect(screen.getByTestId('location')).toHaveTextContent('catalogPending=units')
})
it.each([false, true])('uses one Datos save and never sends state after an uncertain identity write (%s)', async loseIdentity => {
  const fake = server()
  fake.state.loseIdentity = loseIdentity
  mount(fake)
  const editor = within(await selectProduct())
  fireEvent.change(await editor.findByRole('textbox', { name: 'Nombre del producto' }), { target: { value: 'Producto corregido' } })
  fireEvent.change(editor.getByRole('combobox', { name: 'Estado del producto' }), { target: { value: 'inactive' } })
  const save = editor.getByRole('button', { name: 'Guardar cambios' })
  fireEvent.click(save)
  if (loseIdentity) {
    await waitFor(() => expect(editor.getByRole('button', { name: 'Comprobar resultado' })).toBeEnabled())
    expect(screen.getByTestId('location')).toHaveTextContent('catalogPending=metadata')
  } else {
    await waitFor(() => expect(fake.writes()).toHaveLength(2))
    await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('catalogPending'))
    expect(String(fake.writes()[1]?.[0])).toMatch(/\/status$/)
  }
  expect(fake.writes()).toHaveLength(loseIdentity ? 1 : 2)
  expect(String(fake.writes()[0]?.[0])).toMatch(/\/local-data$/)
  expect(fake.state.products[0]).toMatchObject({ name: 'Producto corregido', isActive: loseIdentity })
})
it('denies a non-owner route without issuing catalog requests', async () => {
  const fake = server(); mount(fake, '', { ...workspace, access: { ...workspace.access, role: 'cashier' } })
  expect(screen.getByRole('heading', { name: 'Productos requiere acceso de propietario' })).toBeInTheDocument()
  expect(fake.fetcher).not.toHaveBeenCalled()
})
it('shows list failures rather than inventing an empty catalog', async () => {
  const fake = server(); fake.state.failList = true; mount(fake)
  await screen.findByText('No pudimos consultar los productos')
  expect(screen.queryByText('No hay productos en esta página.')).not.toBeInTheDocument()
})
it('keeps missing categories distinct from a successful empty catalog and blocks an unreviewed local creation', async () => {
  const fake = server(); fake.state.failCategories = true; mount(fake)
  await screen.findByText('No pudimos consultar las categorías')
  expect(screen.queryByRole('form', { name: 'Crear producto local' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('handles a definitive authorization rejection without changing status or retrying', async () => {
  const fake = server(); fake.state.rejectStatus = true; mount(fake); await openTask('status')
  fireEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))
  await within(screen.getByRole('dialog', { name: 'Editar producto' })).findByRole('alert')
  expect(screen.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled()
  expect(fake.state.products[0]?.isActive).toBe(true)
  expect(fake.writes()).toHaveLength(1)
})
it('clears the selected product and form across tenant changes instead of displaying cached private data', async () => {
  const fake = server(); const view = mount(fake); await selectProduct()
  const nextTenant = id('99')
  fake.state.products = [{ ...record, tenantId: nextTenant, name: 'Producto del otro contexto' }]
  const next: Workspace = { ...workspace, tenantId: nextTenant, branch: { ...workspace.branch, tenantId: nextTenant }, access: { ...workspace.access, tenantId: nextTenant } }
  view.changeContext(next)
  expect(screen.queryByRole('dialog', { name: 'Editar producto' })).not.toBeInTheDocument()
  await screen.findByRole('button', { name: 'Editar Producto del otro contexto' })
  expect(screen.queryByRole('button', { name: 'Editar Producto unitario' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('does not apply late detail responses after selecting another product', async () => {
  const fake = server(); fake.state.products.push({ ...record, id: id('20'), name: 'Otro producto unitario' })
  const original = fake.fetcher.getMockImplementation()!; let release!: () => void; let signal: AbortSignal | null | undefined
  fake.fetcher.mockImplementation(async (input, init) => {
    if (String(input).endsWith(`/products/${record.id}`)) { signal = init?.signal; await new Promise<void>(resolve => { release = resolve }) }
    return original(input, init)
  })
  mount(fake); fireEvent.click(await screen.findByRole('button', { name: 'Editar Producto unitario' }))
  await waitFor(() => expect(signal).toBeDefined())
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar Editar producto' }))
  fireEvent.click(screen.getByRole('button', { name: 'Editar Otro producto unitario' }))
  const detail = await screen.findByRole('dialog', { name: 'Editar producto' })
  await within(detail).findByText(/Otro producto unitario · Venta general/)
  expect(signal?.aborted).toBe(true)
  await act(async () => release())
  expect(within(detail).queryByText(/^Producto unitario · Venta general/)).not.toBeInTheDocument()
})
