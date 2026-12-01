import { useEffect, useEffectEvent, useState } from 'react'
import { matchPath } from 'react-router'
import { isUuid, useRuntime, useWorkspace } from '../access'
import { isTransportLoss, posOfflineEnabled } from '../../shared/api/posOffline'
import { offlineStorage } from './storage'
import { ApiError } from '../../shared/api/http'
import { preparationRenewalLead, prepareOffline } from './workflow'

export function offlinePosPath(pathname: string, search: string, error: unknown) {
  if (!posOfflineEnabled() || search || !isTransportLoss(error)) return null
  const match = matchPath('/boticas/:tenantId/sucursales/:branchId/ventas', pathname)
  const { tenantId, branchId } = match?.params ?? {}
  return isUuid(tenantId) && isUuid(branchId) ? { tenantId, branchId } : null
}

export function useAutomaticPosPreparation(cashId: string | null) {
  const workspace = useWorkspace()
  const { service, http } = useRuntime()
  const { tenantId, branchId, session, access } = workspace
  const scope = [tenantId, branchId, session.userId, session.expiresAtUtc, access.membershipId, access.role, cashId].join('/')
  const [prepared, setPrepared] = useState<{ scope: string; expiresAt: number } | null>(null)
  const start = useEffectEvent((id: string, signal: AbortSignal) => prepareOffline(workspace, service, http!, signal, id))
  useEffect(() => {
    if (!posOfflineEnabled() || !http || !cashId || !navigator.serviceWorker) return
    const controller = new AbortController()
    const { signal } = controller
    const delays = [5000, 15_000, 45_000]
    let attempts = 0
    let timer: number | undefined
    let running = false

    async function refresh(id: string) {
      if (running || signal.aborted || !navigator.onLine || !navigator.serviceWorker.controller) return
      running = true
      window.clearTimeout(timer)
      try {
        const lease = await start(id, signal)
        if (signal.aborted) return
        attempts = 0
        setPrepared({ scope, expiresAt: lease.expiresAt })
        // An authority deadline near expiry must not cause a tight refresh loop.
        timer = window.setTimeout(() => void refresh(id), Math.max(30_000, lease.expiresAt - Date.now() - preparationRenewalLead))
      } catch (error) {
        if (signal.aborted) return
        if (error instanceof ApiError && [401, 403, 404].includes(error.status)) setPrepared(null)
        const retry = isTransportLoss(error) || error instanceof ApiError &&
          (error.code === 'client.timeout' || error.status === 429 || error.status >= 500)
        const delay = delays[attempts++]
        const serverDelay = error instanceof ApiError ? (error.retryAfterSeconds ?? 0) * 1000 : 0
        if (retry && delay !== undefined && serverDelay <= 120_000)
          timer = window.setTimeout(() => void refresh(id), Math.max(delay, serverDelay))
      } finally { running = false }
    }

    const resume = () => { attempts = 0; void refresh(cashId) }
    queueMicrotask(resume)
    navigator.serviceWorker.addEventListener('controllerchange', resume)
    window.addEventListener('online', resume)
    return () => {
      controller.abort()
      window.clearTimeout(timer)
      navigator.serviceWorker.removeEventListener('controllerchange', resume)
      window.removeEventListener('online', resume)
    }
  }, [cashId, http, scope])
  useEffect(() => {
    if (!prepared) return
    const timer = window.setTimeout(() => setPrepared(null), Math.max(0, prepared.expiresAt - Date.now()))
    return () => window.clearTimeout(timer)
  }, [prepared])
  return prepared?.scope === scope ? prepared.expiresAt : null
}

export function lockOfflineAuthority() {
  void offlineStorage.lock().catch(() => undefined)
}
