import { Link } from 'react-router'
import { ApiErrorState, useWorkspace } from '../access'
import { MetricGrid } from '../../shared/ui/MetricCard'
import { DateText } from '../../shared/ui/DateText'
import { decimalLabel } from '../../shared/api/decimal'
import { useOwnerDailyDashboard } from './useOwnerDailyDashboard'
import { CurrentOperationMetrics } from './CurrentOperationMetrics'

export function OwnerDashboard() {
  const w = useWorkspace()
  return w.access.role === 'owner' ? <Metrics key={`${w.session.userId}/${w.access.membershipId}/${w.session.expiresAtUtc}/${w.tenantId}/${w.branchId}`} /> : null
}
function Metrics() {
  const w = useWorkspace()
  const dashboard = useOwnerDailyDashboard()
  const data = !dashboard.isError && !dashboard.isFetching && dashboard.data?.kind === 'dashboard' ? dashboard.data.data : null
  return <section className="home-metrics" aria-label="Resumen de hoy">
    <div className="section-heading"><h2>Hoy en tu sucursal</h2><Link className="text-link" to={w.base + '/reportes'}>Ver reportes</Link></div>
    {dashboard.isFetching && <p role="status" className="data-caption">Consultando indicadores…</p>}
    {dashboard.isError && <ApiErrorState error={dashboard.error} retry={() => void dashboard.refetch()} title="No pudimos consultar los indicadores" />}
    {data && <>
      <h3>Ventas del {data.period.fromLocalDate} · Lima</h3>
      <MetricGrid compact metrics={[
        ['Ventas netas de hoy', 'S/ ' + decimalLabel(data.metrics.netSalesAmount, 2)],
        ['Ventas confirmadas', decimalLabel(data.metrics.confirmedSaleCount)],
        ['Anulaciones de hoy', decimalLabel(data.metrics.voidedSaleCount)],
      ]} />
      <h3>Operación actual</h3>
      <CurrentOperationMetrics metrics={data.metrics} />
      <p className="data-caption">Actualizado <DateText value={data.generatedAtUtc} /> · <Link to={w.base + '/inventario'}>Ver inventario</Link> · <Link to={w.base + '/caja'}>Ver cajas</Link></p>
    </>}
  </section>
}