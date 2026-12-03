import { useEffect, useState } from 'react'
import { useLocation } from 'react-router'
import { OfflinePosFallback, OfflineReadView, lockOfflineAuthority, offlineReadGrant, offlineReadModule } from '../../features/offline'
import type { OfflineReadGrant, OfflineReadModule } from '../../features/offline'
import { isTransportLoss, posOfflineEnabled } from '../../shared/api/posOffline'
import { VolatileCartContext, emptyCart } from '../../features/pos'
import { ShieldCheck } from 'lucide-react'
import { WorkspaceContext, useOperationalWorkspace, accessMessage, ApiErrorState, verifiedAccess } from '../../features/access'
import type { Session, Workspace } from '../../features/access'
import { ApiError } from '../../shared/api/http'
import { BackLink } from '../../shared/ui/BackLink'
import { LoadingState } from '../../shared/ui/States'
import { Button } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { SelectionLayout } from './SelectionLayout'
import { WorkspaceShell } from './WorkspaceShell'

export function WorkspaceLayout() {
  const state = useOperationalWorkspace()
  const { tenantId, branchId, valid, session } = state
  if (valid && session.data) {
    // The server's absolute deadline belongs to the login. Trusted activity only changes the idle deadline.
    const key = [session.data.userId, session.data.expiresAtUtc, tenantId, branchId].join('/')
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
  const { tenantId, branchId, tenants, branches, access, session } = state
  const location = useLocation()
  const readModule = offlineReadModule(location.pathname, location.search)
  const [grants, setGrants] = useState<Partial<Record<OfflineReadModule, OfflineReadGrant>>>({})
  const memory = useState(emptyCart)
  const [admittedScope, setAdmittedScope] = useState<string | null>(null)
  const branch = branches.isSuccess ? branches.data.find(b => b.id === branchId) : undefined
  const context = verifiedAccess(access.data, identity, tenantId, branchId)
  const denial = [session.error, access.error, branches.error].find(error =>
    error instanceof ApiError && (error.status === 401 || error.status === 403))
  const denied = Boolean(denial)
  const revoked = denied || access.isSuccess && (!access.data.isAllowed || !context) ||
    branches.isSuccess && !branch || admittedScope !== null && context && admittedScope !== [context.membershipId, context.role].join('/')
  useEffect(() => { if (posOfflineEnabled() && revoked) lockOfflineAuthority() }, [revoked])
  const scope = denied ? null : access.isSuccess && !access.isFetching && branches.isSuccess && session.isSuccess
    ? context && access.data.isAllowed && branch ? [context.membershipId, context.role].join('/') : null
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

  const back = <BackLink to={`/boticas/${tenantId}/sucursales?elegir=1`}>Elegir otra sucursal</BackLink>
  // A known denial or a protocol/HTTP error takes precedence over any transport failure.
  const errors = [access.error, branches.error, session.error].filter(error => error != null)
  const error = denial ?? errors.find(error => !isTransportLoss(error)) ?? errors[0]
  const grant = readModule && grants[readModule]
  if (readModule && grant && !revoked && isTransportLoss(error)) return <OfflineReadView key={readModule} module={readModule} grant={grant}
    retry={() => { void session.refetch(); void access.refetch(); void branches.refetch() }} />
  if (posOfflineEnabled() && !revoked && isTransportLoss(error)) return <OfflinePosFallback
    error={error} userId={identity.userId} membershipId={context?.membershipId}
    retry={() => { void session.refetch(); void access.refetch(); void branches.refetch() }}
    fallback={<SelectionLayout>{back}<ApiErrorState error={error} /></SelectionLayout>} />
  if (access.isPending || branches.isPending || session.isPending || (admittedScope === null && access.isFetching)) return <LoadingState label="Verificando acceso a la sucursal…" />
  if (access.isError || branches.isError || session.isError) return (
    <SelectionLayout>
      {back}
      <ApiErrorState error={error} retry={() => { void access.refetch(); void branches.refetch(); void session.refetch() }} />
    </SelectionLayout>
  )
  if (!access.data.isAllowed || !context || !branch) return (
    <SelectionLayout>
      {back}
      <Panel className="state-block" role="alert">
        <span className="state-icon warning"><ShieldCheck aria-hidden="true" /></span>
        <h1>Tu acceso está restringido</h1>
        <p>{accessMessage(access.data.isAllowed ? 'access.context_changed' : access.data.code, context?.role)}</p>
        <Button variant="secondary" onClick={() => { if (!branch) void branches.refetch(); void access.refetch() }}>Comprobar acceso de nuevo</Button>
      </Panel>
    </SelectionLayout>
  )
  const tenant = tenants.data?.pages.flatMap(page => page.items).find(t => t.tenantId === tenantId)
  const workspace: Workspace = {
    tenantId, branchId, tenantName: tenant?.tradingName ?? 'Botica seleccionada',
    branch, access: context, session: identity, base: `/boticas/${tenantId}/sucursales/${branchId}`,
  }
  return <WorkspaceContext.Provider value={workspace}><VolatileCartContext.Provider value={memory}><WorkspaceShell workspace={workspace} /></VolatileCartContext.Provider></WorkspaceContext.Provider>
}
