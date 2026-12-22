import { refocus } from '../../test/refocus'
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { expect, it } from 'vitest'
import { useState } from 'react'
import { NotificationsPage } from './NotificationsPage'
import { WorkspaceHeader } from '../../app/layouts/WorkspaceHeader'
import { NotificationCounter } from './NotificationCounter'
import { OwnerDashboard } from '../reporting'
import { reportingServer } from '../reporting/reporting.test.support'
import { alert, id, json, managementServer, mountTransfers, n, workspace } from './management.test.support'
import { expirationBand } from '../../shared/api/expiration'

it.each([
  [-1, 'Vencido'], [0, 'Vence hoy'], [1, '1–7 días'], [7, '1–7 días'],
  [8, '8–15 días'], [15, '8–15 días'], [16, '16–30 días'], [30, '16–30 días'],
] as const)('classifies the boundary at %i days from expiration', (days, label) => {
  expect(expirationBand(days)?.label).toBe(label)
  expect(expirationBand(31)).toBeNull()
})

it('shows exact server count, historical/actionable states and rereads list/counter after explicit read', async () => {
  const fake = managementServer(); fake.management.notifications = [alert, { ...alert, notificationId: id(501), title: 'Alerta histórica unitaria', isRead: true, readAt: alert.createdAt, isCurrentlyActionable: false }]; fake.management.totalCount = n('2'); fake.management.unread = n('9007199254740993')
  mountTransfers(fake, <><NotificationCounter /><NotificationsPage /></>)
  await screen.findByText('Total del filtro: 2'); expect(screen.getByText('9007199254740993', { selector: 'small' })).toBeInTheDocument()
  const historical = screen.getByRole('heading', { name: 'Alerta histórica unitaria' }).closest('article')!
  expect(within(historical).getByText('Histórica')).toBeInTheDocument()
  fireEvent.click(screen.getAllByRole('button', { name: 'Marcar como leída' })[0]!)
  await screen.findByText(/Lectura registrada para tu membresía/); await waitFor(() => expect(screen.queryByRole('button', { name: 'Marcar como leída' })).not.toBeInTheDocument())
  expect(fake.writes()).toHaveLength(1); expect(fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/unread-count')).length).toBeGreaterThan(1)
})
it('keeps the acknowledged read and reports a failed list or count refresh separately', async () => {
  const fake = managementServer(); const normal = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (path, init) => {
    const response = await normal(path, init)
    if (init?.method === 'POST' && String(path).endsWith('/read')) fake.management.failGet = true
    return response
  })
  mountTransfers(fake, <NotificationsPage />)
  fireEvent.click(await screen.findByRole('button', { name: 'Marcar como leída' }))
  await screen.findByText(/Lectura registrada para tu membresía. No pudimos actualizar la lista o el contador/)
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('notificationRead'))
  expect(fake.writes()).toHaveLength(1)
})
it('reuses the fresh branch counter when opening the page and revalidates after focus when stale', async () => {
  const fake = managementServer()
  function Navigation() {
    const [open, setOpen] = useState(false)
    return <><NotificationCounter /><button type="button" onClick={() => setOpen(true)}>Abrir notificaciones</button>{open && <NotificationsPage />}</>
  }
  mountTransfers(fake, <Navigation />)
  const countCalls = () => fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/unread-count')).length
  await screen.findByLabelText('1 notificaciones no leídas en esta sucursal'); expect(countCalls()).toBe(1)
  fireEvent.click(screen.getByRole('button', { name: 'Abrir notificaciones' })); await screen.findByText('Total del filtro: 1')
  expect(countCalls()).toBe(1)
  await refocus(61_000); await waitFor(() => expect(countCalls()).toBe(2))
})
it.each(['pharmacist', 'cashier'] as const)('sends authorized branch for %s, never asks for unfiltered notifications or branches', async role => {
  const fake = managementServer(); mountTransfers(fake, <NotificationsPage />, '', { ...workspace, access: { ...workspace.access, role } })
  await screen.findByText('Total del filtro: 1'); expect(screen.queryByRole('combobox', { name: 'Sucursal de alertas' })).not.toBeInTheDocument()
  const calls = fake.fetcher.mock.calls.map(([p]) => String(p)); expect(calls.filter(p => p.includes('/notifications')).every(p => p.includes('branchId=' + workspace.branchId))).toBe(true); expect(calls.some(p => p.includes('/branches?') || p.includes('/reports/'))).toBe(false)
})
it('paginates and filters without treating a failed read as empty', async () => {
  const fake = managementServer(); fake.management.notifications = Array.from({ length: 21 }, (_, index) => ({ ...alert, notificationId: id(550 + index), title: 'Alerta ' + index })); fake.management.totalCount = n('21'); mountTransfers(fake, <NotificationsPage />)
  await screen.findByText('Alerta 0'); fireEvent.click(screen.getByRole('button', { name: 'Página siguiente' })); await screen.findByText('Alerta 20'); expect(screen.queryByText('Alerta 0')).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: /^No leídas/ })); await screen.findByText('Alerta 0')
  fake.management.failGet = true; await refocus(61_000); await screen.findAllByRole('alert'); expect(screen.queryByText('No hay avisos con estos filtros')).not.toBeInTheDocument()
})
it('keeps a lost read pending after reload, and reconciles only an observed read state', async () => {
  const fake = managementServer(); fake.management.notifications = [{ ...alert, isRead: true, readAt: alert.createdAt }]
  mountTransfers(fake, <NotificationsPage />, '?notificationRead=' + alert.notificationId)
  fireEvent.click(await screen.findByRole('button', { name: 'Conciliar lectura registrada' })); await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('notificationRead')); expect(fake.writes()).toHaveLength(0)
})
it('cancels old requests and hides late private data on membership change', async () => {
  const fake = managementServer(); let finish!: (value: Response) => void; fake.management.delay = new Promise(resolve => { finish = resolve }); const view = mountTransfers(fake, <NotificationsPage />)
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([p]) => String(p).includes('/notifications?'))).toBe(true)); const signal = fake.fetcher.mock.calls.find(([p]) => String(p).includes('/notifications?'))![1]!.signal!
  fake.management.delay = null; fake.management.notifications = []; fake.management.totalCount = n('0'); view.changeContext({ ...workspace, session: { userId: id(902) }, access: { ...workspace.access, membershipId: id(903) } }); expect(signal.aborted).toBe(true)
  await act(async () => finish(json({ rows: [{ ...alert, title: 'LATE-PRIVATE-ALERT' }], totalCount: n('1') }))); expect(screen.queryByText('LATE-PRIVATE-ALERT')).not.toBeInTheDocument(); await screen.findByText('No hay avisos con estos filtros')
})
it('resets an Owner all-branch filter when the same membership becomes a worker', async () => {
  const fake = managementServer(); const view = mountTransfers(fake, <NotificationsPage />); await screen.findByRole('option', { name: 'Todas las sucursales autorizadas' }); fireEvent.change(screen.getByRole('combobox', { name: 'Sucursal de alertas' }), { target: { value: '' } }); await screen.findByText('Total del filtro: 1')
  const before = fake.fetcher.mock.calls.length; view.changeContext({ ...workspace, access: { ...workspace.access, role: 'cashier' } }); await screen.findByText('Total del filtro: 1'); expect(screen.queryByRole('combobox', { name: 'Sucursal de alertas' })).not.toBeInTheDocument()
  expect(fake.fetcher.mock.calls.slice(before).filter(([p]) => String(p).includes('/notifications')).every(([p]) => String(p).includes('branchId=' + workspace.branchId))).toBe(true)
})

