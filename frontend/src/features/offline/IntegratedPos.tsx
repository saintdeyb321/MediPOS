import { useEffect, useEffectEvent } from 'react'
import { useLocation } from 'react-router'
import { ContingencyPage } from './ContingencyPage'
import { offlinePosPath } from './integratedPosControls'

export function OfflinePosFallback({ error, retry, userId, membershipId, fallback, onQueued, embedded = false }: {
  error: unknown; retry: () => void; userId?: string; membershipId?: string; fallback: React.ReactNode; onQueued?: () => void; embedded?: boolean
}) {
  const { pathname, search } = useLocation()
  const scope = offlinePosPath(pathname, search, error)
  const probe = useEffectEvent(retry)
  const active = Boolean(scope)
  useEffect(() => {
    if (!active) return
    const refresh = () => probe()
    const interval = window.setInterval(refresh, 10_000)
    window.addEventListener('online', refresh)
    return () => { window.removeEventListener('online', refresh); window.clearInterval(interval) }
  }, [active])
  return scope
    ? <ContingencyPage key={[scope.tenantId, scope.branchId, userId, membershipId].join('/')}
        posScope={{ ...scope, userId, membershipId }} onQueued={onQueued} embedded={embedded} />
    : fallback
}
