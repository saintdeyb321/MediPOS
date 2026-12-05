import { refocus } from '../../test/refocus'
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { MemoryRouter, Route, Routes, useLocation, useNavigate } from 'react-router'
import { RuntimeProvider } from '../../app/providers/runtime'
import { createMediPosService } from '../access'
import { HttpClient } from '../../shared/api/http'
import { PlatformLayout } from '../../app/layouts/PlatformLayout'
import { PlatformPage } from './PlatformPage'
import { remainingLicenseDays } from './presentation'

// Synthetic transport only: these tests do not certify Google or PostgreSQL.
const id = (n: number) => `019a0162-0000-7000-8000-${String(n).padStart(12, '0')}`
const time = '2026-10-17T12:00:00Z'
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
type Invitation = { invitationId: string; email: string; status: 'pending' | 'claimed' | 'revoked'; createdAt: string; userId: string | null }
function fixture() {
  const state = { admission: 200, officialStatus: 404, publications: [] as { sourceCode: string; sourceVersion: string; publishedAtUtc: string }[], scopeAvailable: true, serverTime: undefined as string | undefined, evaluatedAt: undefined as string | undefined, totalTenants: undefined as number | undefined, expandedSearch: undefined as boolean | undefined, overview: undefined as Record<string, number> | undefined, validity: undefined as string | undefined, categoryFailure: 0, mismatchedCategory: false, lost: false, invisible: false, reject: 0, listFailure: 0, afterReceiptListFailure: 0, detailFailure: 0, ownerReadFailure: 0, nextTenant: null as string | null, receipt: false, owner: null as string | null, invitation: null as Invitation | null, status: 'trial', expiresAt: '2026-11-16T12:00:00Z', categories: [] as { id: string; name: string; isActive: boolean; createdAt: string }[] }
  const license = () => ({ tenantId: id(2), licenseId: id(3), status: state.status, startsAt: time, expiresAt: state.expiresAt, maxBranches: 2 })
  const tenant = () => ({ tenantId: id(2), tradingName: 'Synthetic QA botica', createdAt: time, administration: { licenseStatus: state.status, validity: state.validity, expiresAt: license().expiresAt, maxBranches: 2, ownerStatus: state.invitation?.status ?? (state.owner ? 'active' : 'unassigned'), ownerEmail: state.invitation?.email ?? null, ownerName: null } })
  const fetcher = vi.fn<typeof fetch>().mockImplementation(async (path, init) => {
    const p = String(path).split('?')[0]; const method = init?.method ?? 'GET'
    if (p === '/auth/me') return json({ userId: id(1), ...(state.serverTime ? { serverTimeUtc: state.serverTime, expiresAtUtc: null } : {}) })
    if (p === '/auth/csrf') return json({ requestToken: 'synthetic-csrf' })
    if (p === '/platform/session') return state.admission === 200 ? json({ allowed: true }) : json({ code: state.admission === 429 ? 'platform.busy' : 'access.platform_denied' }, state.admission)
    if (method === 'POST' && state.reject) return json({ code: 'unit.rejected' }, state.reject)
    if (p === '/platform/tenants/with-owner' && method === 'POST') {
      const input = JSON.parse(String(init?.body)) as { ownerEmail: string }
      state.receipt = true; state.invitation = { invitationId: id(6), email: input.ownerEmail, status: 'pending', createdAt: time, userId: null }
      if (state.lost) throw new TypeError('Synthetic lost response'); return json(license(), 201)
    }
    if (p?.startsWith('/platform/tenant-requests/')) {
      if (!state.receipt || state.invisible) return json({ code: 'platform.request_not_found' }, 404)
      state.listFailure = state.afterReceiptListFailure
      return json(license())
    }
    if (p === '/platform/catalog/categories' && method === 'POST') {
      const name = (JSON.parse(String(init?.body)) as { name: string }).name
      const row = { id: id(9), name, isActive: true, createdAt: time }; state.categories.push(row)
      if (state.lost) throw new TypeError('Synthetic lost response'); return json(state.mismatchedCategory ? { ...row, name: 'Otro nombre' } : row, 201)
    }
    if (p === '/platform/official-catalog/sources') return state.officialStatus === 200
      ? json({ canImport: true, canReview: false, canPublish: false, inputs: [{
        source: { code: 'fixture', institution: 'Fuente sintética', officialReference: 'Referencia', reuseAuthorization: 'Prueba', coverage: 'Prueba', recordIdentifierDescription: 'Código' },
        version: 'v2', sha256: '0'.repeat(64), originalWorkbookSha256: '1'.repeat(64),
      }] }) : json({ code: 'official_catalog.platform_denied' }, state.officialStatus)
    if (p === '/platform/official-catalog/publications') return json(state.publications)
    if (p === '/platform/catalog/products') return json([])
    if (p === '/platform/catalog/categories') return state.categoryFailure ? json({ code: 'platform.rate_limited' }, state.categoryFailure) : json(state.invisible ? [] : state.categories)
    if (p === '/platform/tenants') return state.listFailure ? json({ code: state.listFailure === 409 ? 'tenant.scope_conflict' : 'unit.read_failed' }, state.listFailure) : json({ items: state.scopeAvailable && state.totalTenants !== 0 ? [tenant()] : [], scopeAvailable: state.scopeAvailable, evaluatedAt: state.evaluatedAt, totalTenants: state.totalTenants, expandedSearch: state.expandedSearch, overview: state.overview, nextAfterTenantId: String(path).includes('afterTenantId=') ? null : state.nextTenant })
    if (p?.endsWith('/details')) return state.detailFailure ? json({ code: 'access.platform_denied' }, state.detailFailure) : json({ tenant: tenant(), license: license(), initialOwnerUserId: state.owner })
    if (p?.endsWith('/initial-owner')) return state.ownerReadFailure ? json({ code: 'unit.read_failed' }, state.ownerReadFailure) : json({ invitation: state.invitation })
    if (p?.endsWith('/initial-owner/change') || p?.endsWith('/initial-owner/revoke')) {
      const body = JSON.parse(String(init?.body)) as { expectedInvitationId: string | null; email?: string }
      expect(body.expectedInvitationId).toBe(state.invitation?.invitationId ?? null)
      state.invitation = { invitationId: body.email ? id(7) : id(6), email: body.email ?? state.invitation!.email, status: body.email ? 'pending' : 'revoked', createdAt: time, userId: null }
      if (state.lost) throw new TypeError('Synthetic lost response'); return json(state.invitation)
    }
    if (method === 'POST' && /\/(suspend|renew|reactivate)$/.test(p!)) {
      if (p?.endsWith('/renew')) {
        const body = JSON.parse(String(init?.body)) as { expectedExpiresAt: string; termMonths: number }
        if (body.expectedExpiresAt !== state.expiresAt) return json({ code: 'license.concurrent_change' }, 409)
        state.expiresAt = '2026-12-16T12:00:00Z'
      } else state.status = p?.endsWith('/suspend') ? 'suspended' : 'active'
      if (state.lost) throw new TypeError('Synthetic lost response'); return json(license())
    }
    throw new Error('Unexpected or retired UI route: ' + p)
  })
  return { state, fetcher, reads: (p: string) => fetcher.mock.calls.filter(([path, init]) => String(path).split('?')[0] === p && init?.method === 'GET'), writes: () => fetcher.mock.calls.filter(([, init]) => init?.method === 'POST') }
}
function Location() { return <output data-testid="location">{useLocation().search}</output> }
function HistoryControls() {
  const navigate = useNavigate()
  return <><button onClick={() => navigate(-1)}>Atrás del navegador</button><button onClick={() => navigate(1)}>Adelante del navegador</button></>
}
function mount(fake: ReturnType<typeof fixture>, query = '') {
  const http = new HttpClient(fake.fetcher)
  return render(<RuntimeProvider runtime={{ service: createMediPosService(http), http, preview: false }}><MemoryRouter initialEntries={['/plataforma' + query]}><Routes><Route path="/plataforma" element={<PlatformLayout />}><Route index element={<PlatformPage />} /></Route></Routes><Location /><HistoryControls /></MemoryRouter></RuntimeProvider>)
}
async function create() {
  const button = await screen.findByRole('button', { name: 'Nueva botica' })
  await waitFor(() => expect(button).toBeEnabled())
  fireEvent.click(button)
  const dialog = screen.getByRole('dialog', { name: 'Nueva botica' }); const form = within(dialog)
  fireEvent.change(form.getByLabelText('Nombre comercial'), { target: { value: 'Synthetic new botica' } })
  fireEvent.change(form.getByLabelText('Gmail del propietario'), { target: { value: 'future.owner@example.invalid' } })
  const confirm = form.getByRole('button', { name: 'Crear botica y asignación pendiente' })
  expect(confirm).toBeEnabled()
  await act(async () => { fireEvent.click(confirm) })
  return dialog
}
const pending = (): Invitation => ({ invitationId: id(6), email: 'future.owner@example.invalid', status: 'pending', createdAt: time, userId: null })