it('opens a scoped header tray with explicit attention and never marks a notice as read', async () => {
  const fake = managementServer()
  fake.management.notifications = [{ ...alert, daysUntilExpiration: 0 }]
  mountTransfers(fake, <WorkspaceHeader ready workspace={workspace} openMenu={() => {}} />)
  await screen.findByLabelText('1 notificaciones no leídas en esta sucursal')
  const listCalls = () => fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/notifications?'))
  expect(listCalls()).toHaveLength(0)
  const bell = screen.getByRole('button', { name: /Notificaciones recientes/ })
  fireEvent.click(bell)
  const tray = await screen.findByRole('region', { name: 'Avisos de esta sucursal' })
  expect(await within(tray).findByText('Vence hoy')).toBeVisible()
  expect(within(tray).getByRole('link', { name: 'Ver notificaciones' })).toHaveFocus()
  expect(within(tray).getByRole('link', { name: 'Ver notificaciones' })).toHaveAttribute('href', workspace.base + '/notificaciones')
  expect(listCalls()).toHaveLength(1)
  expect(String(listCalls()[0]?.[0])).toContain('branchId=' + workspace.branchId)
  fireEvent.keyDown(bell, { key: 'Escape' })
  expect(bell).toHaveFocus()
  expect(fake.writes()).toHaveLength(0)
})

