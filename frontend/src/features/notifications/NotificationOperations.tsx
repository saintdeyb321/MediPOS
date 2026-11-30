import { Link } from 'react-router'
import { ApiErrorState, useWorkspace } from '../access'
import { CurrentOperationMetrics, useOwnerDailyDashboard } from '../reporting'
import { DateText } from '../../shared/ui/DateText'

export function NotificationOperations() {
  const w = useWorkspace()
  const dashboard = useOwnerDailyDashboard()
  if (w.access.role !== 'owner' || dashboard.fetchStatus === 'idle' && dashboard.isPending) return null

  const data = !dashboard.isFetching && !dashboard.isError && dashboard.data?.kind === 'dashboard' ? dashboard.data.data : null
  return <section className="home-metrics" aria-label="Operación actual">
    <div className="section-heading"><h2>Operación actual · {w.branch.name}</h2></div>
    {dashboard.isFetching && <p role="status">Consultando indicadores de la sucursal…</p>}
    {dashboard.isError && <ApiErrorState error={dashboard.error} retry={() => void dashboard.refetch()} title="No pudimos consultar los indicadores" />}
    {data && <>
      <CurrentOperationMetrics metrics={data.metrics} />
      <p className="data-caption">Actualizado <DateText value={data.generatedAtUtc} /> · <Link to={w.base + '/inventario'}>Ver inventario</Link> · <Link to={w.base + '/caja'}>Ver cajas</Link></p>
    </>}
  </section>
}