it('denies an ordinary Google session before reading global data and renders one logout', async () => {
  const fake = fixture(); fake.state.admission = 403; mount(fake)
  await screen.findByText(/Esta cuenta no tiene autoridad/)
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).startsWith('/platform/tenants'))).toBe(false)
  expect(screen.queryByRole('button', { name: 'Nueva botica' })).not.toBeInTheDocument()
  expect(screen.getAllByRole('button', { name: 'Cerrar sesión' })).toHaveLength(1)
})
it('does not let a 503 list hide a concurrent 403 authority revocation', async () => {
  const fake = fixture(); fake.state.listFailure = 503; fake.state.detailFailure = 403; mount(fake, '?tenant=' + id(2))
  await screen.findByText(/La autoridad de plataforma ya no está disponible/)
  expect(screen.queryByRole('button', { name: 'Nueva botica' })).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})
it('creates with Gmail/CSRF/idempotency, closes the confirmed wizard and resets fields', async () => {
  const fake = fixture(); mount(fake); await create()
  expect(fake.state.receipt).toBe(true)
  expect(fake.fetcher.mock.calls.filter(([path, init]) => init?.method === 'GET' && String(path).startsWith('/platform/tenant-requests/'))).toHaveLength(1)
  await screen.findByRole('dialog', { name: 'Ficha de botica' })
  expect(screen.queryByRole('dialog', { name: 'Nueva botica' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(1)
  const [path, init] = fake.writes()[0]!; const headers = new Headers(init!.headers)
  expect(path).toBe('/platform/tenants/with-owner'); expect(headers.get('Idempotency-Key')).toMatch(/^[0-9a-f-]{36}$/); expect(headers.get('X-CSRF-TOKEN')).toBe('synthetic-csrf')
  const body = JSON.parse(String(init!.body)) as { ownerEmail: string; termMonths: number; startsAt: string; expiresAt?: string }
  expect(body.ownerEmail).toBe('future.owner@example.invalid'); expect(body.termMonths).toBe(0)
  expect(body.startsAt).toBeUndefined(); expect(body.expiresAt).toBeUndefined()
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('creationKey'))
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar Ficha de botica' }))
  fireEvent.click(screen.getByRole('button', { name: 'Nueva botica' }))
  expect(screen.getByLabelText('Nombre comercial')).toHaveValue('')
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar Nueva botica' }))
  expect(screen.queryByRole('dialog', { name: 'Nueva botica' })).not.toBeInTheDocument()
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('bootstrap-owner') || String(path).includes('/identities/'))).toBe(false)
})
it('retains the original creation and form after a lost response/404, then reconciles with GET only', async () => {
  const fake = fixture(); fake.state.lost = true; fake.state.invisible = true; mount(fake); const dialog = await create()
  const recovery = await within(dialog).findByRole('button', { name: 'Consultar constancia original sin repetir POST' })
  const address = screen.getByTestId('location').textContent
  expect(within(dialog).getByLabelText('Nombre comercial')).toHaveValue('Synthetic new botica')
  fireEvent.click(recovery)
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([path]) => String(path).startsWith('/platform/tenant-requests/'))).toBe(true))
  await waitFor(() => expect(recovery).toBeEnabled())
  expect(screen.getByTestId('location').textContent).toBe(address); expect(fake.writes()).toHaveLength(1)
  fireEvent.click(within(dialog).getByRole('button', { name: 'Volver a la página' }))
  expect(screen.queryByRole('dialog', { name: 'Nueva botica' })).not.toBeInTheDocument()
  fake.state.invisible = false
  fireEvent.click(screen.getByRole('button', { name: 'Consultar constancia original sin repetir POST' }))
  await screen.findByRole('dialog', { name: 'Ficha de botica' }); expect(fake.writes()).toHaveLength(1)
})
it('recovers the original creation after reload without any POST', async () => {
  const fake = fixture(); fake.state.receipt = true; fake.state.invitation = pending(); mount(fake, '?creationKey=' + id(8) + '&platformPending=create')
  fireEvent.click(await screen.findByRole('button', { name: 'Consultar constancia original sin repetir POST' }))
  await screen.findByRole('dialog', { name: 'Ficha de botica' }); expect(fake.writes()).toHaveLength(0)
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('creationKey'))
})
it.each(['create', 'recover'])('closes a receipt-confirmed %s even if the subsequent directory refresh fails', async operation => {
  const fake = fixture(); fake.state.afterReceiptListFailure = 503
  if (operation === 'recover') { fake.state.receipt = true; fake.state.invitation = pending(); mount(fake, '?creationKey=' + id(8) + '&platformPending=create'); fireEvent.click(await screen.findByRole('button', { name: 'Consultar constancia original sin repetir POST' })) }
  else { mount(fake); await create() }
  await screen.findAllByText(/La constancia confirmó el alta|Resultado original recuperado/)
  await screen.findByText(/No pudimos cargar la información/)
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Nueva botica' })).not.toBeInTheDocument())
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('creationKey'))
  expect(screen.getByTestId('location')).not.toHaveTextContent('platformPending')
  expect(fake.writes()).toHaveLength(operation === 'create' ? 1 : 0)
  expect(screen.queryByText(/Alta pendiente de conciliación/)).not.toBeInTheDocument()
})
it.each([400, 403, 409, 429, 503])('does not retry a rejected or uncertain creation with HTTP %i', async status => {
  const fake = fixture(); fake.state.reject = status; mount(fake); await create()
  await waitFor(() => expect(fake.writes()).toHaveLength(1))
  await screen.findAllByRole('alert')
  expect(fake.writes()).toHaveLength(1)
  if ([409, 503].includes(status)) expect(screen.getByTestId('location')).toHaveTextContent('creationKey')
  else await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('creationKey'))
})
it.each(['change', 'revoke'])('uses the original invitation identity for Owner %s and uses the server acknowledgement', async action => {
  const fake = fixture(); fake.state.invitation = pending(); mount(fake, '?tenant=' + id(2))
  fireEvent.click(await screen.findByRole('button', { name: 'Corregir o revocar Gmail pendiente' }))
  if (action === 'change') fireEvent.change(screen.getByLabelText('Gmail del propietario pendiente'), { target: { value: 'corrected@example.invalid' } })
  fireEvent.click(screen.getByRole('button', { name: action === 'change' ? 'Guardar Gmail pendiente' : 'Revocar asignación pendiente' }))
  if (action === 'revoke') {
    expect(fake.writes()).toHaveLength(0)
    expect(screen.getByText(/Revocarás el acceso pendiente de future.owner@example.invalid a Synthetic QA botica/)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Confirmar revocación' }))
  }
  await screen.findByRole('dialog', { name: 'Ficha de botica' }); expect(fake.writes()).toHaveLength(1)
  expect(fake.reads('/platform/tenants/' + id(2) + '/initial-owner')).toHaveLength(1)
  expect(JSON.parse(String(fake.writes()[0]![1]!.body))).toMatchObject({ expectedInvitationId: id(6) })
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('ownerExpected'))
})
it.each(['licenses', 'owners'])('opens the same atomic creation form from an empty %s directory', async area => {
  const fake = fixture(); fake.state.totalTenants = 0; mount(fake, '?area=' + area)
  await create()
  await screen.findByText('Botica creada. La constancia confirmó el alta.')
  expect(fake.writes().map(([path]) => path)).toEqual(['/platform/tenants/with-owner'])
})

