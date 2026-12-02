import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { ReportsPage } from './ReportsPage'
import { refocus } from '../../test/refocus'
import { reportLabels } from './filters'
import type { ReportKind } from './contracts'
import { reportingServer, mountTransfers, workspace, reports, id, n, json } from './reporting.test.support'

async function choose(kind: ReportKind) {
  fireEvent.change(screen.getByRole('combobox', { name: 'Reporte' }), { target: { value: kind } })
  await screen.findByRole('heading', { name: reportLabels[kind] })
  await screen.findByText('Última generación:')
}
it('loads overview once and automatically reads a named dashboard period with exact metrics', async () => {
  const fake = reportingServer(); mountTransfers(fake, <ReportsPage />)
  await screen.findByRole('table', { name: 'Resumen por sucursal · filas del servidor' }); expect(screen.getAllByText('S/ 9007199254740993.1234').length).toBeGreaterThan(0)
  const overview = () => fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/reports/overview?'))
  expect(overview()).toHaveLength(1)
  expect(screen.queryByRole('button', { name: 'Aplicar filtros' })).not.toBeInTheDocument()
  await choose('dashboard'); await screen.findByText(/promedio y redondeo son del servidor/)
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/reports/dashboard?branchId=') && String(path).endsWith('&period=day'))).toBe(true)
  expect(screen.getByText('S/ 1.0001')).toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})
it.each(['pharmacist', 'cashier'] as const)('denies %s before fetching report or lookup data', role => {
  const fake = reportingServer(); mountTransfers(fake, <ReportsPage />, '', { ...workspace, access: { ...workspace.access, role } })
  expect(screen.getByText(/requieren Owner/)).toBeInTheDocument(); expect(fake.fetcher).not.toHaveBeenCalled()
})
it('displays all report contracts and empty rows separately from failed queries without creating commercial data', async () => {
  const fake = reportingServer(); fake.reportState.values.sales = { ...reports.sales, rows: [] }; mountTransfers(fake, <ReportsPage />)
  await screen.findByRole('table', { name: /Resumen por sucursal/ }); await choose('sales'); await screen.findByText(/No hay resultados para estos filtros/)
  for (const kind of ['stock-risk', 'expirations', 'inventory-capital', 'product-rotation', 'commissions'] as const) await choose(kind)
  expect(screen.getByText(/regla vigente no recalcula el historial/)).toBeInTheDocument()
  fake.reportState.reject = 503
  await refocus(31_000)
  await screen.findByText('No pudimos consultar el reporte')
  expect(screen.queryByText(/No hay resultados para estos filtros/)).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})
