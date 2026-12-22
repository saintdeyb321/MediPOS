import { afterEach, describe, expect, it, vi } from 'vitest'
import { refocus } from '../../test/refocus'
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { focusManager, useQueryClient } from '@tanstack/react-query'
import userEvent from '@testing-library/user-event'
import { useEffect, useState } from 'react'
import { Link, MemoryRouter, Route, Routes, useLocation } from 'react-router'
import { RuntimeProvider } from '../../app/providers/runtime'
import { AppRoutes } from '../../app/router/routes'
import { WorkspaceContext } from '../access'
import type { OperationalAccess, Workspace } from '../access'
import { createPreviewService } from '../../development/fixtures'
import { HttpClient } from '../../shared/api/http'
import { JsonNumber, parseExactJson, stringifyExactJson } from '../../shared/api/exactJson'
import { array, decimal, object, oneOf, uint, uuid } from '../../shared/api/contracts'
import { multiply, roundEven4, add, decimalLabel, zero } from '../../shared/api/decimal'
import type { ProductMatch } from '../catalog'
import type { OpenCashSession } from '../cash'
import type { SaleLineInput, SaleState, SalePaymentInput } from './sales.api'
import type { InternalTicket } from './tickets.api'
import { PosPage } from './PosPage'
import { emptyCart, VolatileCartContext } from './volatileCart'
import { NavigationRegistry, type Protection } from '../../shared/ui/NavigationProtection'

// Synthetic component/transport tests only; real PostgreSQL/Google acceptance is separate.
const id = (last: string) => `019a0162-0000-7000-8000-${last.padStart(12, '0')}`
const tenantId = id('2'); const branchId = id('5'); const userId = id('1'); const membershipId = id('3'); const saleId = id('40')
const n = (text: string) => new JsonNumber(text)
const product: ProductMatch = { businessProductId: id('11'), name: 'Producto de prueba unitaria', productType: 'retail', brandOrLaboratory: 'Marca', internalCode: 'TEST', barcode: null,
  retailPrice: n('0.1'), wholesalePrice: null, quantityAvailableBase: n('20'), units: [
    { id: id('12'), name: 'Tableta', conversionToBase: n('1'), isBaseUnit: true, isActive: true },
    { id: id('13'), name: 'Caja de 10', conversionToBase: n('10'), isBaseUnit: false, isActive: true },
  ] }
const cash: OpenCashSession = { cashSessionId: id('30'), tenantId, branchId, membershipId, openingAmount: n('0.10'), openedAt: '2026-10-15T00:00:00Z', openedByActorId: userId }
const emptySale = (): SaleState => ({ saleId, tenantId, branchId, cashSessionId: cash.cashSessionId, sellerMembershipId: membershipId,
  status: 'draft', totalAmount: n('0'), version: 1, createdAt: '2026-10-15T00:00:00Z', updatedAt: '2026-10-15T00:00:00Z', lines: [] })
