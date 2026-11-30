import { MetricGrid } from '../../shared/ui/MetricCard'
import { decimalLabel } from '../../shared/api/decimal'
import type { ReportTypes } from './contracts'

export function CurrentOperationMetrics({ metrics }: { metrics: ReportTypes['dashboard']['metrics'] }) {
  return <MetricGrid compact metrics={[
    ['Cajas abiertas', decimalLabel(metrics.openCashSessionCount)],
    ['Productos en nivel crítico', decimalLabel(metrics.criticalStockProductCount)],
    ['Lotes próximos a vencer · 30 días', decimalLabel(metrics.expiringLotCount)],
    ['Lotes vencidos', decimalLabel(metrics.expiredLotCount)],
  ]} />
}