it('uses server totals for paging and hides the old page while updating a filter', async () => {
  const fake = reportingServer(); fake.reportState.values.sales = { ...reports.sales, rows: Array.from({ length: 21 }, (_, index) => ({ ...reports.sales.rows[0]!, groupId: id(700 + index), groupName: 'Grupo unitario ' + index })), totals: { ...reports.sales.totals, groupCount: n('21') } }
  mountTransfers(fake, <ReportsPage />); await screen.findByRole('table', { name: /Resumen por sucursal/ }); await choose('sales')
  const next = within(screen.getByRole('region', { name: 'Resultado del reporte aplicado' })).getByRole('button', { name: 'Página siguiente' }); await waitFor(() => expect(next).toBeEnabled()); fireEvent.click(next)
  await screen.findByText('Grupo unitario 20'); expect(screen.queryByText('Grupo unitario 0')).not.toBeInTheDocument()
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/reports/sales?') && String(path).includes('offset=20&limit=20'))).toBe(true)
  const before = fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/reports/')).length
  fireEvent.change(screen.getByRole('combobox', { name: 'Periodo Lima' }), { target: { value: 'month' } })
  expect(screen.queryByText('Grupo unitario 20')).not.toBeInTheDocument()
  await within(await screen.findByRole('region', { name: 'Datos del reporte' })).findByText('Grupo unitario 0')
  const requests = fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/reports/'))
  expect(requests).toHaveLength(before + 1)
  expect(String(requests.at(-1)?.[0])).toMatch(/period=month.*offset=0&limit=20/)
})
it('uses Lima defaults from access and changes day only until the range is edited', async () => {
  const fake = reportingServer()
  const at = (evaluatedAtUtc: string) => ({ ...workspace, access: { ...workspace.access, evaluatedAtUtc } })
  const view = mountTransfers(fake, <ReportsPage />, '', at('2026-10-17T04:59:59Z'))
  const reads = () => fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/reports/overview?'))
  await screen.findByText('Última generación:')
  expect(String(reads()[0]?.[0])).toContain('from=2026-10-16&to=2026-10-16')
  view.changeContext(at('2026-10-17T05:00:00Z'))
  await waitFor(() => expect(String(reads().at(-1)?.[0])).toContain('from=2026-10-17&to=2026-10-17'))
  fireEvent.change(screen.getByLabelText('Desde (Lima)'), { target: { value: '2026-10-16' } })
  await waitFor(() => expect(String(reads().at(-1)?.[0])).toContain('from=2026-10-16&to=2026-10-17'))
  view.changeContext(at('2026-10-18T05:00:00Z'))
  expect(screen.getByLabelText('Hasta (Lima)')).toHaveValue('2026-10-17')
})
it('validates bounded date ranges before sending, while exposing only actual directory options', async () => {
  const fake = reportingServer(); mountTransfers(fake, <ReportsPage />); await screen.findByRole('table', { name: /Resumen por sucursal/ })
  fireEvent.change(screen.getByLabelText('Desde (Lima)'), { target: { value: '2026-01-01' } }); fireEvent.change(screen.getByLabelText('Hasta (Lima)'), { target: { value: '2026-02-01' } })
  expect(screen.getByRole('alert')).toHaveTextContent('Revisa el rango')
  expect(screen.queryByRole('table', { name: /Resumen por sucursal/ })).not.toBeInTheDocument()
  expect(fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/reports/overview?'))).toHaveLength(1)
  expect(screen.getByRole('combobox', { name: 'Sucursal del reporte' })).toHaveTextContent(workspace.branch.name)
  expect(screen.queryByRole('textbox', { name: /UUID|tenantId|membershipId/i })).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})
it('filters historical inactive products, real directory sellers and categories with the backend parameter names', async () => {
  const fake = reportingServer(); mountTransfers(fake, <ReportsPage />); await screen.findByRole('table', { name: /Resumen por sucursal/ }); await choose('sales')
  const lookups = () => fake.fetcher.mock.calls.filter(([path]) => /\/(products|categories|employees)\?/.test(String(path)))
  expect(lookups()).toHaveLength(0)
  fireEvent.click(screen.getByText('Filtros adicionales y agrupación'))
  await screen.findByRole('option', { name: 'Producto inactivo unitario · inactivo' }); await waitFor(() => expect(screen.getByRole('combobox', { name: 'Empleado/vendedor opcional' })).toBeEnabled())
  fireEvent.change(screen.getByRole('combobox', { name: 'Producto opcional del negocio' }), { target: { value: id(801) } }); fireEvent.change(screen.getByRole('combobox', { name: 'Empleado/vendedor opcional' }), { target: { value: workspace.access.membershipId } }); fireEvent.change(screen.getByRole('combobox', { name: 'Categoría opcional' }), { target: { value: id(8) } })
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('productId=' + id(801)) && String(path).includes('employeeMembershipId=' + workspace.access.membershipId) && String(path).includes('categoryId=' + id(8)))).toBe(true))
  await screen.findByText(/Importes de las líneas que coinciden/); expect(fake.writes()).toHaveLength(0)
})
it('cancels old report reads on context change and never displays late old-branch results', async () => {
  const fake = reportingServer(); let finish!: (value: Response) => void; fake.reportState.delay = new Promise<Response>(done => { finish = done }); const view = mountTransfers(fake, <ReportsPage />)
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/reports/overview?'))).toBe(true))
  const signal = fake.fetcher.mock.calls.find(([path]) => String(path).includes('/reports/overview?'))![1]!.signal!; fake.reportState.delay = null
  view.changeContext({ ...workspace, access: { ...workspace.access, membershipId: id(900) }, session: { userId: id(901) } }); expect(signal.aborted).toBe(true)
  await act(async () => finish(json({ ...reports.overview, branches: [{ ...reports.overview.branches[0]!, branchName: 'Late previous private branch' }] })))
  expect(screen.queryByText('Late previous private branch')).not.toBeInTheDocument()
})
it('downloads only after explicit user action, using the applied filters, CSRF and binary transport once', async () => {
  const fake = reportingServer(); mountTransfers(fake, <ReportsPage />); await screen.findByRole('table', { name: /Resumen por sucursal/ }); expect(screen.queryByRole('button', { name: 'Descargar PDF' })).not.toBeInTheDocument()
  await choose('sales'); const area = within(await screen.findByRole('region', { name: 'Exportar reporte' })); fireEvent.click(area.getByText('Descargar consulta aplicada')); expect(area.getByRole('button', { name: 'Descargar Excel' })).toBeEnabled()
  const create = vi.fn(() => 'blob:synthetic-unit'); const revoke = vi.fn(); Object.defineProperty(URL, 'createObjectURL', { configurable: true, value: create }); Object.defineProperty(URL, 'revokeObjectURL', { configurable: true, value: revoke })
  // Undici Response.blob and jsdom Blob have different constructors; align the test environment only.
  const binaryBlob = (await new Response('synthetic').blob()).constructor
  vi.stubGlobal('Blob', binaryBlob); const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
  try {
    expect(fake.reportState.exports).toBe(0); const button = area.getByRole('button', { name: 'Descargar PDF' }); fireEvent.click(button); fireEvent.click(button)
    await screen.findByText(/Archivo generado con todos los filtros/); expect(fake.reportState.exports).toBe(1); expect(create).toHaveBeenCalledTimes(1); expect(click).toHaveBeenCalledTimes(1)
    const request = fake.writes()[0]![1]!; expect(request.body).toContain('"reportType":"sales"'); expect(request.body).toContain('"format":"pdf"'); expect(request.body).toContain('"period":{"type":"custom","fromLocalDate":"2026-10-16","toLocalDate":"2026-10-16"}'); expect(request.body).not.toContain('offset'); expect(new Headers(request.headers).get('X-CSRF-TOKEN')).toBe('transfers-unit-csrf')
  } finally { click.mockRestore(); vi.unstubAllGlobals() }
})