function withLines(quantity = '2', version = 2): SaleState {
  return { ...emptySale(), version, totalAmount: roundEven4(multiply(n(quantity), product.retailPrice)), lines: [{ saleLineId: id('41'),
    businessProductId: product.businessProductId, productUnitIdSnapshot: product.units[0]!.id, productNameSnapshot: product.name,
    quantity: n(quantity), baseQuantity: n(quantity), unitNameSnapshot: 'Tableta', conversionToBaseSnapshot: n('1'), priceKind: 'retail',
    unitPriceSnapshot: product.retailPrice, lineTotal: roundEven4(multiply(n(quantity), product.retailPrice)) }] }
}
function context(): Workspace {
  return { tenantId, branchId, tenantName: 'Unit test', base: `/boticas/${tenantId}/sucursales/${branchId}`,
    session: { userId }, branch: { id: branchId, tenantId, legalEntityId: id('4'), name: 'Sede unitaria', isMainHub: false, createdAt: '2026-10-15T00:00:00Z' },
    access: { userId, tenantId, branchId, membershipId, role: 'owner', membershipIsActive: true, branchAssigned: true, withinSchedule: true,
      licenseStatus: 'trial', licenseStartsAt: null, licenseExpiresAt: null, evaluatedAtUtc: '2026-10-15T00:00:00Z' } }
}
function json(data: unknown, status = 200) { return new Response(stringifyExactJson(data), { status, headers: { 'Content-Type': 'application/json' } }) }
const lineInput = object<SaleLineInput>({ businessProductId: uuid, productUnitId: uuid, quantity: decimal, priceKind: oneOf('retail', 'wholesale') })
function server() {
  const state = { cash: cash as OpenCashSession | null, sale: null as SaleState | null, loseOpen: false, storeOpen: true, loseCreate: false,
    loseSave: false, conflict: false, denySave: false, failReads: false,
    loseConfirm: false, storeConfirm: true, confirmFailure: 0, confirmConflict: false, failTicket: false, malformedConfirm: false,
    loseVoid: false, storeVoid: true, voidFailure: 0, payments: [] as SalePaymentInput[] }
  const fetcher = vi.fn<typeof fetch>().mockImplementation(async (input, init) => {
    const path = String(input); const method = init?.method ?? 'GET'
    if (path === '/auth/csrf') return json({ requestToken: 'unit-test-csrf' })
    if (method === 'GET' && path.includes('/operations/')) return json({ requestId: path.split('/').at(-1), kind: 'sale-draft', resultJson: stringifyExactJson(emptySale()) })
    if (path.includes('/products/search?')) return json({ directMatches: [product], equivalentInBranch: [], otherBranchAvailability: [] })
    if (path.includes('/pos-products?')) return json([product])
    if (path.endsWith('/cash-sessions/current')) return json({ session: state.cash })
    if (method === 'POST' && path.endsWith('/cash-sessions')) {
      if (state.storeOpen) state.cash = cash
      if (state.loseOpen) throw new TypeError('unit-test lost response')
      return json(cash, 201)
    }
    if (method === 'POST' && path.endsWith('/sales')) { state.sale = emptySale(); if (state.loseCreate) throw new TypeError('unit-test lost response'); return json(state.sale, 201) }
    if (method === 'POST' && path.endsWith('/confirm')) {
      if (state.confirmConflict) { state.sale = withLines('3', 3); return json({ code: 'sale.concurrent_edit' }, 409) }
      if (state.confirmFailure) return json({ code: state.confirmFailure === 403 ? 'access.license_denied' : state.confirmFailure === 409 ? 'inventory.insufficient_stock' : 'api.rate_limited' }, state.confirmFailure)
      const payload = object<{ expectedVersion: number; payments: SalePaymentInput[] }>({ expectedVersion: uint,
        payments: array(object({ method: oneOf('cash', 'yape', 'plin', 'card', 'transfer'), amount: decimal })) })(parseExactJson(String(init?.body)))
      if (state.storeConfirm) { state.sale = { ...state.sale!, status: 'confirmed', version: payload.expectedVersion + 1 }; state.payments = payload.payments }
      if (state.loseConfirm) throw new TypeError('unit-test lost confirmation response')
      if (state.malformedConfirm) return json({ saleId })
      return json({ saleId, totalAmount: state.sale!.totalAmount, confirmedAt: '2026-10-16T12:00:00Z', version: state.sale!.version,
        payments: state.payments.map((payment, index) => ({ ...payment, salePaymentId: id(String(70 + index)) })) })
    }
    if (method === 'POST' && path.endsWith('/void')) {
      if (state.voidFailure) return json({ code: state.voidFailure === 403 ? 'sale.forbidden_void' : 'sale.insufficient_cash' }, state.voidFailure)
      if (state.storeVoid) state.sale = { ...state.sale!, status: 'voided', version: state.sale!.version + 1 }
      if (state.loseVoid) throw new TypeError('Unit-test lost void response')
      return json({ saleId, voidedAt: '2026-10-16T12:01:00Z', version: state.sale!.version, paymentReversalCount: 2, stockReversalCount: 1 })
    }
    if (path.endsWith('/ticket')) {
      if (state.failTicket) return json({ code: 'server.unavailable' }, 503)
      const sale = state.sale!
      const ticket: InternalTicket = { saleId, cashSessionId: cash.cashSessionId, ticketNumber: 'MP-UNIT-TEST',
        currentDisplayData: { tenantId, branchId, businessName: 'Negocio unitario', legalEntityId: id('4'), legalName: 'Prueba', ruc: 'NO-FISCAL',
          branchName: 'Sede unitaria', sellerMembershipId: membershipId, sellerUserId: userId, sellerDisplayName: 'Vendedor de prueba' },
        saleDateTime: '2026-10-16T12:00:00Z', status: sale.status === 'voided' ? 'voided' : 'confirmed', statusLabel: sale.status === 'voided' ? 'ANULADA' : 'CONFIRMADA', isVoided: sale.status === 'voided', voidedAt: sale.status === 'voided' ? '2026-10-16T12:01:00Z' : null, voidReason: sale.status === 'voided' ? 'Motivo unitario' : null,
        lines: sale.lines.map(line => ({ productName: line.productNameSnapshot, unitName: line.unitNameSnapshot, quantity: line.quantity,
          baseQuantity: line.baseQuantity, conversionToBase: line.conversionToBaseSnapshot, unitPrice: line.unitPriceSnapshot, priceKind: line.priceKind, lineTotal: line.lineTotal, unitPriceBasis: 'BASE_UNIT' })),
        payments: state.payments, totalAmount: sale.totalAmount, documentType: 'INTERNAL_TICKET', footer: 'Documento interno de prueba', supportedPrintWidthsMm: [58, 80] }
      return json(ticket)
    }
    if (method === 'PUT' && path.endsWith('/lines')) {
      if (state.denySave) return json({ code: 'access.license_denied' }, 403)
      if (state.conflict) { state.sale = withLines('3', 2); state.conflict = false; return json({ code: 'sale.concurrent_edit' }, 409) }
      const payload = object<{ expectedVersion: number; lines: SaleLineInput[] }>({ expectedVersion: uint, lines: array(lineInput) })(parseExactJson(String(init?.body)))
      const previous = state.sale!
      state.sale = { ...previous, version: previous.version + 1, lines: payload.lines.map((line, index) => {
        const unit = product.units.find(item => item.id === line.productUnitId)!
        const base = multiply(line.quantity, unit.conversionToBase)
        return { ...withLines().lines[0]!, saleLineId: id(String(50 + index)), productUnitIdSnapshot: unit.id, unitNameSnapshot: unit.name,
          quantity: line.quantity, conversionToBaseSnapshot: unit.conversionToBase, baseQuantity: base, lineTotal: roundEven4(multiply(base, product.retailPrice)) }
      }) }
      state.sale.totalAmount = state.sale.lines.reduce((total, line) => add(total, line.lineTotal), zero)
      if (state.loseSave) throw new TypeError('unit-test lost response')
      return json(state.sale)
    }
    if (method === 'GET' && (path.toLowerCase().endsWith(`/sales/${saleId}`) || path.toLowerCase().endsWith(`/sales/${saleId}/draft`))) {
      if (state.failReads) throw new TypeError('unit-test unavailable read')
      return state.sale ? json(state.sale) : json({ code: 'sale.not_found' }, 404)
    }
    throw new Error('Unexpected unit-test route')
  })
  return { state, fetcher, writes: () => fetcher.mock.calls.filter(([, init]) => init?.method === 'POST' || init?.method === 'PUT') }
}
function Location() { const location = useLocation(); return <output data-testid="location">{location.search}</output> }
function mount(fake: ReturnType<typeof server>, search = '') {
  const runtime = { service: createPreviewService('owner'), http: new HttpClient(fake.fetcher), preview: false }
  const tree = (workspace = context()) => <RuntimeProvider runtime={runtime}><MemoryRouter initialEntries={['/ventas' + search]}><WorkspaceContext.Provider value={workspace}><PosPage /><Location /></WorkspaceContext.Provider></MemoryRouter></RuntimeProvider>
  const view = render(tree())
  return { ...view, changeContext: (workspace: Workspace) => view.rerender(tree(workspace)) }
}
afterEach(() => { vi.unstubAllEnvs(); vi.unstubAllGlobals(); localStorage.clear() })

it('uses direct checkout with the reviewed mixed payment and restores its original sale on reload', async () => {
  vi.stubEnv('VITE_MB02_DIRECT_POSTING', 'true')
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator), {
    locks: { request: async (_key: string, _options: unknown, work: (lock: object) => Promise<void>) => work({}) },
  }))
  const fake = server()
  const fallback = fake.fetcher.getMockImplementation()!
  let intention: string | null = null
  fake.fetcher.mockImplementation(async (input, init) => {
    const path = String(input)
    if (path.endsWith('/checkout')) {
      intention = new Headers(init?.headers).get('Idempotency-Key')
      fake.state.sale = { ...withLines(), status: 'confirmed' }
      throw new TypeError('Lost acknowledgement')
    }
    if (path.endsWith('/operations/' + intention)) return json({ requestId: intention, kind: 'sale-checkout-v1', resultJson: JSON.stringify({ id: saleId }) })
    return fallback(input, init)
  })
  const first = mount(fake)
  await waitFor(() => expect(screen.getByText('Caja abierta')).toBeVisible())
  await select()
  fireEvent.change(await screen.findByRole('textbox', { name: 'Efectivo (S/)' }), { target: { value: '0.10' } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Yape (S/)' }), { target: { value: '0.10' } })
  const submit = screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })
  expect(submit).toBeEnabled()
  fireEvent.click(submit)
  await waitFor(() => expect(intention).toBeTruthy())
  const writes = () => fake.fetcher.mock.calls.filter(([, init]) => init?.method === 'POST')
  expect(writes()).toHaveLength(1)
  expect(String(writes()[0]?.[1]?.body)).toContain('"method":"yape","amount":0.10')
  first.unmount()

  mount(fake)
  fireEvent.click(await screen.findByRole('button', { name: 'Ver venta confirmada y ticket' }))
  await screen.findByText(/VENTA REALIZADA/)
  expect(writes()).toHaveLength(1)
})

