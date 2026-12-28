import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, nullable, object, oneOf, text, utc, uuid } from '../../shared/api/contracts'
import type { TenantScope } from '../../shared/api/contracts'
import type { TenantRole } from '../access'
import { timeInput, validSchedule, weekday, wireTime } from './schedule'
import type { WorkWindow } from './schedule'
import { designation } from './gmail.api'

// EmployeeEndpoints / EmployeeDirectoryQueries / MembershipDetails; no invitation or global user directory.
export interface Employee { membershipId: string; userId: string; displayName: string; role: TenantRole; isActive: boolean; createdAt: string; branchIds: string[]; schedule: WorkWindow[]; givenNames?: string | null; familyNames?: string | null; email?: string | null; archivedAt?: string | null; googleEmailVerified?: boolean }
export interface WorkerProfile { givenNames: string; familyNames: string; role: Exclude<TenantRole, 'owner'>; reactivate: boolean }
export interface Membership { id: string; tenantId: string; userId: string; role: TenantRole; isActive: boolean; createdAt: string; deactivatedAt: string | null }
export interface CreateEmployeeInput { userId: string; role: TenantRole }
const role = oneOf('owner', 'pharmacist', 'cashier')
const window = object<WorkWindow>({ dayOfWeek: weekday, startTime: wireTime, endTime: wireTime, endsNextDay: value => value === undefined ? undefined : boolean(value),
  branchId: value => value === undefined ? undefined : uuid(value) })
const optionalText = (value: unknown) => value === undefined ? undefined : nullable(text)(value)
const summary = object<Employee>({ membershipId: uuid, userId: uuid, displayName: text, role, isActive: boolean, createdAt: utc, branchIds: array(uuid), schedule: array(window), givenNames: optionalText, familyNames: optionalText, email: optionalText, archivedAt: value => value === undefined ? null : nullable(utc)(value),
  googleEmailVerified: value => value === undefined ? false : boolean(value) })