it.each([null, 'revoked'] as const)('designates an eligible Owner from a %s invitation without bootstrapping an existing user', async status => {
  const fake = fixture()
  if (status) fake.state.invitation = { ...pending(), status }
  mount(fake, '?area=businesses&tenant=' + id(2))
  fireEvent.click(await screen.findByRole('button', { name: 'Designar primer propietario' }))
  const dialog = within(screen.getByRole('dialog', { name: 'Designar primer propietario' }))
  expect(dialog.getByLabelText('Gmail del propietario')).toHaveValue('')
  fireEvent.change(dialog.getByLabelText('Gmail del propietario'), { target: { value: 'new.owner@example.invalid' } })
  fireEvent.click(dialog.getByRole('button', { name: 'Registrar designación' }))
  await screen.findByText('Designación pendiente registrada.')
  expect(fake.writes().map(([path]) => path)).toEqual(['/platform/tenants/' + id(2) + '/initial-owner/change'])
})

it('shows an already claimed Owner without permitting an initial reassignment', async () => {
  const fake = fixture(); fake.state.owner = id(4); fake.state.invitation = { ...pending(), status: 'claimed', userId: id(4) }; mount(fake, '?tenant=' + id(2))
  await screen.findByText(/Propietario inicial registrado/)
  expect(await screen.findByText(/Asignación reclamada/)).toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Corregir o revocar Gmail pendiente' })).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})
it('reconciles an uncertain suspension without consulting the unavailable Owner or repeating POST', async () => {
  const fake = fixture(); fake.state.lost = true; fake.state.ownerReadFailure = 503; mount(fake, '?tenant=' + id(2))
  fireEvent.click(await screen.findByRole('button', { name: 'Gestionar licencia' }))
  fireEvent.change(screen.getByRole('combobox', { name: 'Operación de licencia' }), { target: { value: 'suspend' } })
  fireEvent.click(screen.getByRole('button', { name: 'Suspender licencia' }))
  const dialog = screen.getByRole('dialog', { name: 'Gestionar licencia' })
  const read = await within(dialog).findByRole('button', { name: /Reconsultar licencia/ })
  const ownerReads = fake.fetcher.mock.calls.filter(([path]) => String(path).endsWith('/initial-owner')).length
  await waitFor(() => expect(read).toBeEnabled()); fireEvent.click(read)
  const confirm = within(dialog).getByRole('checkbox', { name: /Verifiqué el resultado original/ })
  await waitFor(() => expect(confirm).toBeEnabled()); fireEvent.click(confirm)
  const readCallCount = fake.fetcher.mock.calls.length
  fireEvent.click(within(dialog).getByRole('button', { name: 'Continuar tras conciliación' }))
  await screen.findByRole('dialog', { name: 'Ficha de botica' }); expect(fake.writes()).toHaveLength(1)
  expect(screen.getByTestId('location')).not.toHaveTextContent('platformPending')
  expect(fake.fetcher.mock.calls.slice(0, readCallCount).filter(([path]) => String(path).endsWith('/initial-owner'))).toHaveLength(ownerReads)
})
it('keeps a confirmed suspension visible when an explicit subsequent read fails', async () => {
  const fake = fixture(); const normal = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (path, init) => {
    const response = await normal(path, init)
    if (init?.method === 'POST' && String(path).endsWith('/suspend')) fake.state.detailFailure = 503
    return response
  })
  mount(fake, '?tenant=' + id(2))
  fireEvent.click(await screen.findByRole('button', { name: 'Gestionar licencia' }))
  fireEvent.change(screen.getByRole('combobox', { name: 'Operación de licencia' }), { target: { value: 'suspend' } })
  fireEvent.click(screen.getByRole('button', { name: 'Suspender licencia' }))
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('platformPending'))
  const drawer = within(await screen.findByRole('dialog', { name: 'Ficha de botica' }))
  expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(1)
  expect(drawer.getByText('Suspendida')).toBeInTheDocument()
  await refocus(61_000)
  await drawer.findByRole('heading', { name: 'No pudimos cargar la información' })
  expect(drawer.getByText('Datos de la última lectura o del último cambio confirmado.')).toBeInTheDocument()
  expect(screen.getByTestId('location')).not.toHaveTextContent('platformPending')
  expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(2)
  fake.state.status = 'active'
  fake.state.detailFailure = 0
  fireEvent.click(drawer.getByRole('button', { name: 'Volver a intentar' }))
  expect(await drawer.findByText('Activa')).toBeInTheDocument()
  expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(3)
  expect(fake.writes()).toHaveLength(1)
})
it.each(['renew', 'reactivate'] as const)('closes a confirmed %s and keeps the server license identity', async action => {
  const fake = fixture(); if (action === 'reactivate') fake.state.status = 'suspended'; mount(fake, '?tenant=' + id(2))
  fireEvent.click(await screen.findByRole('button', { name: 'Gestionar licencia' }))
  if (action === 'renew') fireEvent.change(screen.getByRole('combobox', { name: 'Periodo de renovación' }), { target: { value: '1' } })
  else fireEvent.change(screen.getByRole('combobox', { name: 'Operación de licencia' }), { target: { value: action } })
  fireEvent.click(screen.getByRole('button', { name: action === 'renew' ? 'Renovar licencia' : 'Reactivar licencia' }))
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Gestionar licencia' })).not.toBeInTheDocument())
  expect(fake.writes()).toHaveLength(1)
  expect(fake.writes()[0]![0]).toBe(`/platform/tenants/${id(2)}/licenses/${id(3)}/${action}`)
  expect(JSON.parse(String(fake.writes()[0]![1]!.body))).toEqual(action === 'renew' ? { termMonths: 1, expectedExpiresAt: '2026-11-16T12:00:00Z' } : { status: 'active' })
})
it('uses the observed expiry once and refreshes instead of resending on a renewal conflict', async () => {
  const fake = fixture()
  fake.state.status = 'suspended'
  mount(fake, '?area=licenses&tenant=' + id(2))
  fireEvent.click(await screen.findByRole('button', { name: 'Gestionar licencia' }))
  fireEvent.change(screen.getByRole('combobox', { name: 'Operación de licencia' }), { target: { value: 'renew' } })
  fireEvent.change(screen.getByRole('combobox', { name: 'Periodo de renovación' }), { target: { value: '6' } })
  fake.state.expiresAt = '2027-01-16T12:00:00Z'
  fireEvent.click(screen.getByRole('button', { name: 'Renovar licencia' }))
  await waitFor(() => expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(2))
  expect(fake.writes()).toHaveLength(1)
  expect(JSON.parse(String(fake.writes()[0]?.[1]?.body))).toEqual({ termMonths: 6, expectedExpiresAt: '2026-11-16T12:00:00Z' })
  expect(fake.state.status).toBe('suspended')
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('platformPending'))
})