it('cancels the old filter request and keeps downloads hidden until the automatic read settles', async () => {
  const fake = reportingServer()
  let finish!: (response: Response) => void
  fake.reportState.delay = new Promise<Response>(done => { finish = done })
  mountTransfers(fake, <ReportsPage />)
  await waitFor(() => expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/reports/overview?'))).toBe(true))
  const signal = fake.fetcher.mock.calls.find(([path]) => String(path).includes('/reports/overview?'))![1]!.signal!
  fake.reportState.delay = null
  fireEvent.change(screen.getByRole('combobox', { name: 'Reporte' }), { target: { value: 'sales' } })
  expect(signal.aborted).toBe(true)
  expect(screen.queryByRole('region', { name: 'Exportar reporte' })).not.toBeInTheDocument()
  await act(async () => finish(json({ ...reports.overview, branches: [{ ...reports.overview.branches[0]!, branchName: 'Resultado anterior' }] })))
  await screen.findByRole('region', { name: 'Exportar reporte' })
  expect(screen.queryByText('Resultado anterior')).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('opens commissions directly and preserves a negative server net without querying the overview', async () => {
  const fake = reportingServer()
  const data = reports.commissions
  fake.reportState.values.commissions = {
    ...data, totals: { ...data.totals, currentNetAmount: n('-0.1234') },
    rows: [{ ...data.rows[0]!, currentNetAmount: n('-0.1234') }],
  }
  mountTransfers(fake, <ReportsPage />, '?tipo=comisiones')
  const table = await screen.findByRole('table', { name: /Comisiones devengadas/ })
  expect(within(table).getByText('S/ -0.1234')).toBeInTheDocument()
  const reads = fake.fetcher.mock.calls.filter(([path]) => String(path).includes('/reports/'))
  expect(reads).toHaveLength(1)
  expect(String(reads[0]?.[0])).toContain('/reports/commissions?')
  expect(fake.writes()).toHaveLength(0)
})

it('shows a distinct full-filter commission ranking supplied by the server', async () => {
  const fake = reportingServer()
  const all = reports.commissions
  fake.reportState.values.commissions = { ...all, totals: {
    earnedEntryCount: n('2'), originalEarnedAmount: n('9007199254740993.2468'), compensatedAmount: n('0.1234'), currentNetAmount: n('9007199254740993.1234'),
  }, sellerRanking: [{ sellerMembershipId: id(802), sellerName: 'Vendedora fuera de esta página', currentNetAmount: n('9007199254740993.1234') }] }
  mountTransfers(fake, <ReportsPage />)
  await screen.findByText('Última generación:')
  await choose('commissions')
  expect(screen.getByText('Ranking por comisión neta')).toBeInTheDocument()
  const ranking = within(screen.getByRole('region', { name: 'Ranking por comisión neta' }))
  expect(ranking.getByText(/Vendedora fuera de esta página/)).toBeInTheDocument()
  expect(ranking.getByText('S/ 9007199254740993.1234')).toBeInTheDocument()
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).includes('/reports/commissions?') && String(path).includes('includeSellerRanking=true'))).toBe(true)
})
