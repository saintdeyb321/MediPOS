import { useEffect } from 'react'
import { OfflinePosFallback, lockOfflineAuthority, offlineReadModule } from '../offline'
import { isTransportLoss, posOfflineEnabled } from '../../shared/api/posOffline'
import { ApiError } from '../../shared/api/http'
import { Link, Navigate, Outlet, useLocation } from 'react-router'
import { useAuthState, useSession } from '../access'
import { ApiErrorState as ErrorState } from '../access'
import { LoadingState as Loading } from '../../shared/ui/States'

export function SessionGate() {
  const session = useSession()
  const location = useLocation()
  const { expired } = useAuthState()
  const invalid = expired || session.isSuccess && !session.data ||
    session.error instanceof ApiError && [401, 403].includes(session.error.status)
  useEffect(() => { if (posOfflineEnabled() && invalid) lockOfflineAuthority() }, [invalid])
  if (expired) return <Navigate to="/" replace />
  if (session.isPending) return <Loading label="Verificando tu sesión…" />
  if (session.data && isTransportLoss(session.error) && offlineReadModule(location.pathname, location.search)) return <Outlet />
  if (session.isError) return <OfflinePosFallback error={session.error} userId={session.data?.userId} retry={() => void session.refetch()} fallback={<main className="session-recovery"><ErrorState error={session.error} retry={() => void session.refetch()} /><Link className="text-link" to="/">Volver al ingreso</Link></main>} />
  if (!session.data) return <Navigate to="/" replace />
  return <Outlet />
}