it('requires a category read, prevents duplicate creation and closes on confirmed persistence', async () => {
  const fake = fixture(); mount(fake, '?area=catalog&tab=categories')
  await screen.findByRole('heading', { name: 'Catálogo global' })
  await screen.findByText('No hay categorías activas.')
  expect(fake.reads('/platform/catalog/categories')).toHaveLength(1)
  fireEvent.click(screen.getByRole('button', { name: 'Nueva categoría' })); fireEvent.change(screen.getByLabelText('Nombre de la categoría global'), { target: { value: 'Medicamentos' } })
  fireEvent.click(screen.getByRole('button', { name: 'Crear categoría' }))
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Crear categoría global' })).not.toBeInTheDocument())
  expect(fake.writes()).toHaveLength(1); expect(new Headers(fake.writes()[0]![1]!.headers).has('Idempotency-Key')).toBe(false)
  expect(fake.reads('/platform/catalog/categories')).toHaveLength(1)
  expect(screen.getByRole('heading', { name: 'Medicamentos' })).toBeInTheDocument()
  expect(screen.queryByRole('link', { name: 'Mi cuenta' })).not.toBeInTheDocument()
  expect(screen.getAllByText('Cuenta administrativa')).toHaveLength(2)
  fireEvent.click(screen.getByRole('link', { name: 'Propietarios pendientes' }))
  await screen.findByRole('heading', { name: 'Propietarios pendientes' })
  expect(screen.queryByText('Categoría creada.')).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Nueva botica' })).not.toBeInTheDocument()
  expect(fake.reads('/platform/tenants')).toHaveLength(1)
})
it('keeps a lost category intent after an empty read and blocks ambiguous duplicate names', async () => {
  const fake = fixture(); mount(fake, '?area=catalog&tab=categories&categoryPending=Medicamentos')
  const read = await screen.findByRole('button', { name: 'Reconsultar categorías' }); fireEvent.click(read)
  await screen.findByText('No hay categorías activas.')
  expect(screen.getByRole('button', { name: 'Continuar tras conciliar categoría' })).toBeDisabled()
  fake.state.categories.push({ id: id(9), name: 'Medicamentos', isActive: true, createdAt: time }, { id: id(10), name: 'medicamentos', isActive: true, createdAt: time })
  await waitFor(() => expect(read).toBeEnabled()); fireEvent.click(read)
  await screen.findAllByText(/Hay categorías con el mismo nombre/)
  expect(screen.getByRole('button', { name: 'Continuar tras conciliar categoría' })).toBeDisabled(); expect(fake.writes()).toHaveLength(0)
})
it('shows an expired Trial against server time without replacing its stored status or sending writes', async () => {
  const fake = fixture(); fake.state.serverTime = '2026-11-16T12:00:00Z'; mount(fake, '?area=licenses')
  await screen.findByText('Prueba gratuita · vencimiento superado')
  expect(screen.queryByText('Filtros de esta página')).not.toBeInTheDocument()
  expect(fake.reads('/platform/tenants')[0]?.[0]).toContain('scope=licenses')
  expect(screen.getByRole('rowheader', { name: 'Synthetic QA botica' })).toBeInTheDocument()
  expect(fake.state.status).toBe('trial')
  expect(fake.writes()).toHaveLength(0)
})

it('shows the server total independently of page metrics and searches the directory through the server', async () => {
  const fake = fixture(); fake.state.totalTenants = 36; fake.state.evaluatedAt = '2026-11-16T12:00:00Z'; fake.state.validity = 'expired'
  mount(fake)
  const metrics = within(await screen.findByRole('region', { name: 'Indicadores de plataforma' }))
  expect(metrics.getByText('36')).toBeInTheDocument()
  expect(metrics.queryByText(/Licencias vencidas/)).not.toBeInTheDocument()
  expect(metrics.getByText(/resumen global de licencias y propietarios requiere/)).toBeInTheDocument()
  fireEvent.click(screen.getByRole('link', { name: 'Boticas' }))
  const search = screen.getByRole('searchbox', { name: 'Buscar botica' })
  fireEvent.change(search, { target: { value: 'QA & %' } })
  expect(fake.reads('/platform/tenants')).toHaveLength(1)
  expect(screen.queryByRole('button', { name: 'Buscar' })).not.toBeInTheDocument()
  await waitFor(() => expect(fake.reads('/platform/tenants')).toHaveLength(2))
  const path = String(fake.reads('/platform/tenants')[1]?.[0])
  expect(new URL(path, 'https://example.invalid').searchParams.get('q')).toBe('QA & %')
  expect(fake.writes()).toHaveLength(0)
})

it('renders global licensing and ownership counts even when the page has a single row', async () => {
  const fake = fixture()
  fake.state.overview = { totalTenants: 24, currentLicenses: 19, expiringLicenses: 4, expiredLicenses: 3,
    pendingOwners: 8, tenantsWithActiveOwner: 14 }
  mount(fake)
  const metrics = within(await screen.findByRole('region', { name: 'Indicadores de plataforma' }))
  for (const [label, count] of [['Total de boticas', '24'], ['Propietarios pendientes', '8'],
    ['Boticas con Owner activo', '14'], ['Licencias vigentes', '19'], ['Licencias por vencer en 7 días', '4'], ['Licencias vencidas', '3']] as const) {
    expect(metrics.getByText(label).nextElementSibling).toHaveTextContent(count)
  }
  expect(metrics.queryByText(/primera página/)).not.toBeInTheDocument()
  expect(fake.reads('/platform/tenants')).toHaveLength(1)
})