it('keeps unsent direct cart lines across SPA navigation and drops them on a fresh mount', async () => {
  vi.stubEnv('VITE_MB02_DIRECT_POSTING', 'true')
  const fake = server()
  const runtime = { service: createPreviewService('owner'), http: new HttpClient(fake.fetcher), preview: false }
  function WorkspaceRoutes() {
    const memory = useState(emptyCart)
    return <WorkspaceContext.Provider value={context()}><VolatileCartContext.Provider value={memory}>
      <Link to="/caja">Ir a caja</Link><Link to="/ventas">Volver al POS</Link>
      <Routes><Route path="/ventas" element={<PosPage />} /><Route path="/caja" element={<h1>Caja de prueba</h1>} /></Routes>
    </VolatileCartContext.Provider></WorkspaceContext.Provider>
  }
  const open = () => render(<RuntimeProvider runtime={runtime}><MemoryRouter initialEntries={['/ventas']}><WorkspaceRoutes /></MemoryRouter></RuntimeProvider>)
  const first = open()
  await screen.findByText('Caja abierta')
  await select()
  expect(await screen.findByText('Ver carrito · 1 líneas')).toBeVisible()
  fireEvent.click(screen.getByRole('link', { name: 'Ir a caja' }))
  expect(screen.getByRole('heading', { name: 'Caja de prueba' })).toBeVisible()
  fireEvent.click(screen.getByRole('link', { name: 'Volver al POS' }))
  expect(await screen.findByText('Ver carrito · 1 líneas')).toBeVisible()
  first.unmount()
  open()
  expect(await screen.findByText('Ver carrito · 0 líneas')).toBeVisible()
  expect(fake.fetcher.mock.calls.filter(([, init]) => init?.method === 'POST')).toHaveLength(0)
})

it('keeps three direct cart lines across uncached AppRoutes, hides them until access, and drops them on reload', async () => {
  vi.stubEnv('VITE_MB02_DIRECT_POSTING', 'true')
  const service = createPreviewService('owner')
  const realAccess = service.access
  const fake = server()
  const items = ['Producto uno', 'Producto dos', 'Producto tres'].map((name, i) => ({
    ...product, name, businessProductId: id(String(101 + i)),
  }))
  const fallback = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation((path, init) => {
    if (String(path).includes('/pos-products?')) {
      const id = new URL(String(path), 'https://unit.test').searchParams.get('productId')
      return Promise.resolve(json(id ? items.filter(item => item.businessProductId === id) : items))
    }
    if (String(path).includes('/products/search?')) {
      const term = new URL(String(path), 'https://unit.test').searchParams.get('q')?.toLowerCase()
      return Promise.resolve(json({ directMatches: items.filter(item => item.name.toLowerCase() === term), equivalentInBranch: [], otherBranchAvailability: [] }))
    }
    return fallback(path, init)
  })
  const runtime = { service, http: new HttpClient(fake.fetcher), preview: false }
  let resetAccess: (() => void) | undefined
  function CaptureCache() {
    const client = useQueryClient()
    useEffect(() => {
      resetAccess = () => { void client.resetQueries({ predicate: query => query.queryKey[1] === tenantId && query.queryKey[2] === branchId && query.queryKey[3] === 'access' }) }
    }, [client])
    return null
  }
  const open = () => render(<RuntimeProvider runtime={runtime}><MemoryRouter initialEntries={[context().base + '/ventas']}><CaptureCache /><AppRoutes /></MemoryRouter></RuntimeProvider>)
  const nav = (name: string) => within(screen.getByRole('navigation', { name: 'Navegación principal' })).getByRole('link', { name })
  async function addProduct(item: ProductMatch) {
    await waitFor(() => expect(screen.getByRole('searchbox')).toBeEnabled())
    await select('1', undefined, item)
  }
  const view = open()
  await waitFor(() => expect(screen.getByRole('main')).toHaveTextContent('Caja abierta'), { timeout: 5000 })
  for (const item of items) await addProduct(item)
  expect(screen.getByText('Ver carrito · 3 líneas')).toBeVisible()

  let resume!: (value: OperationalAccess) => void
  const result = await realAccess(tenantId, branchId)
  vi.spyOn(service, 'access').mockImplementationOnce(() => new Promise(resolve => { resume = resolve }))
  fireEvent.click(nav('Arqueos y cajas'))
  act(() => resetAccess?.())
  expect(await screen.findByText('Verificando acceso a la sucursal…')).toBeVisible()
  expect(screen.queryByRole('searchbox')).not.toBeInTheDocument()
  expect(screen.queryByText('Ver carrito · 3 líneas')).not.toBeInTheDocument()
  await waitFor(() => expect(resume).toBeTypeOf('function'))
  await act(async () => resume(result))
  await screen.findByRole('heading', { name: 'Arqueos y cajas', level: 1 })
  fireEvent.click(nav('Punto de venta'))
  expect(await screen.findByText('Ver carrito · 3 líneas')).toBeVisible()

  expect(fake.writes()).toHaveLength(0)
  view.unmount()
  open()
  expect(await screen.findByText('Ver carrito · 0 líneas')).toBeVisible()
  await addProduct(items[0]!)
  expect(await screen.findByText('Ver carrito · 1 líneas')).toBeVisible()
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar sesión' }))
  await screen.findByRole('button', { name: 'Continuar con Google' })
  expect(screen.queryByText('Ver carrito · 1 líneas')).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
}, 15_000)

it('retains direct cart during idle renewal but clears on session, actor, branch, drawer and permission changes', async () => {
  vi.stubEnv('VITE_MB02_DIRECT_POSTING', 'true')
  const service = createPreviewService('owner')
  const realAccess = service.access
  let restricted = false
  let session = { userId, issuedAtUtc: '2099-01-01T00:00:00Z', expiresAtUtc: '2099-01-01T10:00:00Z', activityExpiresAtUtc: '2099-01-01T04:00:00Z' }
  service.access = async (...args) => {
    const value = await realAccess(...args)
    if (restricted) return { ...value, isAllowed: false, code: 'access.role_denied' }
    return { ...value, context: { ...value.context!, userId: session.userId,
      membershipId: session.userId === userId ? membershipId : id('98') } }
  }
  const readSession = vi.spyOn(service, 'session').mockImplementation(async () => session)
  const fake = server()
  const alternateBranch = id('6')
  render(<RuntimeProvider runtime={{ service, http: new HttpClient(fake.fetcher), preview: false }}>
    <MemoryRouter initialEntries={[context().base + '/ventas']}>
      <Link to={'/boticas/' + tenantId + '/sucursales/' + alternateBranch + '/ventas'}>Probar otra sede</Link>
      <Link to={context().base + '/ventas'}>Regresar a sede inicial</Link>
      <AppRoutes />
    </MemoryRouter>
  </RuntimeProvider>)
  const cartSize = (count: number) => screen.findByText('Ver carrito · ' + count + ' líneas')
  async function refreshSession() {
    const reads = readSession.mock.calls.length
    await refocus()
    await waitFor(() => expect(readSession.mock.calls.length).toBeGreaterThan(reads))
  }
  await screen.findByText('Caja abierta')
  await select()
  expect(await cartSize(1)).toBeVisible()
  session = { ...session, activityExpiresAtUtc: '2099-01-01T05:00:00Z' }
  await refreshSession()
  expect(await cartSize(1)).toBeVisible()

  session = { ...session, issuedAtUtc: '2099-01-01T01:00:00Z', expiresAtUtc: '2099-01-01T11:00:00Z' }
  await refreshSession()
  expect(await cartSize(0)).toBeVisible()
  await screen.findByText('Caja abierta')
  await select()
  await cartSize(1)
  fake.state.cash = { ...cash, cashSessionId: id('31') }
  await refocus()
  expect(await cartSize(0)).toBeVisible()

  await select()
  await cartSize(1)
  restricted = true
  await refocus()
  expect(await screen.findByRole('heading', { name: 'Tu acceso está restringido' })).toBeVisible()
  expect(screen.queryByText('Ver carrito · 1 líneas')).not.toBeInTheDocument()
  restricted = false
  fireEvent.click(screen.getByRole('button', { name: 'Comprobar acceso de nuevo' }))
  expect(await cartSize(0)).toBeVisible()

  await select()
  await cartSize(1)
  fake.state.cash = null
  await refocus()
  expect(await cartSize(0)).toBeVisible()

  fake.state.cash = cash
  await refocus()
  await screen.findByText('Caja abierta')
  await select()
  await cartSize(1)
  fake.state.cash = null
  fireEvent.click(screen.getByRole('link', { name: 'Probar otra sede' }))
  expect(await cartSize(0)).toBeVisible()
  fake.state.cash = cash
  fireEvent.click(screen.getByRole('link', { name: 'Regresar a sede inicial' }))
  expect(await cartSize(0)).toBeVisible()
  await screen.findByText('Caja abierta')
  await select()
  await cartSize(1)

  session = { ...session, userId: id('99') }
  fake.state.cash = { ...cash, membershipId: id('98'), openedByActorId: session.userId }
  await refreshSession()
  expect(await cartSize(0)).toBeVisible()
  expect(fake.writes()).toHaveLength(0)
}, 15_000)

