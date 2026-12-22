import { useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { useLocation, useNavigate } from 'react-router'
import { PanelLeftClose, PanelLeftOpen, X } from 'lucide-react'
import type { Branch, TenantWorkspace } from '../../features/access'
import { LicenseExpiryNotice } from '../../features/tenants'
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
  const [collapsed, setCollapsed] = useState(false)
  const navigate = useNavigate()
  const { pathname, search } = useLocation(); const content = useRef<HTMLElement>(null)
  const relative = pathname.slice(workspace.base.length).replace(/^\//, '')
  const submodules: Record<string, { label: string; parent: string }> = {
    'transferencias/sencillo': { label: 'Transferencia de sencillo', parent: 'transferencias' },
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
    const desktop = window.matchMedia('(min-width: 1100px)')
    function closeOnDesktop(event: MediaQueryListEvent) {
      if (!event.matches || !mobile.current?.open) return
      mobile.current.close()
      content.current?.focus({ preventScroll: true })
    }
    desktop.addEventListener('change', closeOnDesktop)
    return () => desktop.removeEventListener('change', closeOnDesktop)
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
      <aside className={`desktop-sidebar navigation-rail${collapsed ? ' rail-collapsed' : ''}`}>
        <IconButton className="rail-toggle" label={collapsed ? 'Expandir navegación' : 'Contraer navegación'} title={collapsed ? 'Expandir navegación' : 'Contraer navegación'}
          aria-expanded={!collapsed} onClick={() => setCollapsed(value => !value)}>{collapsed ? <PanelLeftOpen size={19} /> : <PanelLeftClose size={19} />}</IconButton>
        <WorkspaceNavigation workspace={workspace} branches={branches} onBranchChange={changeBranch} activeSection={activeSection} collapsed={collapsed} ready={ready} />
      </aside>
      <Dialog dialogRef={mobile} label="Menú de MediPOS" className="mobile-navigation navigation-rail">
        <IconButton className="close-nav" label="Cerrar navegación" onClick={closeMenu}><X /></IconButton>
        <WorkspaceNavigation workspace={workspace} branches={branches} onBranchChange={changeBranch} activeSection={activeSection} ready={ready} onNavigate={closeMenu} />
      </Dialog>
      <div className="workspace">
        <WorkspaceHeader workspace={workspace} ready={ready} openMenu={() => mobile.current?.showModal()} />
        <main ref={content} id="contenido" tabIndex={-1} className="workspace-main" aria-busy={!ready}>
          {ready && <LicenseExpiryNotice license={workspace.access.license} />}
          {ready && submodule && <Breadcrumbs items={crumbs.slice(1)} />}{children}
        </main>
        {relative !== 'ventas' && <footer className="workspace-footer"><span>MediPOS · Perú</span></footer>}
      </div>
    </div>
  )
}
