import { useEffect, useState } from 'react'
import type { ReactNode } from 'react'
import { Navigate, Outlet, useLocation } from 'react-router'
import { OfflinePosFallback, OfflineReadView, WorkspaceOutboxSync, lockOfflineAuthority, offlineReadGrant, offlineReadModule } from '../../features/offline'
import type { OfflineReadGrant, OfflineReadModule } from '../../features/offline'
import { isTransportLoss, posOfflineEnabled } from '../../shared/api/posOffline'
import { VolatileCartContext, emptyCart } from '../../features/pos'
import { ShieldCheck } from 'lucide-react'
import { WorkspaceContext, TenantWorkspaceContext, useLicenseBoundary, useOperationalWorkspace, accessMessage, ApiErrorState, OutsideSchedule, rememberView, restrictedLicense, sessionAudience, verifiedAccess } from '../../features/access'
import type { Branch, Session, TenantWorkspace, Workspace } from '../../features/access'
import { ApiError } from '../../shared/api/http'
import { BackLink } from '../../shared/ui/BackLink'
import { LoadingState } from '../../shared/ui/States'
import { Button } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { LicenseBlocked } from '../../features/tenants'
import { SelectionLayout } from './SelectionLayout'
import { WorkspaceShell } from './WorkspaceShell'
import { availableNavigation, tenantModules, workspaceLanding } from '../navigation'

export function WorkspaceLayout() {
  const state = useOperationalWorkspace()
  const { tenantId, valid, session } = state
  if (valid && session.data) {
    const key = [...sessionAudience(session.data)!, tenantId].join('/')
    return <WorkspaceForSession key={key} state={state} identity={session.data} />
  }
  if (valid) return <LoadingState label="Verificando acceso a la sucursal…" />
  return (
    <SelectionLayout>
      <BackLink to="/seleccionar-botica?elegir=1">Elegir botica</BackLink>
      <div className="state-block"><h1>Dirección no válida</h1><p>Selecciona una botica y sucursal para continuar.</p></div>
    </SelectionLayout>
  )
}