it('refreshes the global overview once when returning to Inicio after a confirmed license change', async () => {
  const fake = fixture()
  fake.state.evaluatedAt = time
  const overview = { totalTenants: 24, currentLicenses: 19, expiringLicenses: 4, expiredLicenses: 3, pendingOwners: 8, tenantsWithActiveOwner: 14 }
  fake.state.overview = overview
  const read = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (path, init) => {
    const result = await read(path, init)
    if (init?.method === 'POST' && String(path).endsWith('/suspend')) fake.state.overview = { ...overview, currentLicenses: 18 }
    return result
  })
  mount(fake, '?area=licenses&tenant=' + id(2))
  fireEvent.click(await screen.findByRole('button', { name: 'Gestionar licencia' }))
  fireEvent.change(screen.getByRole('combobox', { name: 'Operación de licencia' }), { target: { value: 'suspend' } })
  fireEvent.click(screen.getByRole('button', { name: 'Suspender licencia' }))
  const drawer = within(await screen.findByRole('dialog', { name: 'Ficha de botica' }))
  await drawer.findByText('Suspendida')
  fireEvent.click(drawer.getByRole('button', { name: 'Cerrar Ficha de botica' }))
  fireEvent.click(screen.getByRole('link', { name: 'Inicio de plataforma' }))
  const metrics = within(await screen.findByRole('region', { name: 'Indicadores de plataforma' }))
  await waitFor(() => expect(metrics.getByText('Licencias vigentes').nextElementSibling).toHaveTextContent('18'))
  const reads = fake.reads('/platform/tenants').map(([path]) => new URL(String(path), 'https://example.invalid').searchParams)
  expect(reads.filter(query => query.get('scope') === 'licenses')).toHaveLength(2)
  expect(reads.filter(query => query.get('overview') === 'true')).toHaveLength(1)
  expect(fake.writes()).toHaveLength(1)
})

it('uses browser history to close and reopen the selected botica', async () => {
  const fake = fixture()
  mount(fake, '?area=licenses')
  fireEvent.click(await screen.findByRole('button', { name: 'Gestionar Synthetic QA botica' }))
  const drawer = within(await screen.findByRole('dialog', { name: 'Ficha de botica' }))
  await drawer.findByRole('heading', { name: 'Synthetic QA botica' })
  fireEvent.click(screen.getByRole('button', { name: 'Atrás del navegador' }))
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Ficha de botica' })).not.toBeInTheDocument())
  expect(screen.getByTestId('location')).toHaveTextContent('area=licenses')
  fireEvent.click(screen.getByRole('button', { name: 'Adelante del navegador' }))
  await within(await screen.findByRole('dialog', { name: 'Ficha de botica' })).findByRole('heading', { name: 'Synthetic QA botica' })
  expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(1)
  expect(fake.writes()).toHaveLength(0)
})

it('shares the home and businesses read and fetches owner and license scopes independently', async () => {
  const fake = fixture(); fake.state.invitation = pending()
  const fetch = fake.fetcher.getMockImplementation()!
  const ownerPath = '/platform/tenants/' + id(2) + '/initial-owner'
  let completeOwner!: () => void
  const ownerRead = new Promise<void>(resolve => { completeOwner = resolve })
  fake.fetcher.mockImplementation(async (path, init) => {
    if (String(path) === ownerPath && init?.method === 'GET') await ownerRead
    return fetch(path, init)
  })
  mount(fake)
  await screen.findByRole('region', { name: 'Indicadores de plataforma' })
  const navigation = within(screen.getByRole('navigation', { name: 'Navegación de plataforma' }))
  for (const area of ['Boticas', 'Propietarios pendientes', 'Licencias']) {
    fireEvent.click(navigation.getByRole('link', { name: area }))
    await screen.findByRole('rowheader', { name: 'Synthetic QA botica' })
  }
  expect(fake.reads('/platform/tenants')).toHaveLength(3)
  expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(0)
  expect(fake.reads('/platform/tenants/' + id(2) + '/initial-owner')).toHaveLength(0)
  fireEvent.click(screen.getByRole('button', { name: 'Gestionar Synthetic QA botica' }))
  const drawer = within(await screen.findByRole('dialog', { name: 'Ficha de botica' }))
  await drawer.findByText('Consultando propietario…')
  expect(drawer.queryByText(pending().email, { exact: false })).not.toBeInTheDocument()
  expect(drawer.queryByRole('button', { name: 'Corregir o revocar Gmail pendiente' })).not.toBeInTheDocument()
  completeOwner()
  await drawer.findByText(pending().email, { exact: false })
  expect(drawer.getByRole('button', { name: 'Corregir o revocar Gmail pendiente' })).toBeEnabled()
  expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(1)
  expect(fake.reads('/platform/tenants/' + id(2) + '/initial-owner')).toHaveLength(1)
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar Ficha de botica' }))
  fireEvent.click(navigation.getByRole('link', { name: 'Catálogo global' }))
  fireEvent.click(await screen.findByRole('link', { name: 'Categorías' }))
  await screen.findByText('No hay categorías activas.')
  expect(navigation.queryByRole('link', { name: 'Mi cuenta' })).not.toBeInTheDocument()
  expect(fake.reads('/platform/session')).toHaveLength(1)
  expect(fake.reads('/platform/tenants')).toHaveLength(3)
  expect(fake.reads('/platform/catalog/categories')).toHaveLength(1)
  expect(fake.reads('/platform/tenants/' + id(2) + '/details')).toHaveLength(1)
  expect(fake.reads('/platform/tenants/' + id(2) + '/initial-owner')).toHaveLength(1)
  expect(fake.writes()).toHaveLength(0)
}, 12000)

it('keeps the cursor scoped to its directory and leaves the selected botica behind', async () => {
  const fake = fixture(); fake.state.nextTenant = id(2); mount(fake, '?area=businesses')
  fireEvent.click(await screen.findByRole('button', { name: 'Siguiente página' }))
  await waitFor(() => expect(fake.reads('/platform/tenants')).toHaveLength(2))
  expect(screen.getByTestId('location')).toHaveTextContent('after-businesses=')
  fireEvent.click(await screen.findByRole('button', { name: 'Gestionar Synthetic QA botica' }))
  await screen.findByRole('dialog', { name: 'Ficha de botica' })
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar Ficha de botica' }))
  fireEvent.click(screen.getByRole('link', { name: 'Licencias' }))
  await screen.findByRole('rowheader', { name: 'Synthetic QA botica' })
  expect(screen.getByTestId('location')).not.toHaveTextContent('tenant=')
  expect(screen.getByRole('button', { name: 'Primera página' })).toBeDisabled()
  fireEvent.click(screen.getByRole('link', { name: 'Boticas' }))
  expect(await screen.findByRole('button', { name: 'Primera página' })).toBeEnabled()
  expect(fake.reads('/platform/tenants')).toHaveLength(3)
  expect(fake.writes()).toHaveLength(0)
}, 12000)

it('retains the last directory during refresh and labels a tenant-scope conflict distinctly', async () => {
  const fake = fixture()
  const handle = fake.fetcher.getMockImplementation()!
  let release: (() => void) | undefined
  fake.fetcher.mockImplementation(async (path, init) => {
    if (String(path).startsWith('/platform/tenants?') && fake.reads('/platform/tenants').length === 2) {
      await new Promise<void>(resolve => { release = resolve })
    }
    return handle(path, init)
  })
  mount(fake, '?area=businesses')
  await screen.findByRole('rowheader', { name: 'Synthetic QA botica' })
  fake.state.listFailure = 409
  await refocus(61_000)
  await waitFor(() => expect(release).toBeTypeOf('function'))
  expect(await screen.findByText('Actualizando boticas…')).toBeInTheDocument()
  expect(screen.getByRole('rowheader', { name: 'Synthetic QA botica' })).toBeInTheDocument()
  await act(async () => { release?.() })
  await screen.findByText(/La consulta no pudo mantenerse dentro de la botica solicitada/)
  expect(screen.getByText(/Datos de la última lectura/)).toBeInTheDocument()
  expect(fake.reads('/platform/tenants')).toHaveLength(2)
  expect(fake.writes()).toHaveLength(0)
}, 12000)

