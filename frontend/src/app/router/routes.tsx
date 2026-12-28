import { Link, Navigate, Route, Routes, useSearchParams } from 'react-router'
import { SessionGate, LoginPage } from '../../features/auth'
import { TenantSelection } from '../../features/tenants'
import { BranchSelection } from '../../features/branches'
import { DashboardPage } from '../../features/dashboard'
import { GlobalPos, PosPage } from '../../features/pos'
import { CashPage } from '../../features/cash'
import { SettingsPage, TenantOnboardingPage } from '../../features/settings'
import { ContingencyPage, OfflinePage } from '../../features/offline'
import { OwnerDashboard } from '../../features/reporting'
import { isUuid, useTenantWorkspace } from '../../features/access'
import { WorkspaceLayout } from '../layouts/WorkspaceLayout'
import { SelectionLayout } from '../layouts/SelectionLayout'
import { PlatformLayout } from '../layouts/PlatformLayout'
import { EntryRouter } from './EntryRouter'
import { ModulePage } from './ModulePage'
import { RouteChunk } from './RouteChunk'
import { lazyEmbeddedRoute, lazyRoute, lazyWithBoundary } from './lazyRoute'
import { Banknote, MapPin } from 'lucide-react'
import type { ReactNode } from 'react'
import { ChooseOperationBranch } from '../../features/branches/ChooseOperationBranch'
import { BranchOperationOverview } from '../../features/reporting/BranchOperationOverview'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'

const CategoriesPage = lazyRoute(() => import('../../features/catalog/CategoriesPage').then(module => ({ default: module.CategoriesPage })))
const ProductsPage = lazyEmbeddedRoute(() => import('../../features/catalog/ProductsPage').then(module => ({ default: module.ProductsPage })))
const SupplyPage = lazyRoute(() => import('../../features/supply/SupplyPage').then(module => ({ default: module.SupplyPage })))
const InventoryPage = lazyWithBoundary<{ productsDirectory?: boolean }>(() => import('../../features/inventory').then(module => ({ default: module.InventoryPage })))
const InventoryMovements = lazyRoute(() => import('../../features/inventory/InventoryMovements').then(module => ({ default: module.InventoryMovements })))
const EmployeesPage = lazyRoute(() => import('../../features/employees/EmployeesPage').then(module => ({ default: module.EmployeesPage })))
const CashTransfersPage = lazyRoute(() => import('../../features/transfers').then(module => ({ default: module.CashTransfersPage })))
const TransfersPage = lazyRoute(() => import('../../features/transfers').then(module => ({ default: module.TransfersPage })))
const ReportsPage = lazyRoute(() => import('../../features/reporting/ReportsPage').then(module => ({ default: module.ReportsPage })))
const CommissionsPage = lazyRoute(() => import('../../features/commissions').then(module => ({ default: module.CommissionsPage })))
const NotificationsPage = lazyRoute(() => import('../../features/notifications/NotificationsPage').then(module => ({ default: module.NotificationsPage })))
const PlatformPage = lazyRoute(() => import('../../features/platform/PlatformPage').then(module => ({ default: module.PlatformPage })))
const ImportPage = lazyWithBoundary<{ historicalOnly?: boolean }>(() => import('../../features/product-import').then(module => ({ default: module.ImportPage })))

function DashboardRoute() {
  return <DashboardPage metrics={<OwnerDashboard />} />
}
function AuditRedirect() {
  const w = useTenantWorkspace()
  return <Navigate to={`${w.base}/reportes?seccion=actividad`} replace />
}
function BranchRoute({ title, path, action, overview, allowOwnerGlobal = false, children }: {
  title: string; path: string; action: string; overview?: 'cash' | 'transfers'; allowOwnerGlobal?: boolean; children: ReactNode
}) {
  const w = useTenantWorkspace()
  if (w.branch || allowOwnerGlobal && w.access.role === 'owner') return children
  const icon = overview === 'cash' ? Banknote : MapPin
  return <section className="operations">
    <PageHeader icon={icon} title={title} />
    <Panel className="operation-body">
      {overview && <BranchOperationOverview kind={overview} />}
      <ChooseOperationBranch path={path} action={action} />
    </Panel>
  </section>
}
function PosRoute() {
  return useTenantWorkspace().branch ? <PosPage /> : <GlobalPos />
}
function ProductsRoute({ inventoryAlias = false }: { inventoryAlias?: boolean }) {
  const w = useTenantWorkspace()
  const [params] = useSearchParams()
  const mode = params.get('catalogo')
  if (w.access.role !== 'owner') return <RouteChunk>{w.access.role === 'pharmacist' && (inventoryAlias || mode === 'stock')
    ? <InventoryPage /> : w.access.role === 'pharmacist' && mode === 'movements'
      ? <InventoryMovements key={w.branchId ?? 'global'} /> : <ProductsPage />}</RouteChunk>
  const intake = params.get('productoIngreso')
  const intakeBranch = params.get('sucursalIngreso')
  if (!inventoryAlias && (isUuid(intake) || params.has('pedido'))) {
    const target = isUuid(intakeBranch) ? `/boticas/${w.tenantId}/sucursales/${intakeBranch}` : w.base
    const retained = new URLSearchParams(params)
    for (const key of ['productoIngreso', 'sucursalIngreso', 'origenIngreso', 'intakePending', 'pedido', 'catalogo', 'ubl']) retained.delete(key)
    if (isUuid(intake)) retained.set('producto', intake)
    if (params.get('origenIngreso') === 'opening') retained.set('origen', 'opening')
    if (!retained.has('purchase') && !retained.has('receiptPending')) retained.set('nueva', '1')
    return <Navigate replace to={`${target}/abastecimiento?${retained}`} />
  }
  if (mode === 'movements') return <RouteChunk><InventoryMovements key={w.branchId ?? 'global'} /></RouteChunk>
  if (inventoryAlias || mode === 'stock') return <RouteChunk><InventoryPage /></RouteChunk>
  return <RouteChunk><ProductsPage /></RouteChunk>
}

