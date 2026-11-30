import { useEffect, useEffectEvent, useState } from 'react'
import { matchPath } from 'react-router'
import { isUuid, useRuntime, useWorkspace } from '../access'
import { isTransportLoss, posOfflineEnabled } from '../../shared/api/posOffline'
import { offlineStorage } from './storage'
import { prepareOffline } from './workflow'

export function offlinePosPath(pathname: string, search: string, error: unknown) {
  if (!posOfflineEnabled() || search || !isTransportLoss(error)) return null
  const match = matchPath('/boticas/:tenantId/sucursales/:branchId/ventas', pathname)
  const { tenantId, branchId } = match?.params ?? {}
  return isUuid(tenantId) && isUuid(branchId) ? { tenantId, branchId } : null
}

export function useAutomaticPosPreparation(cashId: string | null) {
  const workspace = useWorkspace()
  const { service, http } = useRuntime()
  const [prepared, setPrepared] = useState<{ cashId: string; expiresAt: number } | null>(null)
  const start = useEffectEvent(async (id: string, signal: AbortSignal) => {
    if (!http) return
    try {
      const lease = await prepareOffline(workspace, service, http, signal, id)
      if (!signal.aborted) setPrepared({ cashId: id, expiresAt: lease.expiresAt })
    } catch {
      // Failed or aborted preparation grants no new offline authority.
    }
  })
  useEffect(() => {
    if (!posOfflineEnabled() || !http || !cashId || !navigator.serviceWorker) return
    const abort = new AbortController()
    let started = false
    const prepare = () => {
      if (started || abort.signal.aborted || !navigator.serviceWorker.controller) return
      started = true
      void start(cashId, abort.signal)
    }
    queueMicrotask(prepare)
    navigator.serviceWorker.addEventListener('controllerchange', prepare)
    return () => { abort.abort(); navigator.serviceWorker.removeEventListener('controllerchange', prepare) }
  }, [cashId, http])
  useEffect(() => {
    if (!prepared) return
    const timer = window.setTimeout(() => setPrepared(null), Math.max(0, prepared.expiresAt - Date.now()))
    return () => window.clearTimeout(timer)
  }, [prepared])
  return prepared?.cashId === cashId ? prepared.expiresAt : null
}

export function lockOfflineAuthority() {
  void offlineStorage.lock().catch(() => undefined)
}