async function select(quantity = '2', unitId?: string, selected = product) {
  await waitFor(() => expect(screen.getByRole('searchbox')).toBeEnabled())
  const search = screen.getByRole('searchbox')
  fireEvent.change(search, { target: { value: selected === product ? 'producto' : selected.name } })
  fireEvent.keyDown(search, { key: 'Enter' })
  const presentation = await screen.findByRole('button', { name: `Agregar ${selected.name}` })
  await waitFor(() => expect(presentation).toBeEnabled())
  fireEvent.click(presentation)
  const choice = within(await screen.findByRole('dialog', { name: 'Agregar al ticket' }))
  const button = await choice.findByRole('button', { name: `Agregar al ticket: ${selected.name}` })
  if (unitId) fireEvent.change(choice.getByRole('combobox', { name: /Presentación de/ }), { target: { value: unitId } })
  fireEvent.change(choice.getByRole('textbox', { name: /Cantidad a agregar/ }), { target: { value: quantity } })
  fireEvent.click(button)
}
it('preserves direct payment focus and amount while cash revalidates without allowing a POST', async () => {
  vi.stubEnv('VITE_MB02_DIRECT_POSTING', 'true')
  const fake = server()
  const fallback = fake.fetcher.getMockImplementation()!
  let release: (() => void) | undefined
  let hold = false
  fake.fetcher.mockImplementation(async (path, init) => {
    if (hold && String(path).endsWith('/cash-sessions/current')) await new Promise<void>(resolve => { release = resolve })
    return fallback(path, init)
  })
  mount(fake)
  await screen.findByText('Caja abierta')
  await select()
  const amount = await screen.findByRole('textbox', { name: 'Efectivo (S/)' })
  fireEvent.change(amount, { target: { value: '0.20' } })
  amount.focus()
  const confirm = screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })
  expect(confirm).toBeEnabled()
  hold = true
  await refocus()
  await waitFor(() => expect(release).toBeDefined())
  expect(amount).toBeVisible()
  expect(amount).toHaveFocus()
  expect(amount).toHaveValue('0.20')
  expect(confirm).toBeDisabled()
  fireEvent.click(confirm)
  expect(fake.writes()).toHaveLength(0)
  hold = false
  await act(async () => release?.())
  await waitFor(() => expect(confirm).toBeEnabled())
  expect(amount).toHaveValue('0.20')
})

it('removes a local draft line without blocking navigation or writing to the stored draft', async () => {
  const fake = server(); fake.state.sale = withLines()
  const registry = { entries: new Map<string, Protection>(), notify: vi.fn() }
  const runtime = { service: createPreviewService('owner'), http: new HttpClient(fake.fetcher), preview: false }
  render(<RuntimeProvider runtime={runtime}><MemoryRouter initialEntries={['/ventas?sale=' + saleId]}>
    <WorkspaceContext.Provider value={context()}><NavigationRegistry.Provider value={registry}><PosPage /></NavigationRegistry.Provider></WorkspaceContext.Provider>
  </MemoryRouter></RuntimeProvider>)
  const remove = await screen.findByRole('button', { name: /Quitar.*Tableta/ })
  fireEvent.click(remove)
  expect(screen.queryByRole('button', { name: /Quitar.*Tableta/ })).not.toBeInTheDocument()
  expect([...registry.entries.values()].some(state => state.busy || state.pending)).toBe(false)
  expect(fake.state.sale?.lines).toHaveLength(1)
  expect(fake.writes()).toHaveLength(0)
})
async function openCashForm() {
  fireEvent.click(await screen.findByRole('button', { name: 'Abrir caja' }))
  return screen.getByRole('button', { name: 'Confirmar apertura' })
}
async function createDraft() {
  const button = screen.getByRole('button', { name: 'Cobrar' })
  await waitFor(() => expect(button).toBeEnabled())
  fireEvent.click(button)
  fireEvent.click(button)
  await screen.findByRole('form', { name: 'Pagos de la venta' })
}
async function expectPaymentTotal(amount: string) {
  const payment = within(await screen.findByRole('form', { name: 'Pagos de la venta' }))
  expect(payment.getByText('Total a cobrar').nextElementSibling).toHaveTextContent(`S/ ${amount}`)
}
async function preparePayment(fake: ReturnType<typeof server>) {
  fake.state.sale = withLines()
  const view = mount(fake, '?sale=' + saleId)
  await waitFor(() => expect(screen.getByRole('button', { name: 'Cobrar' })).toBeEnabled())
  fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
  await screen.findByRole('form', { name: 'Pagos de la venta' })
  fireEvent.change(screen.getByRole('textbox', { name: 'Efectivo (S/)' }), { target: { value: '0.10' } })
  fireEvent.change(screen.getByRole('textbox', { name: 'Yape (S/)' }), { target: { value: '0.10' } })
  return view
}
async function prepareVoid(fake: ReturnType<typeof server>) {
  const view = await preparePayment(fake)
  fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
  await screen.findByRole('article', { name: 'Ticket interno' })
  await waitFor(() => expect(screen.getByRole('button', { name: 'Seguir vendiendo sin imprimir' })).toBeEnabled())
  fireEvent.click(screen.getByRole('button', { name: 'Anular esta venta' }))
  fireEvent.change(screen.getByRole('textbox', { name: 'Motivo de anulación' }), { target: { value: ' Motivo unitario ' } })
  return view
}

