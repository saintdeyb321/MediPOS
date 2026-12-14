import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, nullable, object, oneOf, text, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope } from '../../shared/api/contracts'
import { weekday, wireTime } from './schedule'
import type { WorkWindow } from './schedule'

const role = oneOf('cashier', 'pharmacist')
const status = oneOf('pending', 'expired', 'claimed', 'revoked')
const window = object<WorkWindow>({
  dayOfWeek: weekday, startTime: wireTime, endTime: wireTime,
  endsNextDay: value => value === undefined ? undefined : boolean(value),
})
export const designation = object({
  id: uuid, tenantId: uuid, intentionId: uuid, email: text, role, branches: array(uuid),
  windows: array(window), status, expiresAt: nullable(utc),
  givenNames: value => value === undefined ? null : nullable(text)(value),
  familyNames: value => value === undefined ? null : nullable(text)(value),
  replacesId: value => value === undefined ? null : nullable(uuid)(value),
})
export type Designation = ReturnType<typeof designation>
export interface DesignationInput { intentionId: string; email: string; role: Designation['role']; branches: string[]; windows: WorkWindow[]; givenNames: string; familyNames: string }
export interface DesignationTarget { kind: 'issue' | 'revoke'; id: string }

const branchKey = (ids: string[]) => ids.map(id => id.toLowerCase()).sort().join('/')
const windowKey = (windows: WorkWindow[]) => windows.map(row =>
  [row.dayOfWeek, row.startTime.replace(/\.0+$/, ''), row.endTime.replace(/\.0+$/, ''), Boolean(row.endsNextDay)].join('/')).sort().join('|')

export function gmailApi(http: HttpClient, scope: BranchScope) {
  const tenant = uuid(scope.tenantId)
  const root = '/api/tenants/' + tenant + '/employee-gmail-designations'
  function read(data: unknown): Designation {
    const result = designation(data)
    if (result.tenantId !== tenant) throw new ApiError(0, 'client.unexpected_response')
    return result
  }
  function receipt(data: unknown, match: (result: Designation) => boolean): Designation {
    try {
      const row = read(data)
      if (!match(row)) throw new Error('Unexpected receipt')
      return row
    } catch {
      throw new ApiError(0, 'client.outcome_unknown', undefined, true)
    }
  }
  return {
    async list(signal?: AbortSignal, target?: DesignationTarget, offset = 0) {
      const query = new URLSearchParams({ limit: '20', offset: String(offset) })
      if (target) query.set(target.kind === 'issue' ? 'intentionId' : 'designationId', uuid(target.id))
      const rows = array(read)(await http.request(root + '?' + query, { signal }))
      if (target && (rows.length > 1 || rows.some(row => (target.kind === 'issue' ? row.intentionId : row.id) !== target.id)))
        throw new ApiError(0, 'client.unexpected_response')
      return rows
    },
    async issue(input: DesignationInput, signal: AbortSignal, replaces?: string) {
      const result = await http.request(replaces ? root + '/' + uuid(replaces) : root, { method: replaces ? 'PUT' : 'POST', body: input, signal })
      return receipt(result, row => row.intentionId === input.intentionId && row.role === input.role &&
        row.replacesId === (replaces ?? null) &&
        row.email === input.email.trim().toLowerCase() && row.givenNames === input.givenNames.trim() && row.familyNames === input.familyNames.trim() &&
        branchKey(row.branches) === branchKey(input.branches) && windowKey(row.windows) === windowKey(input.windows))
    },
    async revoke(id: string, signal: AbortSignal) {
      const result = await http.request(root + '/' + uuid(id) + '/revoke', { method: 'POST', body: {}, signal })
      return receipt(result, row => row.id === id && row.status === 'revoked')
    },
  }
}