it('cancels a directory read when leaving for an unrelated area', async () => {
  const fake = fixture()
  const handle = fake.fetcher.getMockImplementation()!
  let signal: AbortSignal | null | undefined
  fake.fetcher.mockImplementation(async (path, init) => {
    if (!String(path).startsWith('/platform/tenants?')) return handle(path, init)
    signal = init?.signal
    return new Promise((_resolve, reject) => signal?.addEventListener('abort', () => reject(signal?.reason), { once: true }))
  })
  mount(fake, '?area=businesses')
  await waitFor(() => expect(signal?.aborted).toBe(false))
  fireEvent.click(screen.getByRole('link', { name: 'Catálogo global' }))
  await screen.findByRole('heading', { name: 'Catálogo global' })
  await waitFor(() => expect(signal?.aborted).toBe(true))
  expect(fake.reads('/platform/tenants')).toHaveLength(1)
  expect(fake.writes()).toHaveLength(0)
}, 12000)

it('keeps cached data and navigation after a transient admission limit while blocking writes', async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true })
  try {
    const fake = fixture(); mount(fake, '?area=businesses')
    const action = await screen.findByRole('button', { name: 'Nueva botica' })
    await screen.findByRole('rowheader', { name: 'Synthetic QA botica' })
    expect(action).toBeEnabled()
    fake.state.admission = 429
    await act(async () => { await vi.advanceTimersByTimeAsync(60_000) })
    await screen.findByText(/Puedes consultar datos de la última lectura/)
    expect(screen.getByRole('rowheader', { name: 'Synthetic QA botica' })).toBeInTheDocument()
    expect(action).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Reconsultar acceso' })).toBeDisabled()
    fireEvent.click(screen.getByRole('link', { name: 'Catálogo global' }))
    await screen.findByRole('heading', { name: 'Catálogo global' })
    expect(fake.writes()).toHaveLength(0)
    expect(fake.reads('/platform/session')).toHaveLength(2)
  } finally { vi.useRealTimers() }
}, 12000)

it('keeps a mismatched post-create category response pending instead of reporting success', async () => {
  const fake = fixture(); fake.state.mismatchedCategory = true; mount(fake, '?area=catalog&tab=categories')
  await screen.findByText('No hay categorías activas.')
  fireEvent.click(screen.getByRole('button', { name: 'Nueva categoría' })); fireEvent.change(screen.getByLabelText('Nombre de la categoría global'), { target: { value: 'Medicamentos' } })
  fireEvent.click(screen.getByRole('button', { name: 'Crear categoría' }))
  await waitFor(() => expect(screen.getByTestId('location')).toHaveTextContent('categoryPending'))
  const dialog = screen.getByRole('dialog', { name: 'Crear categoría global' })
  await within(dialog).findByRole('heading', { name: 'No pudimos cargar la información' })
  expect(within(dialog).getByRole('button', { name: 'Continuar tras conciliar categoría' })).toBeDisabled()
  expect(fake.writes()).toHaveLength(1); expect(screen.queryByText('Categoría creada.')).not.toBeInTheDocument()
})

it('uses the directory capability, resets the cursor and keeps a Gmail search out of navigation history', async () => {
  const fake = fixture()
  fake.state.expandedSearch = true
  mount(fake, '?area=businesses&after-businesses=' + id(4))
  const search = await screen.findByRole('searchbox', { name: 'Buscar en el directorio' })
  fireEvent.change(search, { target: { value: 'owner@' } })
  fireEvent.change(search, { target: { value: 'owner@example.invalid' } })
  await waitFor(() => expect(fake.reads('/platform/tenants')).toHaveLength(2))
  const url = new URL(String(fake.reads('/platform/tenants')[1]?.[0]), 'https://example.invalid')
  expect(url.searchParams.get('q')).toBe('owner@example.invalid')
  expect(url.searchParams.has('afterTenantId')).toBe(false)
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent(/owner|after-businesses/i))
  fireEvent.click(screen.getByRole('button', { name: 'Limpiar búsqueda' }))
  expect(search).toHaveFocus()
  expect(search).toHaveValue('')
  expect(fake.writes()).toHaveLength(0)
})

it('redirects an old account link without dropping the original operation marker', async () => {
  const fake = fixture()
  mount(fake, '?area=account&creationKey=' + id(9))
  await screen.findByRole('heading', { name: 'Inicio de plataforma' })
  expect(screen.getByTestId('location')).toHaveTextContent('creationKey=' + id(9))
  expect(fake.writes()).toHaveLength(0)
})

it('rounds remaining fractions up using the server instant and clamps expiry to zero', () => {
  const end = '2026-12-10T15:00:00Z'
  const day = 86_400_000
  const endMs = Date.parse(end)
  for (const [offset, days] of [[-7 * day - 1, 8], [-7 * day, 7], [-1, 1], [0, 0], [1, 0]] as const) {
    expect(remainingLicenseDays(end, endMs + offset)).toBe(days)
  }
  expect(remainingLicenseDays(end, NaN)).toBeNull()
})

it('searches published global references through the authorized server directory without a write', async () => {
  const fake = fixture()
  mount(fake, '?area=catalog')
  const search = await screen.findByRole('searchbox', { name: 'Buscar referencias globales' })
  await screen.findByText('Sin referencias en esta página')
  fireEvent.change(search, { target: { value: 'EE-' } })
  fireEvent.change(search, { target: { value: 'EE-05129' } })
  await screen.findByText('Sin coincidencias')
  const reads = fake.reads('/platform/catalog/products')
  expect(reads).toHaveLength(2)
  expect(new URL(String(reads[1]?.[0]), 'https://example.invalid').searchParams.get('q')).toBe('EE-05129')
  expect(fake.writes()).toHaveLength(0)
})

it.each(['owners', 'licenses'])('uses one server-scoped search for %s and never exposes page filters', async area => {
  const fake = fixture()
  fake.state.expandedSearch = true
  mount(fake, '?area=' + area)
  const search = await screen.findByRole('searchbox', { name: 'Buscar en el directorio' })
  expect(screen.getAllByRole('searchbox')).toHaveLength(1)
  expect(screen.queryByText('Filtros de esta página')).not.toBeInTheDocument()
  fireEvent.change(search, { target: { value: 'por vencer' } })
  await waitFor(() => expect(fake.reads('/platform/tenants')).toHaveLength(2))
  for (const [path] of fake.reads('/platform/tenants')) {
    const query = new URL(String(path), 'https://example.invalid').searchParams
    expect(query.get('scope')).toBe(area)
    expect(query.has('overview')).toBe(false)
  }
  expect(String(fake.reads('/platform/tenants')[1]?.[0])).toContain('q=por+vencer')
})

