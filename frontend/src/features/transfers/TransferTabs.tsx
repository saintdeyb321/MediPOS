import { Link } from 'react-router'
import { useTenantWorkspace } from '../access'

export function TransferTabs({ cash = false }: { cash?: boolean }) {
  const w = useTenantWorkspace()
  return <nav className="task-tabs transfer-tabs" aria-label="Tipos de transferencia">
    {cash ? <Link className="button quiet" to={w.base + '/transferencias'}>Productos</Link> : <span aria-current="page">Productos</span>}
    {cash ? <span aria-current="page">Efectivo</span>
      : w.access.role !== 'pharmacist' && <Link className="button quiet" to={w.base + '/transferencias/sencillo'}>Efectivo</Link>}
  </nav>
}
