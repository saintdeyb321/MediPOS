import { Link, Route, Routes } from 'react-router'
import { SessionGate, LoginPage } from '../../features/auth'
import { TenantSelection } from '../../features/tenants'
import { BranchSelection } from '../../features/branches'
import { DashboardPage } from '../../features/dashboard'
import { PosPage } from '../../features/pos'
import { CashPage } from '../../features/cash'
import { AcceptInvitationPage } from '../../features/employees'
import { SettingsPage, TenantOnboardingPage } from '../../features/settings'
import { ContingencyPage, OfflinePage } from '../../features/offline'
import { OwnerDashboard } from '../../features/reporting'
import { useWorkspace } from '../../features/access'
import { WorkspaceLayout } from '../layouts/WorkspaceLayout'
import { SelectionLayout } from '../layouts/SelectionLayout'
import { PlatformLayout } from '../layouts/PlatformLayout'
import { EntryRouter } from './EntryRouter'
import { availableNavigation } from '../navigation'
import { ModulePage } from './ModulePage'
import { RouteChunk } from './RouteChunk'
import { lazyRoute } from './lazyRoute'

const CategoriesPage = lazyRoute(() => import('../../features/catalog/CategoriesPage').then(module => ({ default: module.CategoriesPage })))
const ProductsPage = lazyRoute(() => import('../../features/catalog/ProductsPage').then(module => ({ default: module.ProductsPage })))
const PurchasesPage = lazyRoute(() => import('../../features/purchasing').then(module => ({ default: module.PurchasesPage })))
const InventoryPage = lazyRoute(() => import('../../features/inventory').then(module => ({ default: module.InventoryPage })))
const EmployeesPage = lazyRoute(() => import('../../features/employees/EmployeesPage').then(module => ({ default: module.EmployeesPage })))
const CashTransfersPage = lazyRoute(() => import('../../features/transfers').then(module => ({ default: module.CashTransfersPage })))
const TransfersPage = lazyRoute(() => import('../../features/transfers').then(module => ({ default: module.TransfersPage })))
const ReportsPage = lazyRoute(() => import('../../features/reporting/ReportsPage').then(module => ({ default: module.ReportsPage })))
const CommissionsPage = lazyRoute(() => import('../../features/commissions').then(module => ({ default: module.CommissionsPage })))
const NotificationsPage = lazyRoute(() => import('../../features/notifications/NotificationsPage').then(module => ({ default: module.NotificationsPage })))
const PlatformPage = lazyRoute(() => import('../../features/platform/PlatformPage').then(module => ({ default: module.PlatformPage })))
const AuditPage = lazyRoute(() => import('../../features/audit').then(module => ({ default: module.AuditPage })))
const ImportPage = lazyRoute(() => import('../../features/product-import').then(module => ({ default: module.ImportPage })))

function DashboardRoute() {
  const { access } = useWorkspace()
  const shortcuts = availableNavigation(access.role).filter(item => ['ventas', 'productos', 'compras', 'inventario'].includes(item.id))
  return <DashboardPage shortcuts={shortcuts} metrics={<OwnerDashboard />} />
}

export function AppRoutes() {
  return (
    <Routes>
      <Route path="/" element={<LoginPage />} />
      <Route path="/aceptar-invitacion" element={<AcceptInvitationPage />} />
      <Route path="/contingencia" element={<ContingencyPage />} />
      <Route element={<SessionGate />}>
        <Route path="/entrada" element={<EntryRouter />} />
        <Route path="/plataforma" element={<PlatformLayout />}><Route index element={<RouteChunk><PlatformPage /></RouteChunk>} /></Route>
        <Route path="/seleccionar-botica" element={<SelectionLayout><TenantSelection /></SelectionLayout>} />
        <Route path="/boticas/:tenantId/sucursales" element={<SelectionLayout><BranchSelection /></SelectionLayout>} />
        <Route path="/boticas/:tenantId/configuracion" element={<SelectionLayout><TenantOnboardingPage /></SelectionLayout>} />
        <Route path="/boticas/:tenantId/sucursales/:branchId" element={<WorkspaceLayout />}>
          <Route index element={<DashboardRoute />} />
          <Route path="ventas" element={<PosPage />} />
          <Route path="caja" element={<CashPage />} />
          <Route path="categorias" element={<RouteChunk><CategoriesPage /></RouteChunk>} />
          <Route path="productos" element={<RouteChunk><ProductsPage /></RouteChunk>} />
          <Route path="compras" element={<RouteChunk><PurchasesPage /></RouteChunk>} />
          <Route path="inventario" element={<RouteChunk><InventoryPage /></RouteChunk>} />
          <Route path="empleados" element={<RouteChunk><EmployeesPage /></RouteChunk>} />
          <Route path="transferencias" element={<RouteChunk><TransfersPage /></RouteChunk>} />
          <Route path="transferencias/sencillo" element={<RouteChunk><CashTransfersPage /></RouteChunk>} />
          <Route path="reportes" element={<RouteChunk><ReportsPage /></RouteChunk>} />
          <Route path="comisiones" element={<RouteChunk><CommissionsPage /></RouteChunk>} />
          <Route path="notificaciones" element={<RouteChunk><NotificationsPage /></RouteChunk>} />
          <Route path="configuracion" element={<SettingsPage />} />
          <Route path="auditoria" element={<RouteChunk><AuditPage /></RouteChunk>} />
          <Route path="importacion" element={<RouteChunk><ImportPage /></RouteChunk>} />
          <Route path="sincronizacion" element={<OfflinePage />} />
          <Route path=":module" element={<ModulePage />} />
        </Route>
      </Route>
      <Route path="*" element={<main className="state-block"><h1>No encontramos esta página</h1><p>Regresa al inicio para continuar.</p><Link className="button primary" to="/">Ir al inicio</Link></main>} />
    </Routes>
  )
}