it('withdraws the opened notice when a permissions refresh fails', async () => {
  const fake = managementServer()
  mountTransfers(fake, <NotificationsPage />)
  fireEvent.click(await screen.findByRole('button', { name: 'Ver alerta' }))
  const drawer = screen.getByRole('dialog')
  expect(within(drawer).getByText(alert.message)).toBeInTheDocument()
  const normal = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation((path, init) => String(path).includes('/notifications?')
    ? Promise.resolve(json({ code: 'unit.denied' }, 403)) : normal(path, init))
  await refocus(61_000)
  await within(drawer).findByText('No pudimos verificar el aviso')
  expect(within(drawer).queryByText(alert.message)).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})

it('shares the authoritative current branch indicators and keeps them separate from historical notices', async () => {
  const fake = managementServer()
  const reports = reportingServer()
  const original = fake.fetcher.getMockImplementation()!
  reports.reportState.values.dashboard.metrics.criticalStockProductCount = n('17')
  fake.fetcher.mockImplementation((path, init) => String(path).includes('/reports/') ? reports.fetcher(path, init) : original(path, init))
  mountTransfers(fake, <><OwnerDashboard /><NotificationsPage /></>)
  const risk = screen.getByRole('region', { name: 'Operación actual' })
  expect(await within(risk).findByText('17')).toBeVisible()
  expect(within(risk).getByRole('link', { name: 'Ver inventario' })).toHaveAttribute('href', workspace.base + '/inventario')
  expect(fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/reports/dashboard'))).toHaveLength(1)
  expect(fake.writes()).toHaveLength(0)
})

it('opens the bell in the inbox without issuing a second branch list or counter request', async () => {
  const fake = managementServer()
  mountTransfers(fake, <><WorkspaceHeader ready workspace={workspace} openMenu={() => {}} /><NotificationsPage /></>)
  await screen.findByText('Total del filtro: 1')
  fireEvent.click(screen.getByRole('button', { name: /Notificaciones recientes/ }))
  const tray = screen.getByRole('region', { name: 'Avisos de esta sucursal' })
  expect(await within(tray).findByText('Alerta unitaria')).toBeVisible()
  expect(fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/notifications?'))).toHaveLength(1)
  expect(fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/unread-count'))).toHaveLength(1)
  expect(fake.writes()).toHaveLength(0)
})

it('shows a stock episode without inventing a lot, keeps reading separate and renders its observed resolution', async () => {
  const fake = managementServer()
  fake.management.notifications = [{ ...alert, type: 'branch_stock_critical', title: 'Stock en nivel crítico',
    inventoryLotId: null, batchNumber: null, expirationDate: null, daysUntilExpiration: null,
    isCurrentlyActionable: false, resolvedAt: alert.createdAt }]
  mountTransfers(fake, <NotificationsPage />)
  await screen.findByRole('heading', { name: 'Stock en nivel crítico' })
  expect(screen.getByText('Resuelta')).toBeVisible()
  expect(screen.getByText('No leída')).toBeVisible()
  fireEvent.click(screen.getByRole('button', { name: 'Ver alerta' }))
  const detail = await screen.findByRole('dialog', { name: 'Stock en nivel crítico' })
  expect(within(detail).queryByText('Lote')).not.toBeInTheDocument()
  expect(within(detail).getByText(/Resolución observada/)).toBeVisible()
  expect(fake.writes()).toHaveLength(0)
})

it('labels open stock alerts as observations even when the current dashboard shows replenishment', async () => {
  const fake = managementServer()
  fake.management.notifications = [{ ...alert, type: 'branch_stock_critical', title: 'Stock en nivel crítico',
    inventoryLotId: null, batchNumber: null, expirationDate: null, daysUntilExpiration: null }]
  const reports = reportingServer()
  const original = fake.fetcher.getMockImplementation()!
  reports.reportState.values.dashboard.metrics.criticalStockProductCount = n('0')
  fake.fetcher.mockImplementation((path, init) => String(path).includes('/reports/') ? reports.fetcher(path, init) : original(path, init))
  mountTransfers(fake, <NotificationsPage />)
  const current = await screen.findByRole('region', { name: 'Operación actual' })
  const metric = (await within(current).findByText('Productos en nivel crítico')).parentElement!
  expect(within(metric).getByText('0')).toBeVisible()
  const row = (await screen.findByRole('heading', { name: 'Stock en nivel crítico' })).closest('article')!
  expect(within(row).getByText('Detectada en el escaneo')).toBeVisible()
  expect(within(row).getByText('No leída')).toBeVisible()
  fireEvent.click(within(row).getByRole('button', { name: 'Ver alerta' }))
  expect(await screen.findByText(/existencias actuales en inventario/)).toBeVisible()
  expect(fake.writes()).toHaveLength(0)
})
