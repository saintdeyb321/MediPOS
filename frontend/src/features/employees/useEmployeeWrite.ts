import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { employeesApi, personnelKey, sameId } from './api'
import type { Employee, WorkerProfile } from './api'
import type { WorkWindow } from './schedule'
import { resetOwnWorkspace } from './accessReset'

type Kind = 'branches' | 'schedule' | 'deactivate' | 'profile' | 'archive'
export function useEmployeeWrite(offset: number) {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const client = useQueryClient()
  const directory = personnelKey(w.tenantId, w.session.userId, w.access.membershipId)
  const [params, setParams] = useSearchParams(); const latest = useRef(params)
  useEffect(() => { latest.current = params }, [params])
  const pending = params.get('employeePending'); const targetId = params.get('employee') ?? ''
  const [busy, setBusy] = useState(false); const running = useRef(false); const [denied, setDenied] = useState(false)
  const [error, setError] = useState<unknown>(null); const [notice, setNotice] = useState(''); const [observed, setObserved] = useState<Employee | null>(null)
  const controller = useRef<AbortController | null>(null); const mounted = useRef(true); const selfMutation = useRef(false)
  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false; controller.current?.abort()
      // A cancelled response does not prove a self-access write failed on the server.
      if (selfMutation.current) { selfMutation.current = false; resetOwnWorkspace(client, w.tenantId) }
    }
  }, [client, w.tenantId])
  function mark(kind: Kind | null, employeeId = targetId) {
    const next = new URLSearchParams(latest.current)
    if (kind) next.set('employeePending', kind); else next.delete('employeePending')
    next.set('employee', employeeId); next.set('employeePage', String(offset))
    latest.current = next; setParams(next, { replace: true })
  }
  async function read(employeeId: string, signal: AbortSignal, reconcileTerminal = true) {
    if (!http) throw new ApiError(0, 'client.https_required')
    const rows = await employeesApi(http).list(w, 0, 1, signal, employeeId)
    if (!mounted.current || signal.aborted) return
    const result = rows.find(row => sameId(row.membershipId, employeeId))
    if (!result) throw new ApiError(404, 'employees.not_on_page')
    setObserved(result)
    const kind = latest.current.get('employeePending')
    if (reconcileTerminal && (kind === 'deactivate' && !result.isActive || kind === 'archive' && result.archivedAt)) {
      mark(null, employeeId); setError(null); setNotice(kind === 'archive' ? 'Retiro del directorio verificado.' : 'Desactivación verificada al consultar la misma membresía inactiva. No se repitió el POST.')
      void client.invalidateQueries({ queryKey: directory })
    }
    return result
  }
  async function run(kind: Kind, employee: Employee, write: (signal: AbortSignal) => Promise<unknown>, matches: (current: Employee) => boolean) {
    if (!http || running.current || latest.current.has('employeePending') || denied || w.access.role !== 'owner') return
    if (employee.archivedAt || employee.role === 'owner' || sameId(employee.userId, w.session.userId) ||
      kind !== 'profile' && kind !== 'archive' && !employee.isActive) return
    running.current = true; setBusy(true); setError(null); setNotice(''); setObserved(null); mark(kind, employee.membershipId); controller.current = new AbortController()
    let acknowledged = false; let reevaluate = sameId(employee.userId, w.session.userId) || sameId(employee.membershipId, w.access.membershipId)
    selfMutation.current = reevaluate
    try {
      await client.cancelQueries({ queryKey: directory })
      await write(controller.current.signal); acknowledged = true
      if (!mounted.current) return
      const current = await read(employee.membershipId, controller.current.signal, false)
      if (!mounted.current) return
      if (current && matches(current)) {
        mark(null, employee.membershipId); setNotice('Cambio guardado y empleado consultado nuevamente en el servidor. No se repitió la operación.')
        void client.invalidateQueries({ queryKey: directory })
        return true
      }
      setNotice('El servidor respondió, pero la lectura no coincide con lo enviado. Compara el estado actual antes de otra escritura.')
    } catch (failure) {
      if (!mounted.current) return
      setError(failure)
      if (!acknowledged && failure instanceof ApiError && !failure.outcomeUnknown) {
        mark(null, employee.membershipId)
        if (failure.status === 401 || failure.status === 403) { setDenied(true); reevaluate = true }
      }
      try { await read(employee.membershipId, controller.current.signal) } catch { /* Keep failure and pending status; no fabricated rollback. */ }
    } finally {
      running.current = false
      if (reevaluate && (mounted.current || selfMutation.current)) { selfMutation.current = false; resetOwnWorkspace(client, w.tenantId) }
      if (mounted.current) setBusy(false)
    }
    return false
  }
  async function consult() {
    if (!targetId || !http || running.current) return
    running.current = true; setBusy(true); setError(null); setObserved(null); controller.current = new AbortController()
    try { await read(targetId, controller.current.signal) } catch (failure) { if (mounted.current) setError(failure) }
    finally { running.current = false; if (mounted.current) setBusy(false) }
  }
  function acknowledge() {
    if (running.current || !observed || !pending || pending === 'deactivate' || pending === 'archive' || !sameId(observed.membershipId, targetId)) return
    mark(null); setError(null); setNotice('El operador verificó el registro original y concilió la finalización. La escritura no se volvió a enviar.')
    if (sameId(observed.userId, w.session.userId)) resetOwnWorkspace(client, w.tenantId)
  }
  const idsKey = (ids: readonly string[]) => [...ids].map(id => id.toLowerCase()).sort().join('/')
  const scheduleKey = (windows: readonly WorkWindow[]) => windows.map(row => `${row.dayOfWeek}/${row.startTime}/${row.endTime}/${Boolean(row.endsNextDay)}`).sort().join('|')
  useNavigationProtection({ busy, pending: Boolean(pending) })
  return { busy, pending, targetId, error, notice, observed, consult, acknowledge, locked: busy || Boolean(pending) || denied || !http,
    profile: (employee: Employee, profile: WorkerProfile) => run('profile', employee, signal => employeesApi(http!).profile(w, employee, profile, signal),
      row => row.givenNames === profile.givenNames && row.familyNames === profile.familyNames && row.role === profile.role && row.isActive === (employee.isActive || profile.reactivate)),
    branches: (employee: Employee, ids: string[], available: readonly string[]) => run('branches', employee, signal => employeesApi(http!).branches(w, employee, ids, available, signal), row => idsKey(row.branchIds) === idsKey(ids)),
    schedule: (employee: Employee, windows: WorkWindow[]) => run('schedule', employee, signal => employeesApi(http!).schedule(w, employee, windows, signal), row => scheduleKey(row.schedule) === scheduleKey(windows)),
    deactivate: (employee: Employee) => run('deactivate', employee, signal => employeesApi(http!).deactivate(w, employee, signal), row => !row.isActive),
    archive: (employee: Employee) => run('archive', employee, signal => employeesApi(http!).archive(w, employee, signal), row => Boolean(row.archivedAt) && !row.isActive),
  }
}
export type EmployeeWrite = ReturnType<typeof useEmployeeWrite>
