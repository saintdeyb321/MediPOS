import { Link } from 'react-router'
import { ApiErrorState, useWorkspace } from '../access'
import { MetricGrid } from '../../shared/ui/MetricCard'
import { Notice } from '../../shared/ui/Notice'
import { DateText } from '../../shared/ui/DateText'
import { compare, decimalLabel, zero } from '../../shared/api/decimal'
import { useOwnerDailyDashboard } from './useOwnerDailyDashboard'
import { CurrentOperationMetrics } from './CurrentOperationMetrics'

export function OwnerDashboard() {
  const w = useWorkspace()
  return w.access.role === 'owner' ? <Metrics key={`${w.session.userId}/${w.access.membershipId}/${w.session.expiresAtUtc}/${w.tenantId}/${w.branchId}`} /> : null
}
function Metrics() {
  const w = useWorkspace()
  const dashboard = useOwnerDailyDashboard()
  const data = !dashboard.isError && dashboard.data?.kind === 'dashboard' ? dashboard.data.data : null
  return <section className="home-metrics" aria-label="Resumen de hoy">
    <div className="section-heading"><h2>Hoy en tu sucursal</h2><Link className="text-link" to={w.base + '/reportes'}>Ver reportes</Link></div>
    {dashboard.isPending && <p role="status" className="data-caption">{dashboard.isFetching ? 'Consultando indicadores…' : 'Indicadores aún sin verificar.'}</p>}
    {dashboard.isFetching && !dashboard.isPending && <p role="status" className="data-caption">Actualizando indicadores; se muestra la última consulta verificada.</p>}
    {dashboard.isError && <ApiErrorState error={dashboard.error} retry={() => void dashboard.refetch()} title="No pudimos consultar los indicadores" />}
    {data && <>
      <h3>Ventas del <DateText value={data.period.fromLocalDate} dateOnly /> · Lima</h3>
      {compare(data.metrics.confirmedSaleCount, zero) === 0 && <Notice tone="info">No hay ventas confirmadas para este día.</Notice>}
      <MetricGrid compact metrics={[
        ['Ventas netas de hoy', 'S/ ' + decimalLabel(data.metrics.netSalesAmount, 2)],
        ['Ventas confirmadas', decimalLabel(data.metrics.confirmedSaleCount)],
        ['Anulaciones de hoy', decimalLabel(data.metrics.voidedSaleCount)],
      ]} />
      <h3>Operación actual · {w.branch.name}</h3>
      <CurrentOperationMetrics metrics={data.metrics} />
      <p className="data-caption">Actualizado <DateText value={data.generatedAtUtc} /> · <Link to={w.base + '/inventario'}>Ver inventario</Link> · <Link to={w.base + '/caja'}>Ver cajas</Link></p>
    </>}
  </section>
}