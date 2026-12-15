import { LayoutDashboard } from 'lucide-react'
import type { ReactNode } from 'react'
import { ApiErrorState, useTenantWorkspace } from '../access'
import { useCashSession } from '../cash'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Notice } from '../../shared/ui/Notice'
import './dashboard.css'

export function DashboardPage({ metrics }: { metrics?: ReactNode }) {
  const w = useTenantWorkspace()
  return <section className="home-compact"><div className="home-welcome"><PageHeader icon={LayoutDashboard} title="Inicio" eyebrow="" /></div>
    {w.access.role === 'owner' ? metrics : <BranchCashStatus />}
  </section>
}

function BranchCashStatus() {
  const cash = useCashSession()
  if (cash.query.isError) return <ApiErrorState error={cash.query.error} retry={() => void cash.query.refetch()} title="No pudimos consultar tu caja" />
  return <Notice>{cash.query.isPending ? 'Consultando tu caja…' : cash.session ? 'Tu caja está abierta.' : 'Tu caja está cerrada.'}</Notice>
}
