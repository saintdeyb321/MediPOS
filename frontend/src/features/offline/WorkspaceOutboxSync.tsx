import { invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { useRuntime, useWorkspace } from '../access'
import { synchronizeOutbox } from './workflow'
import { offlineStorage, scopeKey, subscribeToOutbox } from './storage'

// Mounted for the authenticated workspace, independent of the selected module.
export function WorkspaceOutboxSync() {
  const w = useWorkspace(); const { http, service } = useRuntime(); const client = useQueryClient()
  const { tenantId, branchId } = w; const userId = w.session.userId; const membershipId = w.access.membershipId
  const key = scopeKey({ tenantId, branchId, userId, membershipId })
  const [state, setState] = useState({ key, pending: 0, conflict: 0, failed: false })
  useEffect(() => {
    if (!http) return
    const abort = new AbortController(); const scope = { tenantId, branchId, userId, membershipId }; let running = false
    const read = async () => {
      const rows = await offlineStorage.outbox(scope, true)
      const pending = rows.filter(row => row.status === 'pending').length
      const conflict = rows.filter(row => row.status === 'conflict' || row.status === 'rejected').length
      if (!abort.signal.aborted) setState({ key, pending, conflict, failed: false })
      return pending
    }
    const sync = async () => {
      if (running || abort.signal.aborted || !navigator.onLine) return
      running = true
      try {
        if (!await read() || abort.signal.aborted) return
        const changed = await synchronizeOutbox(scope, service, http, abort.signal)
        if (!abort.signal.aborted) {
          await read()
          if (changed) await invalidateWorkspaceReads(client, tenantId, [branchId], ['stock-availability', 'home-dashboard', 'branch-overview'])
          if (changed) await client.invalidateQueries({ predicate: q => q.queryKey[0] === 'tenant' && q.queryKey[1] === tenantId && q.queryKey[2] === branchId && ['stock', 'inventory-lots', 'product-search', 'current-cash'].includes(String(q.queryKey[3])) })
        }
      } catch { if (!abort.signal.aborted) setState(previous => previous.key === key ? { ...previous, failed: true } : { key, pending: 0, conflict: 0, failed: true }) }
      finally { running = false }
    }
    void sync(); const timer = window.setInterval(() => void sync(), 10_000); window.addEventListener('online', sync)
    const unsubscribe = subscribeToOutbox(sync)
    return () => { abort.abort(); clearInterval(timer); window.removeEventListener('online', sync); unsubscribe() }
  }, [http, service, client, tenantId, branchId, userId, membershipId, key])
  const { pending, conflict, failed } = state
  return state.key === key && (pending || conflict || failed) ? <aside className="notice warning" role="status">{pending} eventos locales por verificar.{conflict > 0 && ' Hay eventos con conflicto o rechazo por revisar.'}{failed && ' La sincronización sigue pendiente. Tus registros se conservaron.'} <Link to={w.base + '/sincronizacion'}>Revisar cola y conflictos</Link></aside> : null
}
