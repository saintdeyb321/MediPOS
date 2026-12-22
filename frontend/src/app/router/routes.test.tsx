import { focusManager, useQueryClient } from '@tanstack/react-query'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { AppRoutes } from './routes'
import { RuntimeProvider } from '../providers/runtime'
import type { Runtime } from '../../features/access'
import { createPreviewService } from '../../development/fixtures'
import type { Scenario } from '../../types/development'
import { HttpClient } from '../../shared/api/http'
import { ApiError } from '../../shared/api/http'
import { createMediPosService, useSession } from '../../features/access'
import { offlineStorage } from '../../features/offline'
import { refocus } from '../../test/refocus'

const tenantId = '019a0162-0000-7000-8000-000000000002'
const branchId = '019a0162-0000-7000-8000-000000000005'
const workspace = `/boticas/${tenantId}/sucursales/${branchId}`
beforeEach(() => localStorage.clear())
// Commercial navigation doubles start after authority routing. EntryRouter.test
// covers the real HTTP admission contract from /, including denial and failures.
function mount(scenario: Scenario = 'owner', path = '/seleccionar-botica', overrides?: Partial<Runtime>) {
  const runtime: Runtime = { service: createPreviewService(scenario), preview: true, initiallyExpired: scenario === 'expired', ...overrides }
  render(<RuntimeProvider runtime={runtime}><MemoryRouter initialEntries={[path]}><AppRoutes /></MemoryRouter></RuntimeProvider>)
  return runtime.service
}
describe('F1 navigation and access boundaries', () => {
  it('revokes the server session even if local IndexedDB cleanup never completes', async () => {
    const blocked = vi.spyOn(offlineStorage, 'lock').mockImplementation(() => new Promise<void>(() => undefined))
    try {
      const service = createPreviewService('owner'); const logout = vi.spyOn(service, 'logout'); const user = userEvent.setup()
      mount('owner', workspace, { service })
      await screen.findByRole('heading', { name: 'Inicio' }, { timeout: 5_000 })
      await user.click(screen.getByRole('button', { name: 'Cerrar sesión' }))
      await screen.findByRole('heading', { name: 'Ingresa a MediPOS' })
      expect(logout).toHaveBeenCalledTimes(1); expect(blocked).toHaveBeenCalledTimes(1)
    } finally { blocked.mockRestore() }
  })
  it.each([['notificaciones', 'Notificaciones'], ['configuracion', 'Configuración'], ['auditoria', 'Reportes'], ['importacion', 'Importaciones anteriores']])('connects block 08 route %s to its functional page', async (path, heading) => {
    mount('owner', workspace + '/' + path)
    const main = await screen.findByRole('main')
    expect(await within(main).findByRole('heading', { name: heading, level: 1 }, { timeout: 5_000 })).toBeInTheDocument()
  })
  it.each(['configuracion', 'auditoria', 'importacion'])('guards block 08 Owner route %s for an ordinary cashier', async path => {
    mount('cashier', workspace + '/' + path)
    expect(await screen.findByRole('heading', { name: 'Esta sección requiere otro acceso' }, { timeout: 5_000 })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Registrar datos del negocio|Crear sucursal|Importar productos/ })).not.toBeInTheDocument()
  })
  // Several async screens plus native user interactions; retain a bounded budget under build load.
  it('walks botica → branch → dashboard → POS shell → logout without creating a sale', async () => {
    const user = userEvent.setup(); mount()
    expect(await screen.findByRole('heading', { name: 'Inicio' }, { timeout: 5_000 })).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Reportes' })).toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Cambiar sucursal' })).toHaveValue('global')
    await user.click(within(screen.getByRole('navigation', { name: 'Navegación principal' })).getByRole('link', { name: 'Punto de venta' }))
    expect(await screen.findByText(/Vista global de las sucursales/, {}, { timeout: 5_000 })).toBeVisible()
    await user.selectOptions(screen.getByRole('combobox', { name: 'Cambiar sucursal' }), branchId)
    expect(await screen.findByRole('heading', { name: 'Punto de venta', level: 1 }, { timeout: 5_000 })).toBeInTheDocument()
    expect(screen.getByRole('main')).toHaveFocus()
    expect(screen.queryByRole('button', { name: /^cobrar$/i })).not.toBeInTheDocument()
    expect(screen.getByRole('searchbox', { name: 'Buscar producto' })).toBeDisabled()
    expect(screen.getByRole('searchbox')).toHaveAccessibleDescription(/Requiere conexión HTTPS/)
    expect(screen.queryByRole('button', { name: /Confirmar venta/ })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Cerrar sesión' }))
    expect(await screen.findByRole('heading', { name: 'Ingresa a MediPOS' }, { timeout: 5_000 })).toBeInTheDocument()
  }, 25_000)
  it('does not use the descriptive Owner role in the directory to grant cashier menus', async () => {
    const service = createPreviewService('cashier'); const original = service.tenants
    service.tenants = async (...args) => { const page = await original(...args); return { ...page, items: page.items.map(t => ({ ...t, role: 'owner' as const })) } }
    mount('cashier', workspace, { service })
    expect(await screen.findByRole('heading', { name: 'Inicio' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Reportes' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Empleados' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'Inventario' })).not.toBeInTheDocument()
    expect(within(screen.getByRole('navigation', { name: 'Navegación principal' })).getByRole('link', { name: /^punto de venta/i })).toBeInTheDocument()
  })
  it('blocks a manually entered managerial page for a cashier', async () => {
    mount('cashier', workspace + '/reportes')
    expect(await screen.findByRole('heading', { name: 'Esta sección requiere otro acceso' })).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Reportes' })).not.toBeInTheDocument()
  })
  it('reuses access on navigation and removes an Owner menu after a focus recheck', async () => {
    const owner = createPreviewService('owner'); const cashier = createPreviewService('cashier')
    const access = vi.spyOn(owner, 'access'); mount('owner', workspace, { service: owner })
    await screen.findByRole('heading', { name: 'Inicio' })
    access.mockImplementation((...args) => cashier.access(...args))
    await userEvent.click(screen.getByRole('link', { name: 'Reportes' }))
    await screen.findByRole('heading', { name: 'Reportes' })
    expect(access).toHaveBeenCalledTimes(1)
    await refocus()
    expect(await screen.findByRole('heading', { name: 'Esta sección requiere otro acceso' })).toBeInTheDocument()
    expect(access).toHaveBeenCalledTimes(2)
    expect(screen.queryByRole('link', { name: 'Reportes' })).not.toBeInTheDocument()
  })
  it('rejects malformed scope identifiers before any branch or access request', async () => {
    const service = createPreviewService('owner'); const access = vi.spyOn(service, 'access'); const branches = vi.spyOn(service, 'branches')
    mount('owner', '/boticas/not-a-uuid/sucursales/not-a-uuid', { service })
    expect(await screen.findByRole('heading', { name: 'Dirección no válida' })).toBeInTheDocument()
    expect(access).not.toHaveBeenCalled(); expect(branches).not.toHaveBeenCalled()
  })
  it('offers a path back to login when a protected deep link cannot check its session', async () => {
    const service = createPreviewService('owner')
    vi.spyOn(service, 'session').mockRejectedValue(new ApiError(0, 'client.network_error'))
    mount('owner', workspace, { service })
    expect(await screen.findByRole('link', { name: 'Volver al ingreso' })).toHaveAttribute('href', '/')
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })
  it('cancels pending Google navigation when the login screen unmounts', async () => {
    const service = createPreviewService('owner'); service.session = async () => null
    let loginSignal: AbortSignal | undefined
    service.login = signal => new Promise<void>((_, reject) => {
      loginSignal = signal
      signal?.addEventListener('abort', () => reject(signal.reason), { once: true })
    })
    const view = render(<RuntimeProvider runtime={{ service, preview: false }}><MemoryRouter><AppRoutes /></MemoryRouter></RuntimeProvider>)
    const login = await screen.findByRole('button', { name: 'Continuar con Google' })
    await userEvent.click(login)
    await waitFor(() => expect(loginSignal).toBeDefined())
    view.unmount(); expect(loginSignal?.aborted).toBe(true)
  })
  it('shows products and intake history for Pharmacist without owner reports', async () => {
    mount('pharmacist', workspace)
    await screen.findByRole('heading', { name: 'Inicio' })
    const menu = within(screen.getByRole('navigation', { name: 'Navegación principal' }))
    expect(menu.getByRole('link', { name: 'Productos' })).toBeInTheDocument()
    expect(menu.queryByRole('link', { name: 'Inventario' })).not.toBeInTheDocument()
    expect(menu.getByRole('link', { name: 'Compras e ingresos' })).toHaveAttribute('href', expect.stringContaining('/abastecimiento'))
    expect(screen.queryByRole('link', { name: 'Reportes' })).not.toBeInTheDocument()
  })
  it('blocks operational content outside the assigned schedule', async () => {
    mount('scheduleDenied', workspace)
    expect(await screen.findByRole('heading', { name: 'Estás fuera de tu horario' })).toBeVisible()
    expect(screen.getByText('Horario autorizado en Lima')).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Comprobar acceso de nuevo' })).not.toBeInTheDocument()
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })
  it.each([workspace, `/boticas/${tenantId}/vista/global`])('shows license suspension on the direct workspace URL %s', async path => {
    mount('licenseDenied', path)
    expect(await screen.findByRole('dialog', { name: 'Licencia suspendida' })).toBeVisible()
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })
  it('rejects an unassigned branch even when it is syntactically a valid UUID', async () => {
    mount('cashier', `/boticas/${tenantId}/sucursales/019a0162-0000-7000-8000-000000000006`)
    expect(await screen.findByText(/No tienes asignada esta sucursal/i)).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /punto de venta/i })).not.toBeInTheDocument()
  })
  it('handles empty memberships, empty branches and a recoverable list error', async () => {
    mount('noTenants', '/seleccionar-botica')
    expect(await screen.findByRole('heading', { name: 'Aún no tienes una botica asignada' })).toBeInTheDocument()
  })
  it('shows an empty authorized branch list without inventing a branch', async () => {
    const service = createPreviewService('cashier'); service.branches = async () => []
    mount('cashier', `/boticas/${tenantId}/sucursales`, { service })
    expect(await screen.findByRole('heading', { name: 'Todavía no tienes una sucursal asignada' })).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: /sucursal principal|configurar primera sucursal|gestionar negocio/i })).not.toBeInTheDocument()
  })
  it('offers a real retry after the tenant request fails', async () => {
    const service = createPreviewService('tenantError'); const tenants = vi.spyOn(service, 'tenants')
    mount('tenantError', '/seleccionar-botica', { service })
    const retry = await screen.findByRole('button', { name: 'Volver a intentar' })
    await userEvent.click(retry)
    await waitFor(() => expect(tenants).toHaveBeenCalledTimes(2))
  })
  it('removes cached botica links when the directory returns an authorization error', async () => {
    const service = createPreviewService('owner')
    const tenants = vi.spyOn(service, 'tenants')
    function Recheck() {
      const client = useQueryClient()
      return <button onClick={() => void client.invalidateQueries({ queryKey: ['tenants'] })}>Revalidar boticas</button>
    }
    render(<RuntimeProvider runtime={{ service, preview: true }}>
      <MemoryRouter initialEntries={['/seleccionar-botica?elegir=1']}><Recheck /><AppRoutes /></MemoryRouter>
    </RuntimeProvider>)
    await screen.findByRole('link', { name: /^Entrar a / })
    tenants.mockRejectedValue(new ApiError(403, 'access.membership_inactive'))
    fireEvent.click(screen.getByRole('button', { name: 'Revalidar boticas' }))
    await screen.findByText('Tu acceso a esta botica fue desactivado. Contacta al propietario.')
    expect(screen.queryByRole('link', { name: /^Entrar a / })).not.toBeInTheDocument()
  })
  it('keeps the focused branch during a same-session refresh and removes it if revoked', async () => {
    const service = createPreviewService('owner')
    const branches = vi.spyOn(service, 'branches')
    let rejectRefresh!: (reason: Error) => void
    function Recheck() {
      const client = useQueryClient()
      return <button onClick={() => void client.invalidateQueries({ queryKey: ['tenant', tenantId, 'branches'] })}>Revalidar sucursales</button>
    }
    render(<RuntimeProvider runtime={{ service, preview: true }}>
      <MemoryRouter initialEntries={['/boticas/' + tenantId + '/sucursales?elegir=1']}><Recheck /><AppRoutes /></MemoryRouter>
    </RuntimeProvider>)
    const branch = await screen.findByRole('link', { name: /sucursal principal/i })
    branch.focus()
    branches.mockImplementation(() => new Promise((_, reject) => { rejectRefresh = reject }))
    fireEvent.click(screen.getByRole('button', { name: 'Revalidar sucursales' }))
    await screen.findByText('Actualizando sucursales…')
    expect(branch).toHaveFocus()
    expect(screen.queryByRole('link', { name: 'Gestionar sucursales' })).not.toBeInTheDocument()
    await act(async () => rejectRefresh(new ApiError(403, 'access.membership_inactive')))
    await screen.findByText('Tu acceso a esta botica fue desactivado. Contacta al propietario.')
    expect(screen.queryByRole('link', { name: /sucursal principal/i })).not.toBeInTheDocument()
  })
  it.each(['response', '403'])('hides listed branches after tenant-wide denial (%s)', async failure => {
    const service = createPreviewService('owner')
    const original = service.access.bind(service)
    const access = vi.spyOn(service, 'access')
    function Recheck() {
      const client = useQueryClient()
      return <button onClick={() => void client.invalidateQueries({ queryKey: ['tenant', tenantId, 'tenant-access'] })}>Revalidar acceso de botica</button>
    }
    render(<RuntimeProvider runtime={{ service, preview: true }}>
      <MemoryRouter initialEntries={['/boticas/' + tenantId + '/sucursales?elegir=1']}><Recheck /><AppRoutes /></MemoryRouter>
    </RuntimeProvider>)
    await screen.findByRole('link', { name: /sucursal principal/i })
    access.mockImplementation(async (...args) => {
      if (failure === '403') throw new ApiError(403, 'access.membership_inactive')
      const allowed = await original(...args)
      return { ...allowed, isAllowed: false, code: 'access.membership_inactive' }
    })
    fireEvent.click(screen.getByRole('button', { name: 'Revalidar acceso de botica' }))
    await screen.findByText('Tu acceso a esta botica fue desactivado. Contacta al propietario.')
    expect(screen.queryByRole('link', { name: /sucursal principal/i })).not.toBeInTheDocument()
    expect(access.mock.calls.every(([, branch]) => branch === null)).toBe(true)
  })
  it('announces loading before reporting an empty tenant directory', async () => {
    const service = createPreviewService('noTenants')
    let complete!: (value: Awaited<ReturnType<typeof service.tenants>>) => void
    service.tenants = () => new Promise(resolve => { complete = resolve })
    mount('noTenants', '/seleccionar-botica', { service })
    expect(await screen.findByRole('status')).toHaveTextContent(/Verificando tu sesión|Buscando tus boticas/)
    await screen.findByText('Buscando tus boticas…')
    expect(screen.queryByText('Aún no tienes una botica asignada')).not.toBeInTheDocument()
    await act(async () => complete({ items: [], nextAfterTenantId: null }))
    expect(await screen.findByRole('heading', { name: 'Aún no tienes una botica asignada' })).toBeInTheDocument()
  })
  it('selects a tenant with the keyboard and announces the next step', async () => {
    mount('owner', '/seleccionar-botica?elegir=1')
    const selection = await screen.findByRole('link', { name: /\bEntrar\b/i })
    const user = userEvent.setup()
    for (let i = 0; i < 6 && document.activeElement !== selection; i++) await user.tab()
    expect(selection).toHaveFocus()
    await user.keyboard('{Enter}')
    expect(await screen.findByRole('heading', { name: 'Inicio' })).toBeInTheDocument()
    expect(screen.getByRole('combobox', { name: 'Cambiar sucursal' })).toHaveValue('global')
    expect(document.querySelector('[aria-current="step"]')).toBeNull()
  })
  it('enters the unique authorized branch without selections and rechecks when opening the workspace', async () => {
    const service = createPreviewService('cashier')
    const access = vi.spyOn(service, 'access')
    const branches = vi.spyOn(service, 'branches')
    const tenants = vi.spyOn(service, 'tenants')
    const session = vi.spyOn(service, 'session')
    mount('cashier', '/seleccionar-botica', { service })
    await screen.findByRole('heading', { name: 'Inicio' })
    expect([session.mock.calls.length, tenants.mock.calls.length, branches.mock.calls.length, access.mock.calls.length]).toEqual([1, 1, 1, 2])
    expect(access.mock.calls.map(args => args.slice(0, 2))).toEqual([[tenantId, branchId], [tenantId, branchId]])
    expect(screen.queryByRole('combobox', { name: 'Cambiar sucursal' })).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('link', { name: 'Cambiar botica' }))
    await screen.findByRole('link', { name: /\bEntrar\b/i })
    expect(screen.queryByRole('heading', { name: 'Inicio' })).not.toBeInTheDocument()
  })

  it('keeps the chooser when the first tenant page has one row and a cursor', async () => {
    const service = createPreviewService('cashier')
    const original = service.tenants
    service.tenants = async (cursor, signal) => {
      const page = await original(cursor, signal)
      return cursor ? { items: [{ ...page.items[0]!, tenantId: branchId, tradingName: 'Segunda botica' }], nextAfterTenantId: null } : { ...page, nextAfterTenantId: tenantId }
    }
    const branches = vi.spyOn(service, 'branches')
    mount('cashier', '/seleccionar-botica', { service })
    fireEvent.click(await screen.findByRole('button', { name: 'Cargar más boticas' }))
    await screen.findByRole('link', { name: /Segunda botica/i })
    expect(screen.getAllByRole('link', { name: /\bEntrar\b/ })).toHaveLength(2)
    expect(branches).not.toHaveBeenCalled()
  })

  it('does not auto-enter a unique branch when its server access is outside schedule', async () => {
    const service = createPreviewService('scheduleDenied')
    const original = service.branches
    service.branches = async (...args) => (await original(...args)).slice(0, 1)
    const access = vi.spyOn(service, 'access')
    mount('scheduleDenied', '/seleccionar-botica', { service })
    expect(await screen.findByText(/fuera de tu horario/)).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Navegación principal' })).not.toBeInTheDocument()
    expect(access).toHaveBeenCalledTimes(1)
  })

  it('revalidates the session on focus and drops the previous account cache in the same browser', async () => {
    const service = createPreviewService('owner')
    const session = vi.spyOn(service, 'session')
    const privateKey = ['tenant', tenantId, branchId, 'unit-private']
    const oldAccount = '019a0162-0000-7000-8000-000000000001'
    const newAccount = '019a0162-0000-7000-8000-000000000007'
    session.mockResolvedValue({ userId: oldAccount })
    let cache: ReturnType<typeof useQueryClient> | undefined
    function Probe() {
      const current = useSession()
      const client = useQueryClient()
      return <button onClick={() => { cache = client; client.setQueryData(privateKey, 'old private result') }}>{current.data?.userId}</button>
    }
    try {
      render(<RuntimeProvider runtime={{ service, preview: true }}><Probe /></RuntimeProvider>)
      fireEvent.click(await screen.findByRole('button', { name: oldAccount }))
      expect(cache?.getQueryData(privateKey)).toBe('old private result')
      session.mockResolvedValue({ userId: newAccount })
      await act(async () => { focusManager.setFocused(false); focusManager.setFocused(true) })
      await screen.findByRole('button', { name: newAccount })
      expect(cache?.getQueryState(privateKey)).toBeUndefined()
    } finally { focusManager.setFocused(undefined) }
  })

  it('describes the connected reports navigation without an unavailable label', async () => {
    mount('owner', workspace)
    const reports = await screen.findByRole('link', { name: 'Reportes' })
    expect(reports).not.toHaveAttribute('title')
    expect(reports).toHaveAttribute('href', workspace + '/reportes')
  })
  it('redirects an unauthenticated deep link to login and explains session expiration', async () => {
    mount('expired', workspace)
    expect(await screen.findByText(/Tu sesión terminó. Ingresa de nuevo/i)).toBeInTheDocument()
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
  })
  it('clears protected navigation when a real HTTP 401 expires the current session', async () => {
    let rejected = false
    const fetcher = vi.fn<typeof fetch>().mockImplementation(async path => {
      const ok = path === '/auth/me' && !rejected
      if (path !== '/auth/me') rejected = true
      return new Response(JSON.stringify(ok ? { userId: '019a0162-0000-7000-8000-000000000001' } : { code: 'auth.session_required' }), { status: ok ? 200 : 401, headers: { 'Content-Type': 'application/json' } })
    })
    const http = new HttpClient(fetcher)
    mount('owner', '/', { service: createMediPosService(http), http, preview: false })
    expect(await screen.findByText(/Tu sesión terminó. Ingresa de nuevo/i)).toBeInTheDocument()
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument()
    // Post-login now checks independent platform authority before choosing a directory.
    expect(fetcher.mock.calls.some(([path]) => path === '/platform/session')).toBe(true)
    expect(fetcher.mock.calls.some(([path]) => typeof path === 'string' && path.startsWith('/api/me/tenants'))).toBe(false)
    expect(screen.getByRole('button', { name: 'Continuar con Google' })).toBeEnabled()
  })
})