const personnel = object({ employees: array(summary), designations: array(designation), hasMore: boolean })
export function personnelKey(tenantId: string, actorId: string, membershipId: string) {
  return ['tenant', tenantId, 'personnel', actorId, membershipId] as const
}
const membership = object<Membership>({ id: uuid, tenantId: uuid, userId: uuid, role, isActive: boolean, createdAt: utc, deactivatedAt: nullable(utc) })
export const sameId = (a: string, b: string) => a.toLowerCase() === b.toLowerCase()
export function canDeactivate(employee: Employee) { return employee.isActive && employee.role !== 'owner' }
function uniqueIds(ids: readonly string[]) { const normalized = ids.map(id => uuid(id).toLowerCase()); return new Set(normalized).size === normalized.length }
function scoped(data: unknown, scope: TenantScope, target?: Employee) {
  const result = membership(data)
  if (!sameId(result.tenantId, uuid(scope.tenantId)) || target && (!sameId(result.id, target.membershipId) || !sameId(result.userId, target.userId) || result.role !== target.role)) throw new ApiError(0, 'client.unexpected_response')
  return result
}
export function employeesApi(http: HttpClient) {
  const root = (scope: TenantScope) => `/api/tenants/${uuid(scope.tenantId)}/employees`
  return {
    async personnel(scope: TenantScope, offset: number, q: string, signal?: AbortSignal) {
      const query = new URLSearchParams({ offset: String(offset), limit: '20' })
      if (q) query.set('q', q)
      const result = personnel(await http.request(`/api/tenants/${uuid(scope.tenantId)}/personnel?${query}`, { signal }))
      if (result.employees.length + result.designations.length > 20 ||
        !uniqueIds(result.employees.map(row => row.membershipId)) || !uniqueIds(result.designations.map(row => row.id)) ||
        result.employees.some(row => row.archivedAt || !uniqueIds(row.branchIds) || !validSchedule(row.schedule)) ||
        result.designations.some(row => !sameId(row.tenantId, scope.tenantId) || !['pending', 'expired'].includes(row.status)))
        throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async list(scope: TenantScope, offset = 0, limit = 20, signal?: AbortSignal, membershipId?: string) {
      if (!Number.isInteger(offset) || offset < 0 || offset > 10000 || !Number.isInteger(limit) || limit < 1 || limit > 100) throw new RangeError('Invalid employee page')
      const target = membershipId ? '&membershipId=' + uuid(membershipId) : ''
      const result = array(summary)(await http.request(`${root(scope)}?offset=${offset}&limit=${limit}${target}`, { signal }))
      if (!uniqueIds(result.map(row => row.membershipId)) || result.some(row => !uniqueIds(row.branchIds) || !validSchedule(row.schedule))) throw new ApiError(0, 'client.unexpected_response')
      if (membershipId && (result.length > 1 || result.some(row => !sameId(row.membershipId, membershipId)))) throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async create(scope: TenantScope, input: CreateEmployeeInput, signal?: AbortSignal) {
      // No arbitrary identity input may bypass the invitation's Google acceptance and Owner approval.
      void scope; void input; void signal
      throw new ApiError(409, 'membership.invitation_required')
    },
    async profile(scope: TenantScope, employee: Employee, profile: WorkerProfile, signal?: AbortSignal) {
      const data = await http.request(`${root(scope)}/${uuid(employee.membershipId)}/worker`, { method: 'PUT', body: profile, signal })
      if (data !== undefined) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
    },
    async branches(scope: TenantScope, employee: Employee, branchIds: string[], availableIds: readonly string[], signal?: AbortSignal) {
      if (!employee.isActive || !uniqueIds(branchIds) || branchIds.some(id => !availableIds.some(available => sameId(id, available)))) throw new ApiError(400, 'employees.invalid_branches')
      const data = await http.request(`${root(scope)}/${uuid(employee.membershipId)}/branches`, { method: 'PUT', body: { branchIds }, signal })
      if (data !== undefined) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
    },
    async schedule(scope: TenantScope, employee: Employee, windows: WorkWindow[], signal?: AbortSignal) {
      if (!employee.isActive || !validSchedule(windows)) throw new ApiError(400, 'employees.invalid_schedule')
      const data = await http.request(`${root(scope)}/${uuid(employee.membershipId)}/schedule`, { method: 'PUT', body: { windows: windows.map(row => ({ dayOfWeek: row.dayOfWeek, startTime: timeInput(row.startTime)!, endTime: timeInput(row.endTime)!, ...(row.endsNextDay ? { endsNextDay: true } : {}) })) }, signal })
      if (data !== undefined) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
    },
    async branchSchedules(scope: TenantScope, employee: Employee, branchIds: string[], windows: WorkWindow[], signal?: AbortSignal) {
      if (!employee.isActive || !uniqueIds(branchIds) || !validSchedule(windows) ||
        windows.some(row => !row.branchId || !branchIds.includes(row.branchId))) throw new ApiError(400, 'employees.invalid_schedule')
      const data = await http.request(`${root(scope)}/${uuid(employee.membershipId)}/branch-schedules`, {
        method: 'PUT', body: { branchIds, windows }, signal,
      })
      if (data !== undefined) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
    },
    async deactivate(scope: TenantScope, employee: Employee, signal?: AbortSignal) {
      // No count from a paginated snapshot can make Owner deactivation safe without a server invariant.
      if (!canDeactivate(employee)) throw new ApiError(409, 'employees.owner_deactivation_blocked')
      const data = await http.request(`${root(scope)}/${uuid(employee.membershipId)}/deactivate`, { method: 'POST', body: {}, signal })
      try { const result = scoped(data, scope, employee); if (result.isActive || !result.deactivatedAt) throw new Error(); return result }
      catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async archive(scope: TenantScope, employee: Employee, signal?: AbortSignal) {
      const data = await http.request(`${root(scope)}/${uuid(employee.membershipId)}/archive`, { method: 'POST', body: {}, signal })
      if (data !== undefined) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
    },
  }
}