describe('POS local cart, cash and persisted draft', () => {
  it('voids a confirmed sale once with reason/version, reads the voided ticket and leaves its history visible', async () => {
    const fake = server(); await prepareVoid(fake)
    const button = screen.getByRole('button', { name: 'Confirmar anulación' })
    fireEvent.click(button); fireEvent.click(button)
    await screen.findByText('Ticket interno · ANULADA')
    expect(fake.writes()).toHaveLength(2)
    expect(fake.writes()[1]?.[1]?.body).toBe('{"expectedVersion":3,"reason":"Motivo unitario"}')
    expect(fake.state.sale?.status).toBe('voided')
    expect(screen.queryByRole('button', { name: 'Confirmar venta y registrar pagos' })).not.toBeInTheDocument()
  })
  it('does not interpret an early confirmed state as failure of an uncertain void', async () => {
    const fake = server(); fake.state.loseVoid = true; fake.state.storeVoid = false; const view = await prepareVoid(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar anulación' }))
    await screen.findAllByText(/Que aún aparezca confirmada no demuestra/)
    expect(screen.queryByRole('button', { name: 'Seguir vendiendo sin imprimir' })).not.toBeInTheDocument()
    const search = screen.getByTestId('location').textContent!
    expect(search).toContain('voidPending')
    view.unmount(); mount(fake, search)
    await screen.findByRole('article', { name: 'Ticket interno' })
    expect(screen.getByRole('button', { name: 'Anular esta venta' })).toBeDisabled()
    fake.state.sale = { ...fake.state.sale!, status: 'voided', version: 4 }
    fireEvent.click(screen.getByRole('button', { name: 'Consultar resultado de venta' }))
    await screen.findByText('Ticket interno · ANULADA')
    expect(fake.writes()).toHaveLength(2)
  })
  it.each([403, 409])('does not retry a rejected void %s or claim a reversal', async status => {
    const fake = server(); fake.state.voidFailure = status; await prepareVoid(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar anulación' }))
    await screen.findByText('Revisa el resultado antes de cobrar de nuevo')
    await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('voidPending'))
    expect(fake.writes()).toHaveLength(2)
    expect(fake.state.sale?.status).toBe('confirmed')
    expect(screen.queryByText('Ticket interno · ANULADA')).not.toBeInTheDocument()
  })
  it('confirms mixed exact payments once, reads the ticket, prints only on demand and recovers without another POST', async () => {
    const fake = server(); const view = await preparePayment(fake)
    const print = vi.spyOn(window, 'print').mockImplementation(() => {})
    expect(fake.writes()).toHaveLength(0)
    const confirm = screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })
    fireEvent.click(confirm); fireEvent.click(confirm)
    const ticket = await screen.findByRole('article', { name: 'Ticket interno' })
    expect(within(ticket).getByText('Total registrado: S/ 0.20')).toBeInTheDocument()
    expect(fake.writes()).toHaveLength(1)
    expect(fake.writes()[0]?.[1]?.body).toBe('{"expectedVersion":2,"payments":[{"method":"cash","amount":0.10},{"method":"yape","amount":0.10}]}')
    expect(new Headers(fake.writes()[0]?.[1]?.headers).get('X-CSRF-TOKEN')).toBe('unit-test-csrf')
    expect(print).not.toHaveBeenCalled()
    fireEvent.click(screen.getByRole('button', { name: 'Imprimir ticket interno (opcional)' }))
    expect(print).toHaveBeenCalledTimes(1); print.mockRestore()
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toBeDisabled()
    await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('confirmPending'))
    const search = screen.getByTestId('location').textContent!
    expect(search).not.toContain('confirmPending')
    view.unmount(); mount(fake, search)
    await screen.findByRole('article', { name: 'Ticket interno' })
    expect(screen.queryByRole('button', { name: 'Confirmar venta y registrar pagos' })).not.toBeInTheDocument()
    expect(fake.writes()).toHaveLength(1)
    await waitFor(() => expect(screen.getByRole('button', { name: 'Seguir vendiendo sin imprimir' })).toBeEnabled())
    fireEvent.click(screen.getByRole('button', { name: 'Seguir vendiendo sin imprimir' }))
    expect(screen.getByText('Agrega productos desde el buscador.')).toBeInTheDocument()
    expect(screen.getByText('Caja abierta')).toBeInTheDocument()
    expect(screen.getByTestId('location').textContent).toBe('')
    expect(fake.writes()).toHaveLength(1)
  })
  it('requires a saved cart, exact payment and deliberate activation before confirmation', async () => {
    const fake = server(); await preparePayment(fake)
    const confirm = screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })
    fireEvent.change(screen.getByRole('textbox', { name: 'Yape (S/)' }), { target: { value: '0.11' } })
    expect(confirm).toBeDisabled()
    fireEvent.change(screen.getByRole('textbox', { name: 'Yape (S/)' }), { target: { value: '0.10' } })
    expect(confirm).toBeEnabled()
    fireEvent.submit(screen.getByRole('form', { name: 'Pagos de la venta' }))
    expect(fake.writes()).toHaveLength(0)
    fireEvent.change(screen.getByRole('textbox', { name: /Cantidad en carrito/ }), { target: { value: '3' } })
    expect(confirm).toBeDisabled()
    expect(fake.writes()).toHaveLength(0)
  })
  it.each(['lost', 'malformed'] as const)('reconciles a %s confirmation response by the same sale without resending', async outcome => {
    const fake = server(); fake.state.loseConfirm = outcome === 'lost'; fake.state.malformedConfirm = outcome === 'malformed'
    await preparePayment(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findByRole('article', { name: 'Ticket interno' })
    expect(fake.writes()).toHaveLength(1)
    await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('confirmPending'))
  })
  it('keeps unknown confirmation locked across reload even while reads still show draft, then reconciles a late commit', async () => {
    const fake = server(); fake.state.loseConfirm = true; fake.state.storeConfirm = false
    const view = await preparePayment(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findAllByText(/Incluso si una lectura aún muestra borrador/)
    expect(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })).toBeDisabled()
    const search = screen.getByTestId('location').textContent!
    expect(search).toContain('confirmPending')
    view.unmount(); mount(fake, search)
    await screen.findByText(/Venta recuperada del servidor/)
    expect(screen.queryByRole('button', { name: 'Crear borrador' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Guardar líneas' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeDisabled()
    expect(fake.writes()).toHaveLength(1)
    fake.state.sale = { ...fake.state.sale!, status: 'confirmed', version: 3 }
    fireEvent.click(screen.getByRole('button', { name: 'Consultar resultado de venta' }))
    await screen.findByRole('article', { name: 'Ticket interno' })
    expect(fake.writes()).toHaveLength(1)
  })
  it('preserves uncertainty when confirmation-state reads fail and recovers with GET only', async () => {
    const fake = server(); await preparePayment(fake); fake.state.loseConfirm = true; fake.state.failReads = true
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findAllByText(/Incluso si una lectura aún muestra borrador/)
    expect(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })).toBeDisabled()
    fake.state.failReads = false
    fireEvent.click(screen.getByRole('button', { name: 'Consultar resultado de venta' }))
    await screen.findByRole('article', { name: 'Ticket interno' })
    expect(fake.writes()).toHaveLength(1)
  })
  it('keeps a confirmed POST locked when the state GET fails until the original sale becomes observable', async () => {
    const fake = server(); await preparePayment(fake); fake.state.failReads = true
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findAllByText(/El servidor respondió al envío, pero falta verificar el estado/)
    expect(screen.getByTestId('location')).toHaveTextContent('confirmPending')
    expect(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })).toBeDisabled()
    fake.state.failReads = false
    fireEvent.click(screen.getByRole('button', { name: 'Consultar resultado de venta' }))
    await screen.findByRole('article', { name: 'Ticket interno' })
    expect(fake.writes()).toHaveLength(1)
  })
  it.each([403, 409, 429])('does not retry a definitive confirmation rejection %s or claim success', async status => {
    const fake = server(); fake.state.confirmFailure = status; await preparePayment(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findByText('Revisa el resultado antes de cobrar de nuevo')
    await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('confirmPending'))
    expect(fake.state.sale?.status).toBe('draft')
    expect(fake.writes()).toHaveLength(1)
    expect(screen.queryByRole('article', { name: 'Ticket interno' })).not.toBeInTheDocument()
    if (status === 403) expect(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })).toBeDisabled()
  })
  it('keeps a confirmed sale final when ticket retrieval fails, and retries the ticket only', async () => {
    const fake = server(); fake.state.failTicket = true; await preparePayment(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findByText(/El ticket no pudo recuperarse/)
    expect(screen.queryByRole('button', { name: 'Confirmar venta y registrar pagos' })).not.toBeInTheDocument()
    fake.state.failTicket = false
    fireEvent.click(within(screen.getByText('El ticket no pudo recuperarse').closest('[role=alert]')!).getByRole('button', { name: 'Volver a intentar' }))
    await screen.findByRole('article', { name: 'Ticket interno' })
    expect(fake.writes()).toHaveLength(1)
  })
  it('reconciles a version conflict and requires reviewing new amounts without resending confirmation', async () => {
    const fake = server(); fake.state.confirmConflict = true; await preparePayment(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findByText('Total consultado en el servidor: S/ 0.30')
    expect(screen.getByRole('textbox', { name: 'Efectivo (S/)' })).toHaveValue('')
    expect(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })).toBeDisabled()
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    expect(fake.writes()).toHaveLength(1)
  })
  it('offers sale reconciliation if a later ticket shows a void from another session', async () => {
    const fake = server(); await preparePayment(fake)
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await screen.findByRole('article', { name: 'Ticket interno' })
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Consultar resultado de venta' })).not.toBeInTheDocument())
    fake.state.sale = { ...fake.state.sale!, status: 'voided', version: 4 }
    await refocus()
    await screen.findByText(/El estado del ticket cambió/)
    expect(screen.queryByText(/VENTA REALIZADA/)).not.toBeInTheDocument()
    expect(screen.queryByRole('article', { name: 'Ticket interno' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Anular esta venta' })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Consultar resultado de venta' }))
    await screen.findByText('Ticket interno · ANULADA')
    expect(fake.writes()).toHaveLength(1)
  })
  it('aborts an in-flight confirmation on leaving context and ignores its late response', async () => {
    const fake = server(); const view = await preparePayment(fake)
    const original = fake.fetcher.getMockImplementation()!
    let release!: () => void
    let sentSignal: AbortSignal | null | undefined
    fake.fetcher.mockImplementation(async (input, init) => {
      if (String(input).endsWith('/confirm')) {
        sentSignal = init?.signal
        await new Promise<void>(resolve => { release = resolve })
      }
      return original(input, init)
    })
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' }))
    await waitFor(() => expect(sentSignal).toBeDefined())
    view.unmount()
    expect(sentSignal?.aborted).toBe(true)
    const fresh = server(); mount(fresh)
    await act(async () => { release() })
    expect(screen.queryByRole('article', { name: 'Ticket interno' })).not.toBeInTheDocument()
    expect(screen.getByTestId('location').textContent).toBe('')
    expect(fake.writes()).toHaveLength(1)
    expect(fresh.writes()).toHaveLength(0)
  })
  it('focuses a unique scanned code for local selection without sending a write', async () => {
    const fake = server()
    const original = fake.fetcher.getMockImplementation()!
    fake.fetcher.mockImplementation((path, init) => String(path).includes('/products/search?')
      ? Promise.resolve(json({ directMatches: [{ ...product, barcode: '7500000000010' }], equivalentInBranch: [], otherBranchAvailability: [] }))
      : original(path, init))
    mount(fake)
    const search = screen.getByRole('searchbox')
    search.focus()
    fireEvent.change(search, { target: { value: '7500000000010' } })
    const operator = userEvent.setup()
    await operator.keyboard('{Enter}')
    const choose = await screen.findByRole('button', { name: 'Agregar ' + product.name })
    await waitFor(() => expect(choose).toHaveFocus())
    expect(screen.queryByRole('dialog', { name: 'Agregar al ticket' })).not.toBeInTheDocument()
    await operator.keyboard('{Enter}')
    expect(await screen.findByRole('dialog', { name: 'Agregar al ticket' })).toBeInTheDocument()
    expect(fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/products/search?'))).toHaveLength(1)
    expect(fake.writes()).toHaveLength(0)
  })

  it('retains multiple presentations across searches, edits/removes quantities, and never writes on selection', async () => {
    const fake = server(); mount(fake); await select()
    await select('1', product.units[1]!.id)
    const cart = within(screen.getByRole('region', { name: 'Ticket en preparación' }))
    expect(cart.getByText('2 líneas')).toBeInTheDocument()
    expect(cart.getByText('S/ 1.20')).toBeInTheDocument()
    fireEvent.change(screen.getByRole('searchbox'), { target: { value: '' } })
    expect(cart.getByText('2 líneas')).toBeInTheDocument()
    fireEvent.change(cart.getByRole('textbox', { name: /Cantidad en carrito.*Tableta/ }), { target: { value: '0.3' } })
    expect(cart.getByText('S/ 1.03')).toBeInTheDocument()
    fireEvent.click(cart.getByRole('button', { name: /Quitar.*Caja de 10/ }))
    expect(cart.getByText('1 líneas')).toBeInTheDocument()
    expect(fake.writes()).toHaveLength(0)
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeEnabled()
    expect(screen.queryByRole('heading', { name: 'Borrador en el servidor' })).not.toBeInTheDocument()
  })
  it('offers base units and blocks an unverified medicine package even with enough loose stock', async () => {
    const medicine = { ...product, productType: 'medicine' as const }
    const fake = server()
    const fallback = fake.fetcher.getMockImplementation()!
    fake.fetcher.mockImplementation((path, init) => {
      const route = String(path)
      if (route.includes('/products/search?')) return Promise.resolve(json({ directMatches: [medicine], equivalentInBranch: [], otherBranchAvailability: [] }))
      if (route.includes('/pos-products?')) return Promise.resolve(json([medicine]))
      return fallback(path, init)
    })
    mount(fake)
    const search = await screen.findByRole('searchbox')
    fireEvent.change(search, { target: { value: medicine.name } })
    fireEvent.keyDown(search, { key: 'Enter' })
    fireEvent.click(await screen.findByRole('button', { name: `Agregar ${medicine.name}` }))
    const dialog = within(await screen.findByRole('dialog', { name: 'Agregar al ticket' }))
    expect(await dialog.findByRole('option', { name: /Caja de 10.*Empaque sin verificar/ })).toBeDisabled()
    expect(dialog.getByRole('option', { name: /Tableta/ })).toBeEnabled()
    expect(fake.writes()).toHaveLength(0)
  }, 15_000)
  it('blocks evident aggregate shortage and invalid quantities before any write', async () => {
    const fake = server(); mount(fake); await select('1')
    await select('2', product.units[1]!.id)
    expect(within(screen.getByRole('region', { name: 'Ticket en preparación' })).getByRole('status')).toHaveTextContent(/supera el stock/)
    fireEvent.change(screen.getByRole('textbox', { name: /Cantidad en carrito/ }), { target: { value: '21' } })
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeDisabled()
    expect(fake.writes()).toHaveLength(0)
  })
  it('opens cash once and uses the scoped acknowledgement without rereading current cash', async () => {
    const fake = server(); fake.state.cash = null; mount(fake); await select()
    expect(screen.queryByRole('button', { name: 'Cobrar' })).not.toBeInTheDocument()
    const button = await openCashForm()
    fireEvent.change(screen.getByRole('textbox', { name: /Monto inicial/ }), { target: { value: '0.10' } })
    expect(fake.writes()).toHaveLength(0)
    fireEvent.click(button); fireEvent.click(button)
    await screen.findByText('Caja abierta')
    expect(fake.writes()).toHaveLength(1)
    expect(fake.writes()[0]?.[1]?.body).toBe('{"openingAmount":0.10}')
    expect(new Headers(fake.writes()[0]?.[1]?.headers).get('X-CSRF-TOKEN')).toBe('unit-test-csrf')
    expect(fake.fetcher.mock.calls.filter(([path]) => String(path).endsWith('/cash-sessions/current'))).toHaveLength(1)
    expect(screen.getByTestId('location').textContent).not.toContain('cashPending')
  })
  it('cancels an older cash read before adopting an opening and still observes a later closure', async () => {
    const fake = server()
    fake.state.cash = null
    const respond = fake.fetcher.getMockImplementation()!
    let finishOpening: (() => void) | undefined
    let finishOldRead: (() => void) | undefined
    let oldReadSignal: AbortSignal | null | undefined
    fake.fetcher.mockImplementation(async (path, request) => {
      if (request?.method === 'POST' && String(path).endsWith('/cash-sessions')) {
        await new Promise<void>(resolve => { finishOpening = resolve })
      } else if (finishOpening && !oldReadSignal && String(path).endsWith('/cash-sessions/current')) {
        oldReadSignal = request?.signal
        await new Promise<void>(resolve => { finishOldRead = resolve })
        return json({ session: null })
      }
      return respond(path, request)
    })
    const view = mount(fake)
    const refocus = () => act(() => { focusManager.setFocused(false); focusManager.setFocused(true) })
    try {
      const button = await openCashForm()
      fireEvent.change(screen.getByRole('textbox', { name: /Monto inicial/ }), { target: { value: '0' } })
      fireEvent.click(button)
      await waitFor(() => expect(finishOpening).toBeTypeOf('function'))
      refocus()
      await waitFor(() => expect(finishOldRead).toBeTypeOf('function'))
      await act(async () => finishOpening!())
      await screen.findByText('Caja abierta')
      expect(oldReadSignal?.aborted).toBe(true)
      await act(async () => finishOldRead!())
      expect(screen.queryByRole('button', { name: 'Abrir caja' })).not.toBeInTheDocument()
      fake.state.cash = null
      refocus()
      await screen.findByRole('button', { name: 'Abrir caja' })
      expect(fake.writes()).toHaveLength(1)
    } finally {
      view.unmount()
      focusManager.setFocused(undefined)
    }
  })

  it('rejects a cash-opening acknowledgement for another membership and keeps an unresolved operation blocked', async () => {
    const fake = server(); fake.state.cash = null
    const respond = fake.fetcher.getMockImplementation()!
    fake.fetcher.mockImplementation((path, request) => request?.method === 'POST' && String(path).endsWith('/cash-sessions')
      ? Promise.resolve(json({ ...cash, membershipId: id('99') }, 201))
      : respond(path, request))
    mount(fake)
    const button = await openCashForm()
    fireEvent.change(screen.getByRole('textbox', { name: /Monto inicial/ }), { target: { value: '0' } })
    fireEvent.click(button)
    await waitFor(() => expect(fake.fetcher.mock.calls.filter(([path]) => String(path).endsWith('/cash-sessions/current'))).toHaveLength(2))
    expect(screen.queryByText('Caja abierta')).not.toBeInTheDocument()
    expect(screen.getByTestId('location')).toHaveTextContent('cashPending')
    expect(fake.writes()).toHaveLength(1)
  })
  it('reconciles a lost cash-opening response by reads, without a second opening', async () => {
    const fake = server(); fake.state.cash = null; fake.state.loseOpen = true; mount(fake)
    const button = await openCashForm()
    fireEvent.change(screen.getByRole('textbox', { name: /Monto inicial/ }), { target: { value: '0' } }); fireEvent.click(button)
    await screen.findByText('Caja abierta')
    expect(fake.writes()).toHaveLength(1)
    expect(screen.queryByRole('button', { name: 'Abrir caja' })).not.toBeInTheDocument()
  })
  it('keeps an unresolved cash opening blocked across reload when current is still null', async () => {
    const fake = server(); fake.state.cash = null; fake.state.loseOpen = true; fake.state.storeOpen = false
    const view = mount(fake); const button = await openCashForm()
    fireEvent.change(screen.getByRole('textbox', { name: /Monto inicial/ }), { target: { value: '0' } }); fireEvent.click(button)
    await screen.findByText(/La apertura tiene un resultado pendiente/)
    const search = screen.getByTestId('location').textContent!; view.unmount(); mount(fake, search)
    await screen.findByText(/La apertura tiene un resultado pendiente/)
    expect(screen.queryByRole('button', { name: 'Abrir caja' })).not.toBeInTheDocument()
    expect(fake.writes()).toHaveLength(1)
  })
  it('creates once on command, persists exact inputs/expectedVersion, and restores the same draft after reload', async () => {
    const fake = server(); const view = mount(fake); await select(); expect(fake.writes()).toHaveLength(0)
    await createDraft()
    await screen.findByText(/Venta preparada/)
    expect(fake.writes()).toHaveLength(2)
    expect(fake.writes()[1]?.[1]?.body).toContain('"expectedVersion":1')
    expect(fake.writes()[1]?.[1]?.body).toContain('"quantity":2')
    await expectPaymentTotal('0.20')
    const search = screen.getByTestId('location').textContent!; expect(search).toContain('sale=' + saleId)
    view.unmount(); mount(fake, search)
    await screen.findByText(/Venta recuperada del servidor/)
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeEnabled()
    expect(fake.fetcher.mock.calls.some(([path]) => String(path).endsWith(`/sales/${saleId}/draft`))).toBe(true)
    expect(fake.writes()).toHaveLength(2)
    expect(fake.writes().some(([path]) => /confirm|payments|ticket/.test(String(path)))).toBe(false)
  })
  it('reconciles lost line-save responses on the same ID without resending', async () => {
    const fake = server(); fake.state.loseSave = true; mount(fake); await select(); await createDraft()
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    await screen.findByText(/Venta preparada y verificada/)
    expect(fake.writes()).toHaveLength(2)
    expect(screen.getByRole('button', { name: 'Confirmar venta y registrar pagos' })).toBeDisabled()
  })
  it('allows editing the same recovered UUID when the URL uses uppercase letters', async () => {
    const fake = server(); fake.state.sale = withLines(); mount(fake, '?sale=' + saleId.toUpperCase())
    await screen.findByText(/Venta recuperada del servidor/)
    fireEvent.change(screen.getByRole('textbox', { name: /Cantidad en carrito/ }), { target: { value: '3' } })
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeEnabled()
    expect(fake.writes()).toHaveLength(0)
  })
  it('restores both presentations and exact totals, then explicitly persists removal with the recovered version', async () => {
    const fake = server(); const view = mount(fake); await select('2')
    await select('1', product.units[1]!.id)
    await createDraft()
    await expectPaymentTotal('1.20')
    await waitFor(() => expect(screen.getByTestId('location')).toHaveTextContent('sale=' + saleId))
    const search = screen.getByTestId('location').textContent!
    view.unmount(); mount(fake, search)
    await screen.findByText(/Venta recuperada del servidor/)
    const cart = within(screen.getByRole('region', { name: 'Ticket en preparación' }))
    expect(cart.getByRole('textbox', { name: /Cantidad en carrito.*Tableta/ })).toHaveValue('2')
    expect(cart.getByRole('textbox', { name: /Cantidad en carrito.*Caja de 10/ })).toHaveValue('1')
    expect(cart.getByText('S/ 1.20')).toBeInTheDocument()
    expect(fake.writes()).toHaveLength(2)
    fireEvent.click(cart.getByRole('button', { name: /Quitar.*Caja de 10/ }))
    expect(fake.writes()).toHaveLength(2)
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    await expectPaymentTotal('0.20')
    expect(fake.writes()).toHaveLength(3)
    expect(fake.writes()[2]?.[1]?.body).toContain('"expectedVersion":2')
    expect(fake.state.sale?.lines).toHaveLength(1)
  })
  it('blocks another save when reconciliation fails, then recovers by reads only', async () => {
    const fake = server(); fake.state.loseSave = true; fake.state.failReads = true; mount(fake); await select()
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    await screen.findByText(/No pudimos confirmar el resultado/)
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeDisabled()
    await waitFor(() => expect(screen.getByRole('button', { name: 'Consultar venta pendiente' })).toBeEnabled())
    fake.state.failReads = false
    fireEvent.click(screen.getByRole('button', { name: 'Consultar venta pendiente' }))
    await waitFor(() => expect(screen.getByRole('button', { name: 'Cobrar' })).toBeEnabled())
    expect(decimalLabel(fake.state.sale!.totalAmount, 2)).toBe('0.20')
    expect(fake.writes()).toHaveLength(2)
  })
  it('does not edit a restored draft attached to another cash session or another seller', async () => {
    const fake = server(); fake.state.sale = { ...withLines(), sellerMembershipId: id('90'), cashSessionId: id('91') }
    mount(fake, '?sale=' + saleId)
    await screen.findByText(/Venta recuperada del servidor/)
    expect(screen.getByText(/pertenece a otra membresía/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeDisabled()
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toBeDisabled()
    expect(fake.writes()).toHaveLength(0)
  })
  it('recovers the current draft after a creation receipt instead of restoring its stale empty snapshot', async () => {
    const fake = server(); fake.state.sale = withLines('3'); mount(fake, '?draftPending=' + id('60'))
    fireEvent.click(await screen.findByRole('button', { name: 'Consultar constancia del borrador original' }))
    await waitFor(() => expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('3'))
    await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('draftPending'))
    expect(fake.fetcher.mock.calls.some(([path]) => String(path).endsWith(`/sales/${saleId}/draft`))).toBe(true)
    expect(fake.writes()).toHaveLength(0)
  })
  it('preserves an unsaved cart when creation receipt recovery finds different persisted lines', async () => {
    const fake = server(); fake.state.loseCreate = true; mount(fake); await select('2')
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    const recover = await screen.findByRole('button', { name: 'Consultar constancia del borrador original' })
    await waitFor(() => expect(recover).toBeEnabled())
    fake.state.sale = withLines('3'); fireEvent.click(recover)
    await screen.findByRole('button', { name: 'Conservar mi carrito revisado' })
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    expect(screen.getByText('Total consultado en el servidor: S/ 0.30')).toBeInTheDocument()
    expect(fake.writes()).toHaveLength(1)
  })
  it('recovers a known draft on demand without creating a new one', async () => {
    const fake = server(); fake.state.sale = withLines(); mount(fake, '?draftPending=1')
    fireEvent.click(screen.getByText('Recuperación excepcional por identificador'))
    fireEvent.change(screen.getByRole('textbox', { name: 'Identificador de la venta pendiente' }), { target: { value: saleId } })
    fireEvent.click(screen.getByRole('button', { name: 'Recuperar y reemplazar carrito' }))
    await screen.findByText(/El carrito se reemplazó/)
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    expect(fake.writes()).toHaveLength(0)
  })
  it('preserves local edits on version conflict and requires review before using the fresh version', async () => {
    const fake = server(); fake.state.conflict = true; mount(fake); await select()
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    await screen.findByRole('button', { name: 'Conservar mi carrito revisado' })
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    expect(screen.getByText('Total consultado en el servidor: S/ 0.30')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeDisabled()
    fireEvent.click(screen.getByRole('button', { name: 'Conservar mi carrito revisado' }))
    expect(fake.writes()).toHaveLength(2)
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    await screen.findByText(/Venta preparada/)
    expect(fake.writes()[2]?.[1]?.body).toContain('"expectedVersion":2')
  })
  it('blocks another creation after loss of the POST response, including after reload', async () => {
    const fake = server(); fake.state.loseCreate = true; const view = mount(fake); await select()
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    await screen.findByText(/No recibimos el identificador de la venta/)
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeDisabled()
    const search = screen.getByTestId('location').textContent!; view.unmount(); mount(fake, search)
    expect(screen.getByRole('searchbox')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: `Agregar al ticket: ${product.name}` })).not.toBeInTheDocument()
    expect(await screen.findByRole('button', { name: 'Cobrar' })).toBeDisabled()
    expect(fake.writes()).toHaveLength(1)
    expect(fake.state.sale?.saleId).toBe(saleId)
  })
  it('blocks writes after a license denial and retains the cart', async () => {
    const fake = server(); fake.state.denySave = true; mount(fake); await select()
    fireEvent.click(screen.getByRole('button', { name: 'Cobrar' }))
    await screen.findByText(/licencia de esta botica no permite/)
    expect(screen.getByRole('button', { name: 'Cobrar' })).toBeDisabled()
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    expect(fake.writes()).toHaveLength(2)
  })
  it.each(['branch', 'session'] as const)('clears the local cart across a %s change', async type => {
    const fake = server(); const view = mount(fake); await select()
    const next = context()
    if (type === 'branch') { next.branchId = id('6'); next.branch = { ...next.branch, id: next.branchId }; next.access = { ...next.access, branchId: next.branchId } }
    else { next.session = { userId: id('99') }; next.access = { ...next.access, userId: id('99') } }
    view.changeContext(next)
    expect(await screen.findByText('Agrega productos desde el buscador.')).toBeInTheDocument()
    expect(screen.getByRole('searchbox')).toHaveValue('')
    expect(fake.writes()).toHaveLength(0)
  })
  it.each([false, true])('preserves cart during background access checks and applies a returned denial=%s', async denied => {
    const fake = server(); const service = createPreviewService('owner')
    const original = service.access.bind(service)
    const result = await original(tenantId, branchId)
    let release!: (value: typeof result) => void
    const access = vi.spyOn(service, 'access').mockResolvedValueOnce(result).mockImplementation(() => new Promise(resolve => { release = resolve }))
    const view = render(<RuntimeProvider runtime={{ service, http: new HttpClient(fake.fetcher), preview: false }}>
      <MemoryRouter initialEntries={[`/boticas/${tenantId}/sucursales/${branchId}/ventas`]}><AppRoutes /></MemoryRouter></RuntimeProvider>)
    await screen.findByRole('searchbox'); await select()
    act(() => { focusManager.setFocused(false); focusManager.setFocused(true) })
    await waitFor(() => expect(access).toHaveBeenCalledTimes(2))
    expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    await act(async () => release(denied ? { isAllowed: false, code: 'access.membership_inactive', context: null } : result))
    if (denied) {
      expect(await screen.findByText('Tu acceso está restringido')).toBeInTheDocument()
      expect(screen.queryByRole('region', { name: 'Ticket en preparación' })).not.toBeInTheDocument()
    } else expect(screen.getByRole('textbox', { name: /Cantidad en carrito/ })).toHaveValue('2')
    expect(fake.writes()).toHaveLength(0)
    view.unmount(); focusManager.setFocused(undefined)
  })
})