it('reports unavailable scoped directory without displaying page-local controls', async () => {
  const fake = fixture()
  fake.state.scopeAvailable = false
  mount(fake, '?area=owners')
  await screen.findByText(/requiere el lector administrativo/)
  expect(screen.queryByRole('searchbox')).not.toBeInTheDocument()
  expect(screen.queryByText('Sin propietarios pendientes')).not.toBeInTheDocument()
  expect(screen.queryByText('Filtros de esta página')).not.toBeInTheDocument()
})

it.each([false, true])('opens an authorized DIGEMID dialog with real publication mode (published: %s)', async published => {
  const fake = fixture()
  fake.state.officialStatus = 200
  if (published) fake.state.publications = [{ sourceCode: 'fixture', sourceVersion: 'v1', publishedAtUtc: time }]
  mount(fake, '?area=catalog')
  const action = 'Importar catálogo'
  expect(screen.queryByRole('searchbox', { name: 'Buscar categoría' })).not.toBeInTheDocument()
  fireEvent.click(await screen.findByRole('button', { name: action }))
  const dialog = await screen.findByRole('dialog', { name: action })
  expect(within(dialog).getByLabelText('Archivo XLSX original aprobado')).toBeInTheDocument()
  fireEvent.click(within(dialog).getByRole('button', { name: 'Cerrar ' + action }))
  fireEvent.click(screen.getByRole('link', { name: 'Categorías' }))
  expect(await screen.findByRole('searchbox', { name: 'Buscar categoría' })).toBeInTheDocument()
  expect(screen.queryByRole('searchbox', { name: 'Buscar referencias globales' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})

it('does not present import for a disabled official-catalog capability', async () => {
  const fake = fixture()
  mount(fake, '?area=catalog')
  await screen.findByText('La importación oficial está desactivada en el servidor.')
  expect(screen.queryByRole('button', { name: /^(Importar|Actualizar) catálogo$/ })).not.toBeInTheDocument()
  expect(fake.reads('/platform/official-catalog/publications')).toHaveLength(0)
})

it('does not offer the synthetic CSV on the ordinary DIGEMID screen', async () => {
  const fake = fixture()
  const fallback = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation((url, init) => String(url) === '/platform/official-catalog/sources'
    ? Promise.resolve(json({ canImport: true, canReview: true, canPublish: true, inputs: [{
      source: { code: 'dev_simulation_run73', institution: 'Simulación', officialReference: 'Fixture', reuseAuthorization: 'Fixture', coverage: 'Fixture', recordIdentifierDescription: 'Código' },
      version: 'fixture', sha256: '0'.repeat(64),
    }] })) : fallback(url, init))
  mount(fake, '?area=catalog')
  await screen.findByText(/Falta una versión XLSX autorizada/)
  expect(screen.queryByRole('button', { name: 'Importar catálogo' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})

it('recovers the DEV workbook by source after an uncertain upload without resending it', async () => {
  const fake = fixture()
  const root = '/platform/official-catalog'
  const batch = { id: id(71), sourceCode: 'digemid_opm', sourceVersion: 'dev-v1', sourceChecksumSha256: 'a'.repeat(64),
    status: 'staged', totalRows: 1, validRows: 1, invalidRows: 0, duplicateRows: 0 }
  let uploaded = false
  const fallback = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (url, init) => {
    const path = String(url).split('?')[0]
    if (path === root + '/sources') return json({ canImport: true, canReview: true, canPublish: true, inputs: [{
      source: { code: batch.sourceCode, institution: 'Fuente de prueba', officialReference: 'Fixture', reuseAuthorization: 'Fixture', coverage: 'Fixture', recordIdentifierDescription: 'Código' },
      version: batch.sourceVersion, sha256: batch.sourceChecksumSha256, originalWorkbookSha256: 'b'.repeat(64), devReferenceOnly: true,
    }] })
    if (path === root + '/imports/by-source') return uploaded ? json(batch) : json({ code: 'official_catalog.batch_not_found' }, 404)
    if (path === root + '/imports') { uploaded = true; throw new TypeError('Synthetic lost upload response') }
    if (path === root + '/imports/' + batch.id) return json({ batch, rows: [], hasMore: false })
    if (path === root + '/imports/comparison') return json({ added: 1, changed: 0, unchanged: 0, exceptions: 0 })
    if (path === root + '/candidates') return json({ candidates: [], hasMore: false })
    if (path === root + '/imports/dev-reference-page') {
      expect(JSON.parse(String(init?.body))).toEqual({ batchId: batch.id, offset: 0 })
      return json({ scanned: 1, published: 1, previouslyPublished: 0, exceptions: 0, nextOffset: null })
    }
    return fallback(url, init)
  })
  mount(fake, '?area=catalog')
  fireEvent.click(await screen.findByRole('button', { name: 'Importar catálogo' }))
  const dialog = within(await screen.findByRole('dialog', { name: 'Importar catálogo' }))
  fireEvent.change(dialog.getByLabelText('Archivo XLSX original aprobado'), { target: { files: [new File(['fixture'], 'catalogo.xlsx')] } })
  const validate = dialog.getByRole('button', { name: 'Validar archivo' })
  await waitFor(() => expect(validate).toBeEnabled())
  fireEvent.submit(validate.closest('form')!)
  fireEvent.click(await dialog.findByRole('button', { name: 'Revisar publicación referencial DEV' }))
  expect(fake.writes()).toHaveLength(1)
  expect(fake.reads(root + '/imports/by-source')).toHaveLength(2)
  fireEvent.click(dialog.getByRole('button', { name: 'Publicar elegibles DEV' }))
  expect(await dialog.findByText(/Recorrido referencial DEV completado/)).toBeInTheDocument()
  expect(fake.writes()).toHaveLength(2)
})

it('reads the newly published reference in the same directory without closing the XLSX workspace', async () => {
  const fake = fixture()
  const root = '/platform/official-catalog'
  const batch = { id: id(61), sourceCode: 'digemid_opm', sourceVersion: 'v2', sourceChecksumSha256: 'a'.repeat(64),
    status: 'staged', totalRows: 1, validRows: 1, invalidRows: 0, duplicateRows: 0 }
  const batchInput = { source: { code: batch.sourceCode, institution: 'Fuente de prueba', officialReference: 'Fixture', reuseAuthorization: 'Fixture', coverage: 'Fixture', recordIdentifierDescription: 'Código' },
    version: batch.sourceVersion, sha256: batch.sourceChecksumSha256, originalWorkbookSha256: 'b'.repeat(64) }
  const product = { id: id(63), productType: 'medicine', name: 'Referencia publicada de prueba', categoryId: id(8), brandOrLaboratory: 'Fabricante de prueba', barcode: null,
    medicine: { components: [{ ingredient: 'Ingrediente de prueba', strengthNormalized: '100 mg' }], activeIngredients: ['Ingrediente de prueba'], normalizedStrength: '100 mg', dosageForm: 'Tableta', route: null, sanitaryRegistration: 'PRUEBA-01' } }
  const candidate = { id: id(62), importBatchId: batch.id, status: 'approved', version: 2, approvedVersion: 2, errors: [], duplicateEvidence: [], publishedGlobalProductId: null,
    proposal: { name: product.name, laboratory: product.brandOrLaboratory, registration: product.medicine.sanitaryRegistration,
      presentation: 'Tableta', components: [], dosageForm: 'Tableta', route: null, categoryId: product.categoryId, officialIdentity: '1', identityVerified: true, clinicalDataVerified: true, productType: 'medicine' } }
  let published = false
  const fallback = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (url, init) => {
    const path = String(url).split('?')[0]
    if (path === root + '/sources') return json({ canImport: true, canReview: false, canPublish: true, inputs: [batchInput] })
    if (path === root + '/publications') return json(published ? [{ sourceCode: batch.sourceCode, sourceVersion: batch.sourceVersion, publishedAtUtc: time }] : [])
    if (path === root + '/imports') { expect(init?.method).toBe('POST'); expect(new Headers(init?.headers).get('content-type')).toContain('spreadsheetml'); return json(batch, 201) }
    if (path === root + '/imports/' + batch.id) return json({ batch, rows: [], hasMore: false })
    if (path === root + '/imports/comparison') return json({ added: 1, changed: 0, unchanged: 0, exceptions: 0 })
    if (path === root + '/candidates') return json({ candidates: published ? [] : [candidate], hasMore: false })
    if (path === root + '/candidates/bulk-publish') {
      expect(JSON.parse(String(init?.body))).toEqual({ items: [{ candidateId: candidate.id, version: candidate.approvedVersion }] })
      published = true
      return json([{ candidateId: candidate.id, confirmed: true, code: null }])
    }
    if (path === '/platform/catalog/products') return json(published ? [product] : [])
    return fallback(url, init)
  })
  mount(fake, '?area=catalog')
  await screen.findByText('Sin referencias en esta página')
  fireEvent.click(await screen.findByRole('button', { name: 'Importar catálogo' }))
  const dialog = within(await screen.findByRole('dialog', { name: 'Importar catálogo' }))
  expect(dialog.queryByRole('heading', { name: 'Publicar revisiones aprobadas' })).not.toBeInTheDocument()
  fireEvent.change(dialog.getByLabelText('Archivo XLSX original aprobado'), { target: { files: [new File(['fixture'], 'catalogo.xlsx')] } })
  fireEvent.submit(dialog.getByRole('button', { name: 'Validar archivo' }).closest('form')!)
  fireEvent.click(await dialog.findByRole('button', { name: 'Publicar 1 revisiones aprobadas' }))
  expect(screen.queryByRole('rowheader', { name: product.name })).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Publicar selección' }))
  expect(await screen.findByText(product.medicine.sanitaryRegistration)).toBeInTheDocument()
  expect(dialog.getByRole('region', { name: 'Referencias confirmadas' })).toHaveTextContent(product.name)
  expect(screen.getByRole('dialog', { name: 'Importar catálogo' })).toBeInTheDocument()
  expect(fake.reads('/platform/catalog/products')).toHaveLength(2)
  expect(fake.writes()).toHaveLength(2)
})


it('reconciles a lost official refresh preparation using the same candidate and without a second write', async () => {
  const fake = fixture()
  const candidateId = id(61)
  const publicationId = id(62)
  const batchId = id(63)
  const refreshId = id(64)
  const root = '/platform/official-catalog'
  const batch = { id: batchId, sourceCode: 'fixture', sourceVersion: 'v2', sourceChecksumSha256: '0'.repeat(64),
    sourcePublishedAtUtc: time, status: 'staged', totalRows: 1, validRows: 1, invalidRows: 0, duplicateRows: 0 }
  const proposed = { name: 'Referencia corregida', laboratory: 'Laboratorio documentado', categoryId: id(8) }
  const previous = { ...proposed, name: 'Referencia inicial' }
  const candidate = { id: candidateId, importBatchId: batchId, status: 'pending_review', version: 2, approvedVersion: null,
    errors: [], proposal: { ...proposed, productType: 'retail', registration: null, presentation: 'Envase', components: [],
      dosageForm: '', route: null, officialIdentity: 'fixture-code', identityVerified: true, clinicalDataVerified: false },
    duplicateEvidence: [{ globalProductId: id(65), kind: 'official_identity', name: previous.name }], publishedGlobalProductId: null }
  const revision = { id: refreshId, globalProductId: id(65), status: 'pending_review', version: 1, approvedVersion: null,
    changeClassification: 'metadata_changed', sourceVersion: 'v2', previous, proposed }
  const candidatePath = root + '/candidates/' + candidateId
  let prepared = false
  const fallback = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (url, init) => {
    const path = new URL(String(url), 'https://medipos.example.test').pathname
    if (path === root + '/sources') return json({ canReview: true, canImport: true, canPublish: false, inputs: [
      { source: { code: 'fixture', institution: 'Fuente sintética', officialReference: 'Referencia', reuseAuthorization: 'Prueba',
        coverage: 'Prueba', recordIdentifierDescription: 'Código' }, version: 'v2', sha256: batch.sourceChecksumSha256, originalWorkbookSha256: 'a'.repeat(64),
        sourcePublishedAtUtc: time },
    ] })
    if (path === root + '/publications') return json([{ sourceCode: 'fixture', sourceVersion: 'v1', publishedAtUtc: time }])
    if (path === root + '/imports/by-source') return json({ ...batch, sourcePublishedAtUtc: time.replace('Z', '+00:00') })
    if (path === root + '/imports/' + batchId) return json({ batch, rows: [], hasMore: false })
    if (path === root + '/imports/comparison') return json({ added: 0, changed: 1, unchanged: 0, exceptions: 0 })
    if (path === root + '/candidates') return json({ candidates: String(url).includes('queue=ready') ? [] : [candidate], hasMore: false })
    if (path === candidatePath) return json({ curation: candidate, batch, decisions: [], hasMoreDecisions: false, publication: null })
    if (path === candidatePath + '/refresh') {
      if (init?.method === 'POST') {
        expect(JSON.parse(String(init.body))).toEqual({ publicationId, importBatchId: batchId })
        prepared = true
        throw new TypeError('Synthetic lost refresh response')
      }
      return json({ target: { publicationId, importBatchId: batchId, blockCode: null, refresh: prepared ? revision : null } })
    }
    return fallback(url, init)
  })
  mount(fake, '?area=catalog')
  fireEvent.click(await screen.findByRole('button', { name: 'Importar catálogo' }))
  const dialog = within(await screen.findByRole('dialog', { name: 'Importar catálogo' }))
  fireEvent.click(dialog.getByRole('button', { name: 'Recuperar carga de esta versión' }))
  fireEvent.change(await dialog.findByRole('combobox', { name: 'Cola de revisión' }), { target: { value: '' } })
  fireEvent.click(await dialog.findByRole('button', { name: /Referencia corregida/ }))
  fireEvent.click(await dialog.findByRole('button', { name: 'Preparar actualización' }))
  const recover = await dialog.findByRole('button', { name: 'Consultar actualización original' })
  expect(dialog.getByRole('button', { name: 'Preparar actualización' })).toBeDisabled()
  fireEvent.click(recover)
  await dialog.findByText('Versión de origen v2 · revisión 1')
  expect(dialog.queryByRole('button', { name: 'Consultar actualización original' })).not.toBeInTheDocument()
  expect(dialog.queryByRole('button', { name: 'Aplicar actualización aprobada' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(1)
})
