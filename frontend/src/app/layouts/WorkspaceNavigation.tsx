import { Link } from 'react-router'
import { ArrowRightLeft, MapPin, Store, UserRound } from 'lucide-react'
import { availableNavigation } from '../navigation'
import type { Branch, Workspace } from '../../features/access'
import { LogoutButton } from '../../features/auth'
import { Brand } from '../../shared/ui/Brand'
import { availabilityLabels } from '../../shared/ui/availability'

export function WorkspaceNavigation({ workspace: w, branches, onBranchChange, activeSection = '', collapsed = false, onNavigate }: {
  workspace: Workspace; branches: readonly Branch[]; onBranchChange: (id: string) => void;
  activeSection?: string; collapsed?: boolean; onNavigate?: () => void
}) {
  const links = availableNavigation(w.access.role)
  return (
    <>
      <div className="sidebar-brand"><Link to={w.base} aria-label="MediPOS, inicio" onClick={onNavigate}><Brand /></Link></div>
      <div className="sidebar-tenant"><Store size={20} aria-hidden="true" /><div><strong>{w.tenantName}</strong></div></div>
      <div className="sidebar-branch" title={`${w.tenantName} · ${w.branch.name}`}>
        <MapPin size={18} aria-hidden="true" />
        {branches.length > 1 ? <select aria-label="Cambiar sucursal" value={w.branchId} onChange={event => {
          onBranchChange(event.target.value); onNavigate?.()
        }}>{branches.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}</select> : <strong>{w.branch.name}</strong>}
      </div>
      <nav aria-label="Navegación principal" className="sidebar-links">
        {(['operation', 'management', 'more'] as const).map(section => {
          const items = links.filter(item => section === 'more' ? item.id === 'sincronizacion' : item.section === section && item.id !== 'sincronizacion')
          return items.length > 0 && (
            <div className="nav-section" key={section}>
              <p>{section === 'operation' ? 'Operación' : section === 'management' ? 'Gestión' : 'Contingencia'}</p>
              {items.map(item => (
                <Link key={item.id} to={item.id ? `${w.base}/${item.id}` : w.base} className="nav-item" onClick={onNavigate}
                  aria-current={activeSection === item.id ? 'page' : undefined}
                  aria-label={item.availability !== 'implemented' ? `${item.label} · ${availabilityLabels[item.availability]}` : item.id === 'caja' ? 'Arqueos y cajas' : item.label}
                  title={collapsed ? item.label : item.availability !== 'implemented' ? item.description : undefined}>
                  <item.icon size={20} aria-hidden="true" />
                  <span>{item.id === 'caja' ? 'Arqueos y cajas' : item.label}</span>
                  {item.availability !== 'implemented' && <small aria-hidden="true">{availabilityLabels[item.availability]}</small>}
                </Link>
              ))}
            </div>
          )
        })}
      </nav>
      <div className="sidebar-bottom">
        <div className="sidebar-profile" title={w.session.displayName}><UserRound size={20} aria-hidden="true" />{w.session.displayName && <span>{w.session.displayName}</span>}</div>
        <Link to="/seleccionar-botica?elegir=1" className="switch-tenant" aria-label="Cambiar botica" title="Cambiar botica" onClick={onNavigate}><ArrowRightLeft size={18} aria-hidden="true" /><span>Cambiar botica</span></Link>
        <LogoutButton />
      </div>
    </>
  )
}
