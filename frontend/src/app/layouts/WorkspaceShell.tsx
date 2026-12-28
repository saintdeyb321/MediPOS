import { useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { X } from 'lucide-react'
import type { Branch, TenantWorkspace } from '../../features/access'
import { useAlternativeTenant } from '../../features/access'
import { LicenseExpiryNotice } from '../../features/tenants'
import { NotificationBell } from '../../features/notifications'
import { IconButton } from '../../shared/ui/Button'
import { Dialog } from '../../shared/ui/Dialog'
import { Breadcrumbs } from '../../shared/ui/Breadcrumbs'
import { availableNavigation } from '../navigation'
import { WorkspaceNavigation } from './WorkspaceNavigation'
import { WorkspaceHeader } from './WorkspaceHeader'
import './workspace.css'

const workspaceFilters: Readonly<Record<string, readonly string[]>> = {
  productos: ['catalogo', 'catalogPage', 'globalPage', 'globalQ', 'categoria', 'estado', 'q'],
  inventario: ['catalogo'],
  empleados: ['employeeQ', 'employeePage', 'employee'],
  configuracion: ['seccion'],
}

export function WorkspaceShell({ workspace, branches, ready, children }: {
  workspace: TenantWorkspace; branches: readonly Branch[]; ready: boolean; children: ReactNode
}) {
  const mobile = useRef<HTMLDialogElement>(null)
  const canSwitchTenant = useAlternativeTenant(ready ? workspace.session : null, workspace.tenantId)
  const [desktop, setDesktop] = useState(() => window.matchMedia?.('(min-width: 1100px)').matches ?? false)
  const navigate = useNavigate()
  const { pathname, search } = useLocation(); const content = useRef<HTMLElement>(null)
  const relative = pathname.slice(workspace.base.length).replace(/^\//, '')
  const submodules: Record<string, { label: string; parent: string }> = {
    'transferencias/sencillo': { label: 'Transferencias de efectivo', parent: 'transferencias' },
    comisiones: { label: 'Reglas de comisiones', parent: 'reportes' },
    auditoria: { label: 'Historial de actividad', parent: 'reportes' },
    importacion: { label: 'Importaciones anteriores', parent: 'productos' },
    categorias: { label: 'Categorías', parent: 'productos' },
    inventario: { label: 'Existencias y lotes', parent: 'productos' },
  }
  const submodule = submodules[relative]
  const activeSection = relative === 'comisiones' ? relative : submodule?.parent ?? relative
  const module = availableNavigation(workspace.access.role).find(item => item.id === (submodule?.parent ?? relative))
  const parentTo = submodule ? `${workspace.base}/${submodule.parent}` : workspace.base
  const crumbs = [{ label: 'Inicio', to: relative ? workspace.base : undefined }, ...(relative ? [{ label: module?.label ?? 'Módulo', to: submodule ? parentTo : undefined }] : []), ...(submodule ? [{ label: submodule.label }] : [])]
  useEffect(() => {
    if (mobile.current?.open) mobile.current.close()
    content.current?.focus({ preventScroll: true })
  }, [pathname])

  useEffect(() => {
    if (typeof window.matchMedia !== 'function') return
    const media = window.matchMedia('(min-width: 1100px)')
    function changeLayout(event: MediaQueryListEvent) {
      setDesktop(event.matches)
      if (!event.matches || !mobile.current?.open) return
      mobile.current.close()
      content.current?.focus({ preventScroll: true })
    }
    media.addEventListener('change', changeLayout)
    return () => media.removeEventListener('change', changeLayout)
  }, [])
  function changeBranch(id: string) {
    if (!ready || id === (workspace.branchId ?? 'global')) return
    const all = id === 'global'
    if (all ? workspace.access.role !== 'owner' : !branches.some(branch => branch.id === id)) return
    const base = `/boticas/${workspace.tenantId}/${all ? 'vista/global' : 'sucursales/' + id}`
    const filters = workspaceFilters[relative] ?? []
    const viewSearch = new URLSearchParams(Array.from(new URLSearchParams(search)).filter(([name]) => filters.includes(name)))
    void navigate({ pathname: relative ? `${base}/${relative}` : base, search: viewSearch.toString() }, { state: { branchSwitch: true } })
  }
  function closeMenu() {
    if (mobile.current?.open) mobile.current.close()
  }
  return (
    <div className={`app-shell${relative === 'ventas' && workspace.branch ? ' app-shell-pos' : ''}${workspace.branch ? '' : ' app-shell-global'}`}>
      <a href="#contenido" className="skip-link">Saltar al contenido</a>
      <aside className="desktop-sidebar navigation-rail">
        <WorkspaceNavigation workspace={workspace} branches={branches} onBranchChange={changeBranch} activeSection={activeSection} ready={ready} canSwitchTenant={canSwitchTenant}
          headingAction={desktop && ready && workspace.branch ? <NotificationBell /> : undefined} />
      </aside>
      <Dialog dialogRef={mobile} label="Menú de MediPOS" className="mobile-navigation navigation-rail">
        <IconButton className="close-nav" label="Cerrar navegación" onClick={closeMenu}><X /></IconButton>
        <WorkspaceNavigation workspace={workspace} branches={branches} onBranchChange={changeBranch} activeSection={activeSection} ready={ready}
          canSwitchTenant={canSwitchTenant} onNavigate={closeMenu} />
      </Dialog>
      <div className="workspace">
        {!desktop && <WorkspaceHeader workspace={workspace} ready={ready} openMenu={() => mobile.current?.showModal()} />}
        <main ref={content} id="contenido" tabIndex={-1} className="workspace-main" aria-busy={!ready}>
          {ready && <LicenseExpiryNotice license={workspace.access.license} />}
          {ready && submodule && relative !== 'transferencias/sencillo' && <Breadcrumbs items={crumbs.slice(1)} />}{children}
        </main>
        {relative !== 'ventas' && <footer className="workspace-footer"><span>MediPOS · Perú</span></footer>}
      </div>
    </div>
  )
}