function WorkspaceForSession({ state, identity }: { state: ReturnType<typeof useOperationalWorkspace>; identity: Session }) {
  const { tenantId, branchId, global, branches, access, session } = state
  const location = useLocation()
  const base = `/boticas/${tenantId}/${global ? 'vista/global' : 'sucursales/' + branchId}`
  const module = location.pathname.slice(base.length).split('/')[1] ?? ''
  const independent = tenantModules.has(module)
  const readModule = global ? null : offlineReadModule(location.pathname, location.search)
  const [grants, setGrants] = useState<Partial<Record<OfflineReadModule, OfflineReadGrant>>>({})
  const memory = useState(emptyCart)
  const [admittedScope, setAdmittedScope] = useState<string | null>(null)
  const [lastFrame, setLastFrame] = useState<{ workspace: TenantWorkspace; branches: Branch[] } | null>(null)
  const branch = branches.isSuccess ? branches.data.find(b => b.id === branchId) : undefined
  const context = verifiedAccess(access.data, identity, tenantId, branchId)
  const license = restrictedLicense(access.data, context)
  const deadlineReached = useLicenseBoundary(context?.licenseDeadline ?? lastFrame?.workspace.access.licenseDeadline, access.refetch)
  const shiftBoundary = useLicenseBoundary(context?.scheduleDeadline, access.refetch)
  const denial = [session.error, access.error, branches.error].find(error =>
    error instanceof ApiError && (error.status === 401 || error.status === 403))
  const denied = Boolean(denial)
  const permitted = Boolean(access.data?.isAllowed && context && (global ? context.role === 'owner' : branch))
  const revoked = denied || Boolean(license) || deadlineReached || shiftBoundary || access.isSuccess && (!access.data.isAllowed || !context) ||
    branches.isSuccess && !global && !branch || global && Boolean(context && context.role !== 'owner')
  useEffect(() => { if (posOfflineEnabled() && revoked) lockOfflineAuthority() }, [revoked])
  const scope = revoked ? null : access.isSuccess && !access.isFetching && branches.isSuccess && session.isSuccess
    ? context && permitted ? [branchId, context.membershipId, context.role].join('/') : null
    : undefined
  if ((revoked || (scope !== undefined && scope !== admittedScope)) && Object.keys(grants).length) setGrants({})
  else if (readModule && scope !== undefined && scope !== null && scope === admittedScope && context && !revoked) {
    const grant = offlineReadGrant(readModule, context, identity)
    const prior = grants[readModule]
    if (grant && (!prior || grant.issuedAt !== prior.issuedAt || grant.expiresAt !== prior.expiresAt)) setGrants({ ...grants, [readModule]: grant })
    else if (!grant && prior) setGrants({ ...grants, [readModule]: undefined })
  }
  if (scope !== undefined && scope !== admittedScope) {
    setAdmittedScope(scope)
    memory[1](emptyCart)
  }
  const ownerMembership = permitted && !revoked && context?.role === 'owner' ? context.membershipId : null
  useEffect(() => {
    if (ownerMembership) rememberView(identity, tenantId, ownerMembership, branchId)
  }, [branchId, identity, ownerMembership, tenantId])

  const back = <BackLink to={`/boticas/${tenantId}/sucursales?elegir=1`}>Elegir otra sucursal</BackLink>
  // A known denial or a protocol/HTTP error takes precedence over any transport failure.
  const errors = [access.error, branches.error, session.error].filter(error => error != null)
  const error = denial ?? errors.find(error => !isTransportLoss(error)) ?? errors[0]
  if (license) return <SelectionLayout><LicenseBlocked key={license.state} tenantId={tenantId} license={license} tradingName={context?.tradingName} /></SelectionLayout>
  if (context && !denied && !access.isError && access.data?.code === 'access.schedule_denied') return <SelectionLayout><OutsideSchedule
    context={context} branchName={branch?.name} session={session.isSuccess ? identity : null}
    retry={() => void access.refetch()} checking={access.isFetching} /></SelectionLayout>
  if (deadlineReached && !access.isError) return <LoadingState label="Verificando la vigencia de tu licencia…" />
  if (shiftBoundary && !access.isError) return <LoadingState label="Verificando el horario de trabajo…" />
  const grant = readModule && grants[readModule]
  if (readModule && grant && grant.scope.branchId === branchId && !revoked && isTransportLoss(error)) return <OfflineReadView key={readModule} module={readModule} grant={grant}
    retry={() => { void session.refetch(); void access.refetch(); void branches.refetch() }} />
  if (!global && posOfflineEnabled() && !revoked && isTransportLoss(error)) return <OfflinePosFallback
    error={error} userId={identity.userId} membershipId={context?.membershipId}
    retry={() => { void session.refetch(); void access.refetch(); void branches.refetch() }}
    fallback={<SelectionLayout>{back}<ApiErrorState error={error} /></SelectionLayout>} />
  const frame = (workspace: TenantWorkspace, options: Branch[], ready: boolean, children: ReactNode) => {
    const operation: Workspace | null = ready && workspace.branch && workspace.branchId
      ? { ...workspace, branch: workspace.branch, branchId: workspace.branchId } : null
    return <TenantWorkspaceContext.Provider value={{ ...workspace, viewReady: ready }}><WorkspaceContext.Provider value={operation}>
      <WorkspaceShell workspace={workspace} branches={options} ready={ready}>{children}</WorkspaceShell>
    </WorkspaceContext.Provider></TenantWorkspaceContext.Provider>
  }
  if (access.isPending || branches.isPending || session.isPending || (admittedScope === null && access.isFetching)) {
    const loading = <LoadingState label="Verificando acceso a la sucursal…" />
    if (!lastFrame) return loading
    const retainModule = independent && lastFrame.workspace.access.role === 'owner' && !revoked
    return frame({ ...lastFrame.workspace, base, branchId: null, branch: null }, lastFrame.branches, false, retainModule ? <Outlet /> : loading)
  }
  if (access.isError || branches.isError || session.isError) return (
    <SelectionLayout>
      {back}
      <ApiErrorState error={error} retry={() => { void access.refetch(); void branches.refetch(); void session.refetch() }} />
    </SelectionLayout>
  )
  if (!permitted || !context || !branches.data) return (
    <SelectionLayout>
      {back}
      <Panel className="state-block" role="alert">
        <span className="state-icon warning"><ShieldCheck aria-hidden="true" /></span>
        <h1>{access.data.code === 'access.branch_inactive' ? 'Sucursal inactiva' : 'Tu acceso está restringido'}</h1>
        <p>{accessMessage(global && context?.role !== 'owner' ? 'access.role_denied' : access.data.isAllowed ? 'access.context_changed' : access.data.code, context?.role)}</p>
        {access.data.code !== 'access.branch_inactive' && <Button variant="secondary" onClick={() => { if (!branch) void branches.refetch(); void access.refetch() }}>Comprobar acceso de nuevo</Button>}
      </Panel>
    </SelectionLayout>
  )
  const workspace: TenantWorkspace = {
    tenantId, branchId, tenantName: context.tradingName ?? lastFrame?.workspace.tenantName ?? 'Botica seleccionada',
    branch: branch ?? null, access: context, session: identity, base,
  }
  const options = branches.data
  if (lastFrame?.workspace.branchId !== branchId || lastFrame.branches !== options || lastFrame.workspace.access.role !== context.role)
    setLastFrame({ workspace, branches: options })
  const main = ({ auditoria: 'reportes', importacion: 'productos', categorias: 'productos', inventario: 'productos', compras: 'abastecimiento' } as Record<string, string>)[module] ?? module
  const redirect = context.role !== 'owner' && (!availableNavigation(context.role).some(item => item.id === main) ||
    module === 'importacion' || module === 'categorias')
  return frame(workspace, options, true, redirect ? <Navigate to={workspaceLanding(workspace.base, context.role)} replace /> : independent || global
    ? <Outlet />
    : <VolatileCartContext.Provider key={`${branchId}/${context.membershipId}`} value={memory}><WorkspaceOutboxSync /><Outlet /></VolatileCartContext.Provider>)
}