function PurchasesAlias() {
  const w = useTenantWorkspace()
  const [params] = useSearchParams()
  return <Navigate replace to={`${w.base}/abastecimiento?${params}`} />
}

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/" element={<LoginPage />} />
      <Route path="/contingencia" element={<ContingencyPage />} />
      <Route element={<SessionGate />}>
        <Route path="/entrada" element={<EntryRouter />} />
        <Route path="/plataforma" element={<PlatformLayout />}><Route index element={<RouteChunk><PlatformPage /></RouteChunk>} /></Route>
        <Route path="/seleccionar-botica" element={<SelectionLayout><TenantSelection /></SelectionLayout>} />
        <Route path="/boticas/:tenantId/sucursales" element={<SelectionLayout><BranchSelection /></SelectionLayout>} />
        <Route path="/boticas/:tenantId/configuracion" element={<SelectionLayout><TenantOnboardingPage /></SelectionLayout>} />
        <Route path="/boticas/:tenantId/:scope/:branchId" element={<WorkspaceLayout />}>
          <Route index element={<DashboardRoute />} />
          <Route path="ventas" element={<PosRoute />} />
          <Route path="caja" element={<BranchRoute title="Arqueos y cajas" path="caja" action="Ir a la caja de la sucursal" overview="cash"><CashPage /></BranchRoute>} />
          <Route path="categorias" element={<RouteChunk><CategoriesPage /></RouteChunk>} />
          <Route path="productos" element={<ProductsRoute />} />
          <Route path="compras" element={<PurchasesAlias />} />
          <Route path="abastecimiento" element={<RouteChunk><SupplyPage /></RouteChunk>} />
          <Route path="inventario" element={<ProductsRoute inventoryAlias />} />
          <Route path="empleados" element={<RouteChunk><EmployeesPage /></RouteChunk>} />
          <Route path="transferencias" element={<BranchRoute title="Transferencias" path="transferencias" action="Gestionar transferencias de la sucursal" allowOwnerGlobal><RouteChunk><TransfersPage /></RouteChunk></BranchRoute>} />
          <Route path="transferencias/sencillo" element={<BranchRoute title="Transferencias de efectivo" path="transferencias/sencillo" action="Ir a transferencias de efectivo" allowOwnerGlobal><RouteChunk><CashTransfersPage /></RouteChunk></BranchRoute>} />
          <Route path="reportes" element={<RouteChunk><ReportsPage /></RouteChunk>} />
          <Route path="comisiones" element={<RouteChunk><CommissionsPage /></RouteChunk>} />
          <Route path="notificaciones" element={<BranchRoute title="Notificaciones" path="notificaciones" action="Ver avisos de la sucursal"><RouteChunk><NotificationsPage /></RouteChunk></BranchRoute>} />
          <Route path="configuracion" element={<SettingsPage />} />
          <Route path="auditoria" element={<AuditRedirect />} />
          <Route path="importacion" element={<BranchRoute title="Importaciones anteriores" path="importacion" action="Consultar importaciones anteriores"><RouteChunk><ImportPage historicalOnly /></RouteChunk></BranchRoute>} />
          <Route path="sincronizacion" element={<BranchRoute title="Contingencia" path="sincronizacion" action="Ir a contingencia de la sucursal"><OfflinePage /></BranchRoute>} />
          <Route path=":module" element={<ModulePage />} />
        </Route>
      </Route>
      <Route path="*" element={<main className="state-block"><h1>No encontramos esta página</h1><p>Regresa al inicio para continuar.</p><Link className="button primary" to="/">Ir al inicio</Link></main>} />
    </Routes>
  )
}
