import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { isUuid, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { tenantKey } from '../../shared/api/contracts'
import { catalogApi } from './api'
import type { ProductDetail } from './api'

type Kind = 'create' | 'global' | 'prices' | 'status' | 'units' | 'metadata'
type FollowUp = { write: (signal: AbortSignal) => Promise<string> }
export function useCatalogWrite(select: (id: string) => void, onConfirmed?: (detail: ProductDetail, section: string | null) => void) {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const client = useQueryClient()
  const [parameters, setParameters] = useSearchParams(); const latest = useRef(parameters)
  const creationKey = `medipos-catalog-creation/${w.session.userId}/${w.tenantId}/${w.access.membershipId}`
  const [legacy] = useState(() => w.branchId ? {
    key: `medipos-catalog-creation/${w.session.userId}/${w.tenantId}/${w.branchId}/${w.access.membershipId}`,
    branchId: w.branchId,
  } : null)
  const [originalCode, setOriginalCode] = useState(() => {
    try { return sessionStorage.getItem(creationKey) ?? (legacy && sessionStorage.getItem(legacy.key)) } catch { return null }
  })
  const [expectedId, setExpectedId] = useState(() => parameters.get('catalogProduct'))
  const receipt = originalCode?.startsWith('receipt:') ? originalCode.split(':') : []
  const receiptId = isUuid(receipt[1]) ? receipt[1] : null
  const receiptBranch = isUuid(receipt[2]) ? receipt[2] : legacy?.branchId
  useEffect(() => { latest.current = parameters }, [parameters])
  const [busy, setBusy] = useState(false); const running = useRef(false); const [denied, setDenied] = useState(false)
  const [error, setError] = useState<unknown>(null); const [confirmed, setConfirmed] = useState(false)
  const [observed, setObserved] = useState<ProductDetail | null>(null)
  const controller = useRef<AbortController | null>(null); const mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; controller.current?.abort() } }, [])
  const pending = parameters.has('catalogPending') || originalCode !== null
  function mark(kind: Kind | null, id?: string) {
    const next = new URLSearchParams(latest.current)
    if (kind) next.set('catalogPending', kind); else { next.delete('catalogPending'); next.delete('catalogProduct') }
    if (id) next.set('catalogProduct', id)
    latest.current = next; setParameters(next, { replace: true })
  }
  function clearCreation() {
    try {
      sessionStorage.removeItem(creationKey)
      if (legacy && sessionStorage.getItem(legacy.key) === originalCode) sessionStorage.removeItem(legacy.key)
      setOriginalCode(null); return true
    }
    catch { setError(new ApiError(0, 'client.catalog_recovery_storage_unavailable')); return false }
  }
  async function refresh(id: string, signal?: AbortSignal) {
    if (!http) throw new ApiError(0, 'client.https_required')
    const api = catalogApi(http)
    const result = await api.ownerDetail(w, id, signal)
    if (!mounted.current || signal?.aborted) return
    client.setQueryData(tenantKey(w, 'catalog-detail', w.session.userId, w.access.membershipId, id), result)
    let observed = result
    if (latest.current.get('catalogPending') === 'units') {
      const configuration = await api.unitConfiguration(w, id, signal)
      if (!mounted.current || signal?.aborted) return
      client.setQueryData(tenantKey(w, 'unit-configuration', w.session.userId, w.access.membershipId, id), configuration)
      observed = { ...result, units: configuration.units }
    }
    setObserved(observed); select(id)
    for (const resource of ['catalog-products', 'catalog-lookup'])
      void client.invalidateQueries({ queryKey: tenantKey(w, resource) })
      void client.invalidateQueries({ queryKey: ['tenant', w.tenantId, 'catalog-categories'] })
    void client.invalidateQueries({ predicate: query => query.queryKey[0] === 'tenant' && query.queryKey[1] === w.tenantId &&
      ['stock-availability', 'product-search', 'pos-products', 'catalog-detail'].includes(String(query.queryKey[3])) &&
      query.queryKey[2] !== 'administration' })
    return observed
  }
  async function run(kind: Kind, id: string | undefined, write: (signal: AbortSignal) => Promise<string>, code?: string, status?: FollowUp) {
    if (running.current || pending || denied || !http || w.access.role !== 'owner') return
    const creating = kind === 'create' || kind === 'global'
    if (creating) {
      if (!code) return
      try {
        const existing = sessionStorage.getItem(creationKey)
        if (existing !== null) { setOriginalCode(existing); return }
        sessionStorage.setItem(creationKey, code)
        setOriginalCode(code)
      } catch { setError(new ApiError(0, 'client.catalog_recovery_storage_unavailable')); return }
    }
    running.current = true; setBusy(true); setError(null); setConfirmed(false); setObserved(null)
    controller.current = new AbortController(); mark(kind, id)
    setExpectedId(id ?? null)
    let acknowledged = false; let affected = id
    try {
      affected = await write(controller.current.signal); acknowledged = true
      if (!mounted.current) return
      setExpectedId(affected)
      mark(kind, affected)
      const verified = await refresh(affected, controller.current.signal)
      if (!mounted.current || !verified) return
      if (creating && !clearCreation()) return
      onConfirmed?.(verified, kind)
      if (status) {
        // The first write has been observed. The independent state change gets its own recovery marker.
        mark('status', affected)
        acknowledged = false
        affected = await status.write(controller.current.signal)
        acknowledged = true
        if (!mounted.current) return
        const final = await refresh(affected, controller.current.signal)
        if (!mounted.current || !final) return
        onConfirmed?.(final, 'status')
      }
      mark(null); setConfirmed(true)
    } catch (failure) {
      if (!mounted.current) return
      setError(failure)
      if (!acknowledged && failure instanceof ApiError && !failure.outcomeUnknown) {
        if (!creating || clearCreation()) mark(null)
        if (failure.status === 401 || failure.status === 403) setDenied(true)
      }
      // Keep the marker on response loss. An early read alone cannot prove rollback or justify another write.
      if (affected) { try { await refresh(affected, controller.current.signal) } catch { /* Keep the original failure. */ } }
    } finally { running.current = false; if (mounted.current) setBusy(false) }
  }
  async function consult(selected = '') {
    let id = latest.current.get('catalogProduct') || selected
    if ((!isUuid(id) && !receiptId) || running.current || !http) return
    running.current = true; setBusy(true); setObserved(null); setError(null); controller.current = new AbortController()
    try {
      if (receiptId) {
        const local = receipt[3] === 'local'
        const api = catalogApi(http)
        if (receipt[2] !== 'tenant' && !receiptBranch) throw new ApiError(403, 'access.branch_required')
        const original = receipt[2] === 'tenant'
          ? await api.tenantCreationReceipt(w, receiptId, controller.current.signal, local)
          : await api.creationReceipt({ tenantId: w.tenantId, branchId: receiptBranch! }, receiptId, controller.current.signal, local)
        id = original.id; setExpectedId(id); mark(local ? 'create' : 'global', id)
      }
      await refresh(id, controller.current.signal)
    } catch (failure) { if (mounted.current) setError(failure) }
    finally { running.current = false; if (mounted.current) setBusy(false) }
  }
  const originalIdentified = Boolean(expectedId || originalCode)
  const canAcknowledge = Boolean(observed && originalIdentified &&
    (!expectedId || expectedId.toLowerCase() === observed.product.id.toLowerCase()) &&
    (originalCode === null || receiptId !== null && expectedId === observed.product.id || originalCode === observed.product.internalCode))
  function acknowledge(code: string) {
    if (!observed || running.current || !pending || !canAcknowledge || code.trim() !== observed.product.internalCode) return
    if (originalCode !== null && !clearCreation()) return
    const section = latest.current.get('catalogPending')
    mark(null); onConfirmed?.(observed, section); setError(null); setConfirmed(true)
  }
  useNavigationProtection({ busy, pending })
  function clearFeedback() {
    if (running.current || pending) return
    setError(null); setConfirmed(false); setObserved(null)
  }
  return { busy, pending, denied, error, confirmed, observed, run, consult, acknowledge, clearFeedback, canAcknowledge, originalIdentified, locked: busy || pending || denied || !http }
}
export type CatalogWrite = ReturnType<typeof useCatalogWrite>
