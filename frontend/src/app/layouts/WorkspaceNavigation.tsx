import { Link } from 'react-router'
import { ArrowRightLeft, ChevronDown, MapPin, Store, UserRound } from 'lucide-react'
import { availableNavigation } from '../navigation'
import type { Workspace } from '../../features/access'
import { roleLabels } from '../../features/access'
import { LogoutButton } from '../../features/auth'
import { Brand } from '../../shared/ui/Brand'
import { availabilityLabels } from '../../shared/ui/availability'

export function WorkspaceNavigation({ workspace: w, activeSection = '', collapsed = false, onNavigate }: { workspace: Workspace; activeSection?: string; collapsed?: boolean; onNavigate?: () => void }) {
  const links = availableNavigation(w.access.role)
  return (
    <>
      <div className="sidebar-brand"><Link to={w.base} aria-label="MediPOS, inicio" onClick={onNavigate}><Brand /></Link></div>
      <div className="sidebar-tenant"><Store size={20} aria-hidden="true" /><div><strong>{w.tenantName}</strong></div></div>
      <Link className="sidebar-branch" to={`/boticas/${w.tenantId}/sucursales?elegir=1`} aria-label="Cambiar sucursal"
        title={collapsed ? `${w.tenantName} · ${w.branch.name}` : undefined} aria-description={collapsed ? `${w.tenantName}, ${w.branch.name}` : undefined} onClick={onNavigate}>
        <MapPin size={18} aria-hidden="true" /><span><small>Sede actual</small><strong>{w.branch.name}</strong></span>
        {collapsed && <small className="rail-location" aria-hidden="true">{w.branch.name}</small>}
        <ChevronDown size={16} aria-hidden="true" />
      </Link>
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
                  {item.id === 'ventas' ? <kbd aria-hidden="true">Alt V</kbd> : item.availability !== 'implemented' && <small aria-hidden="true">{availabilityLabels[item.availability]}</small>}
                </Link>
              ))}
            </div>
          )
        })}
      </nav>
      <div className="sidebar-bottom">
        <details className="sidebar-account"><summary><UserRound size={20} aria-hidden="true" /><span>{roleLabels[w.access.role]}<small>Mi cuenta</small></span><ChevronDown size={16} aria-hidden="true" /></summary><div><p>Cuenta autenticada en esta botica.</p><details className="inline-help"><summary>Identificador para soporte</summary><code>{w.session.userId}</code></details></div></details>
        <Link to="/seleccionar-botica?elegir=1" className="switch-tenant" aria-label="Cambiar botica" title="Cambiar botica" onClick={onNavigate}><ArrowRightLeft size={18} aria-hidden="true" /><span>Cambiar botica</span></Link>
        <LogoutButton />
      </div>
    </>
  )
}
