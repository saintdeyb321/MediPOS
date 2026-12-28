import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { useEffect, useMemo, useRef, useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { BarChart3 } from 'lucide-react'
import { ApiErrorState, sessionAudience, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { DataSection } from '../../shared/ui/DataSection'
import { Panel } from '../../shared/ui/Panel'
import { Notice } from '../../shared/ui/Notice'
import { ActionMenu } from '../../shared/ui/ActionMenu'
import { DateText } from '../../shared/ui/DateText'
import { reportsApi } from './api'
import { initialFilters, moreRows, reportLabels, reportQuery, todayLima, validFilters } from './filters'
import { ReportFilters } from './ReportFilters'
import type { ReportFilters as Filters } from './filters'
import { reportView } from './view'
import { MetricGrid } from '../../shared/ui/MetricCard'
import { ReportCharts } from './ReportCharts'
import { SectionTabs } from '../../shared/ui/SectionTabs'
import { AuditPage } from '../audit'
import '../../shared/styles/operations.css'

export function ReportsPage() {
  const w = useTenantWorkspace()
  const [params, setParams] = useSearchParams()
  if (w.access.role !== 'owner') return <Panel role="alert" className="state-block"><h1>Esta sección requiere otro acceso</h1><p>Reportes y comisiones requieren Owner con acceso vigente.</p><Link className="button secondary" to={w.base}>Volver al inicio</Link></Panel>
  const tab = params.get('seccion') === 'actividad' ? 'actividad' : 'consultas'
  return <div className="operations"><PageHeader icon={BarChart3} eyebrow="" title="Reportes" />
    <SectionTabs label="Secciones de reportes" items={[{ id: 'consultas', label: 'Consultas' }, { id: 'actividad', label: 'Historial de actividad' }]}
      value={tab} change={next => setParams(current => { const result = new URLSearchParams(current); result.set('seccion', next); return result })}>
      {tab === 'actividad' ? <AuditPage embedded /> : <ReportsWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />}
    </SectionTabs></div>
}
const filterSignature = (filters: Filters) => validFilters(filters)
  ? filters.kind + '?' + reportQuery({ ...filters, offset: 0 }) : null

function ReportsWorkspace() {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const api = useMemo(() => http ? reportsApi(http) : null, [http])
  const day = todayLima(new Date(w.access.evaluatedAtUtc))
  const [params] = useSearchParams()
  const [selection, setSelection] = useState<Filters>(() => ({
    ...initialFilters(w.branchId ?? ''), kind: params.get('tipo') === 'comisiones' ? 'commissions' : 'overview',
  }))
  const [editedDates, setEditedDates] = useState(false)
  const draft = useMemo(() => editedDates ? selection : { ...selection, from: day, to: day }, [editedDates, selection, day])
  const relativeDay = ['dashboard', 'sales', 'product-rotation'].includes(draft.kind) && draft.period !== 'custom' ? day : null
  const [saved, setSaved] = useState({ filters: draft, relativeDay })
  const applied = saved.filters
  const [exporting, setExporting] = useState(false); const [exportError, setExportError] = useState<unknown>(null); const [exportNotice, setExportNotice] = useState(''); const controller = useRef<AbortController | null>(null); const busy = useRef(false)
  useEffect(() => () => controller.current?.abort(), [])
  const branches = useBranchDirectory(http ? w.tenantId : '', w.session)
  const verifiedBranches = branches.isSuccess ? branches.data : []
  const complete = branches.isSuccess && verifiedBranches.length < 100
  const scopeVerified = draft.branchId === w.branchId ||
    (complete && (!draft.branchId || verifiedBranches.some(branch => branch.id === draft.branchId)))
  const signature = filterSignature(draft)
  const settled = signature !== null && signature === filterSignature(applied) && relativeDay === saved.relativeDay
  useEffect(() => {
    if (!api || !signature || settled || !scopeVerified || exporting) return
    const timer = window.setTimeout(() => setSaved({ filters: { ...draft, offset: 0 }, relativeDay }), 250)
    return () => window.clearTimeout(timer)
  }, [api, draft, exporting, relativeDay, scopeVerified, settled, signature])
  const ready = Boolean(api) && settled && scopeVerified
  const keyArguments = [...sessionAudience(w.session)!, w.access.membershipId, ready ? signature : null, ready ? applied.offset : 0, ready ? relativeDay : null] as const
  const query = useQuery({
    queryKey: applied.branchId ? scopedKey({ ...w, branchId: applied.branchId }, 'owner-report', ...keyArguments)
      : consolidatedKey(w, 'owner-report', ...keyArguments),
    queryFn: ({ signal }) => { if (!api) throw new ApiError(0, 'client.https_required'); return api.read(w, applied, signal) },
    enabled: ready, retry: false, staleTime: 30_000, refetchOnWindowFocus: cached => cached.state.status === 'success',
  })
  const branchName = (id: string) => verifiedBranches.find(branch => branch.id === id)?.name ??
    (id === w.branchId ? w.branch?.name : undefined) ?? 'Sucursal no disponible en el directorio'
  const view = ready && !query.isError && !query.isFetching && query.data ? reportView(query.data, branchName) : null
  function changeFilters(value: Partial<Filters>) {
    if (value.from !== undefined || value.to !== undefined) setEditedDates(true)
    setSelection({ ...draft, ...value, offset: 0 })
    setExportError(null)
    setExportNotice('')
  }
  async function download(format: 'pdf' | 'xlsx') {
    const result = query.data
    if (!api || busy.current || !view || !result || result.kind === 'overview' || result.kind === 'dashboard') return
    // Export the verified calendar range even if a relative period turns over before generation.
    const filters: Filters = result.kind === 'sales' || result.kind === 'product-rotation'
      ? { ...applied, period: 'custom', from: result.data.period.fromLocalDate, to: result.data.period.toLocalDate }
      : applied
    if (!validFilters(filters)) return
    busy.current = true; setExporting(true); setExportError(null); setExportNotice(''); const abort = new AbortController(); controller.current = abort
    try {
      const blob = await api.export(w, filters, format, abort.signal); if (abort.signal.aborted) return
      const url = URL.createObjectURL(blob); const anchor = document.createElement('a'); anchor.href = url; anchor.download = `MediPOS-${applied.kind}.${format}`; document.body.append(anchor); anchor.click(); anchor.remove(); setTimeout(() => URL.revokeObjectURL(url), 1000)
      setExportNotice('Archivo generado con todos los filtros de la consulta aplicada, no solo esta página. Es una nueva lectura del servidor; puede reflejar cambios posteriores a la pantalla.')
    } catch (error) { if (!abort.signal.aborted) setExportError(error) } finally { busy.current = false; if (!abort.signal.aborted) setExporting(false) }
  }
  return <div className="operations">
    {!http && <Notice tone="warning">Se requiere conexión HTTPS real.</Notice>}
    <DataSection className="report-directory" toolbar={<>
      <ReportFilters value={draft} branches={verifiedBranches} activeBranch={w.branch} complete={complete} disabled={exporting || !http} change={changeFilters} />{branches.isError && <ApiErrorState error={branches.error} retry={() => void branches.refetch()} title="No pudimos consultar sucursales" />}
    </>}>
    <section className="report-result" aria-label="Resultado del reporte aplicado">
      <div className="report-summary-line">
        <h2>{reportLabels[draft.kind]}</h2>
        {view && <p className="data-caption">{view.period} · {applied.branchId ? branchName(applied.branchId) : 'Todas las sucursales autorizadas'}</p>}
      </div>
      {(query.isFetching || api && signature && scopeVerified && !settled) && <p role="status">Consultando reporte…</p>}{ready && query.isError && <ApiErrorState error={query.error} retry={() => void query.refetch()} title="No pudimos consultar el reporte" />}
      {view && <>
        {!!view.columns.length && <DataTable label="Datos del reporte" footer={!view.rows.length && <p>No hay resultados para estos filtros.</p>}><caption className="sr-only">{reportLabels[applied.kind]} · filas del servidor</caption><thead><tr>{view.columns.map(column => <th scope="col" key={column}>{column}</th>)}</tr></thead><tbody>{view.rows.map(row => <tr key={row.key}>{row.cells.map((cell, index) => <td key={index} className={cell.startsWith('S/ ') ? 'table-number report-money' : undefined}>{cell}</td>)}</tr>)}</tbody></DataTable>}
        {view.page && <PageControls offset={applied.offset} count={moreRows(view.page.count, applied.offset, view.page.shown) ? 20 : 0} busy={exporting} change={offset => setSaved(current => ({ ...current, filters: { ...current.filters, offset } }))} />}
        <MetricGrid metrics={view.metrics.slice(0, 4)} />
        {query.data && <ReportCharts result={query.data} branchName={branchName} />}
        <InfoAccordion heading="Cómo leer este reporte" description={view.metrics.length > 4 ? 'Interpretación e indicadores adicionales.' : 'Interpretación de los indicadores.'}><p>{view.explanation}</p>{view.metrics.length > 4 && <MetricGrid metrics={view.metrics.slice(4)} />}</InfoAccordion>
        <p>Última generación: <DateText value={query.data?.data.generatedAtUtc} /></p>
        {!['overview', 'dashboard'].includes(applied.kind) && <section aria-label="Exportar reporte"><ActionMenu label="Descargar consulta aplicada"><Button variant="quiet" disabled={exporting} onClick={() => void download('xlsx')}>Descargar Excel</Button><Button variant="quiet" disabled={exporting} onClick={() => void download('pdf')}>Descargar PDF</Button></ActionMenu><p>Se exportan los filtros aplicados completos, no solo la página visible. Máximo 10000 filas y 10 MiB.</p></section>}
      </>}{exporting && <p role="status">Generando archivo…</p>}{exportError != null && <ApiErrorState error={exportError} title="No pudimos descargar el reporte" />}{exportNotice && <p role="status">{exportNotice}</p>}
    </section></DataSection>
  </div>
}
