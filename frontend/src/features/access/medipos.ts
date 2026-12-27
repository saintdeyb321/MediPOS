import { ApiError, HttpClient } from '../../shared/api/http'
import { isUuid, openLicense } from './contracts'
import type { AccessContext, Branch, LicenseAccess, LicenseState, MediPosService, OperationalAccess, Session, TenantPage, TenantRole, WorkWindow } from './contracts'

function object(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new ApiError(0, 'client.unexpected_response')
  return value as Record<string, unknown>
}
function assert(valid: boolean): asserts valid { if (!valid) throw new ApiError(0, 'client.unexpected_response') }
const role = (value: unknown): value is TenantRole => value === 'owner' || value === 'pharmacist' || value === 'cashier'
const date = (value: unknown) => typeof value === 'string' && /Z$|\+00:00$/.test(value) && Number.isFinite(Date.parse(value))
const optionalDate = (value: unknown) => value === null || date(value)
const licenseStates: readonly LicenseState[] = ['current', 'expiring', 'expired', 'suspended', 'scheduled', 'restricted']
const days = ['monday', 'tuesday', 'wednesday', 'thursday', 'friday', 'saturday', 'sunday']
const timePattern = /^(?:[01]\d|2[0-3]):[0-5]\d:[0-5]\d(?:\.\d{1,7})?$/
function parseWorkSchedule(data: unknown): WorkWindow[] | undefined {
  if (data === null || data === undefined) return undefined
  assert(Array.isArray(data))
  return data.map(item => {
    const { dayOfWeek, startTime, endTime, endsNextDay } = object(item)
    assert(typeof dayOfWeek === 'string' && days.includes(dayOfWeek) && typeof startTime === 'string' && timePattern.test(startTime) &&
      typeof endTime === 'string' && timePattern.test(endTime) && (endsNextDay === undefined || typeof endsNextDay === 'boolean'))
    return { dayOfWeek, startTime, endTime, endsNextDay: endsNextDay as boolean | undefined }
  })
}
function parseLicense(data: unknown): LicenseAccess {
  const { state, startsAt, expiresAt, daysUntilExpiry } = object(data)
  assert(licenseStates.includes(state as LicenseState) && optionalDate(startsAt) && optionalDate(expiresAt))
  assert(state === 'restricted' || typeof startsAt === 'string' && typeof expiresAt === 'string')
  assert(state === 'expiring' ? typeof daysUntilExpiry === 'number' && Number.isInteger(daysUntilExpiry) && daysUntilExpiry >= 1 && daysUntilExpiry <= 7 : daysUntilExpiry === null)
  return { state: state as LicenseState, startsAt: startsAt as string | null, expiresAt: expiresAt as string | null, daysUntilExpiry: daysUntilExpiry as number | null }
}
function licenseDeadline(license: LicenseAccess | undefined, evaluatedAt: unknown, startedAt?: number) {
  return license && openLicense(license) ? observedDeadline(license.expiresAt, evaluatedAt, startedAt) : undefined
}
function observedDeadline(boundary: unknown, evaluatedAt: unknown, startedAt?: number) {
  if (!date(boundary) || !date(evaluatedAt) || startedAt === undefined) return undefined
  return startedAt + Math.max(0, Date.parse(boundary as string) - Date.parse(evaluatedAt as string))
}
export function parseSession(data: unknown): Session {
  const value = object(data); assert(isUuid(value.userId))
  const result: Session = { userId: value.userId }
  if (value.issuedAtUtc !== undefined) {
    assert(optionalDate(value.issuedAtUtc))
    result.issuedAtUtc = value.issuedAtUtc as string | null
  }
  if (value.displayName !== undefined && value.displayName !== null) {
    assert(typeof value.displayName === 'string' && value.displayName.trim().length > 0)
    result.displayName = value.displayName
  }
  if (value.expiresAtUtc !== undefined || value.serverTimeUtc !== undefined) {
    assert(optionalDate(value.expiresAtUtc) && date(value.serverTimeUtc))
    result.expiresAtUtc = value.expiresAtUtc as string | null; result.serverTimeUtc = value.serverTimeUtc as string
  }
  if (value.activityExpiresAtUtc !== undefined) {
    assert(typeof result.expiresAtUtc === 'string' && date(value.activityExpiresAtUtc) &&
      Date.parse(value.activityExpiresAtUtc as string) <= Date.parse(result.expiresAtUtc))
    result.activityExpiresAtUtc = value.activityExpiresAtUtc as string
  }
  if (value.preauthorizedEmployeeInvitations !== undefined) {
    assert(typeof value.preauthorizedEmployeeInvitations === 'boolean')
    result.preauthorizedEmployeeInvitations = value.preauthorizedEmployeeInvitations
  }
  if (value.commercialOwnerActivity !== undefined) {
    assert(typeof value.commercialOwnerActivity === 'boolean')
    result.commercialOwnerActivity = value.commercialOwnerActivity
  }
  return result
}
export function parseTenants(data: unknown, startedAt?: number): TenantPage {
  const value = object(data); assert(Array.isArray(value.items)); assert(value.nextAfterTenantId === null || isUuid(value.nextAfterTenantId))
  assert(value.evaluatedAtUtc == null || date(value.evaluatedAtUtc))
  const items = value.items.map(item => {
    const v = object(item); assert(isUuid(v.tenantId) && typeof v.tradingName === 'string' && role(v.role))
    const license = parseLicense(v.license)
    return { tenantId: v.tenantId, tradingName: v.tradingName, role: v.role, license,
      licenseDeadline: licenseDeadline(license, value.evaluatedAtUtc, startedAt) }
  })
  return { items, nextAfterTenantId: value.nextAfterTenantId }
}
export function parseBranches(data: unknown, tenantId: string): Branch[] {
  assert(Array.isArray(data))
  return data.map(item => {
    const v = object(item)
    assert(isUuid(v.id) && v.tenantId === tenantId && isUuid(v.legalEntityId) && typeof v.name === 'string' && typeof v.isMainHub === 'boolean' && date(v.createdAt))
    return { id: v.id, tenantId, legalEntityId: v.legalEntityId, name: v.name, isMainHub: v.isMainHub, createdAt: v.createdAt as string }
  })
}
export function parseAccess(data: unknown, tenantId: string, branchId: string | null, startedAt?: number): OperationalAccess {
  const value = object(data); assert(typeof value.isAllowed === 'boolean' && typeof value.code === 'string')
  let context: AccessContext | null = null
  if (value.context !== null) {
    const v = object(value.context)
    assert(v.tenantId === tenantId && v.branchId === branchId && isUuid(v.userId) && isUuid(v.membershipId) && role(v.role) &&
      typeof v.membershipIsActive === 'boolean' && typeof v.branchAssigned === 'boolean' && typeof v.withinSchedule === 'boolean' &&
      (v.licenseStatus === null || typeof v.licenseStatus === 'string') && optionalDate(v.licenseStartsAt) && optionalDate(v.licenseExpiresAt) && date(v.evaluatedAtUtc) &&
      (v.scheduleEndsAtUtc === undefined || optionalDate(v.scheduleEndsAtUtc)))
    const license = v.license == null ? undefined : parseLicense(v.license)
    assert((v.tradingName == null || typeof v.tradingName === 'string') && (v.nextScheduleStartsAtUtc === undefined || optionalDate(v.nextScheduleStartsAtUtc)))
    assert(v.branchName == null || value.code === 'access.schedule_denied' && branchId !== null && v.branchAssigned && typeof v.branchName === 'string')
    context = {
      userId: v.userId, tenantId, branchId, membershipId: v.membershipId, role: v.role,
      membershipIsActive: v.membershipIsActive, branchAssigned: v.branchAssigned, withinSchedule: v.withinSchedule,
      scheduleEndsAtUtc: v.scheduleEndsAtUtc as string | null | undefined,
      licenseStatus: v.licenseStatus as string | null, licenseStartsAt: v.licenseStartsAt as string | null,
      licenseExpiresAt: v.licenseExpiresAt as string | null, evaluatedAtUtc: v.evaluatedAtUtc as string,
      license, tradingName: v.tradingName as string | null | undefined, branchName: v.branchName as string | null | undefined,
      licenseDeadline: licenseDeadline(license, v.evaluatedAtUtc, startedAt),
      workSchedule: parseWorkSchedule(v.workSchedule), nextScheduleStartsAtUtc: v.nextScheduleStartsAtUtc as string | null | undefined,
      scheduleDeadline: observedDeadline(v.withinSchedule ? v.scheduleEndsAtUtc : v.nextScheduleStartsAtUtc, v.evaluatedAtUtc, startedAt),
    }
  }
  assert(!value.isAllowed || value.code === 'access.allowed' && context !== null && context.membershipIsActive)
  return { isAllowed: value.isAllowed, code: value.code, context }
}
export function createMediPosService(http: HttpClient): MediPosService {
  return {
    async session(signal) {
      try { return parseSession(await http.request('/auth/me', { signal })) }
      catch (error) { if (error instanceof ApiError && error.status === 401) return null; throw error }
    },
    login: signal => http.login(signal),
    async logout(signal) { await http.request('/auth/logout', { method: 'POST', signal }) },
    async tenants(after, signal) {
      const startedAt = performance.now()
      return parseTenants(await http.request('/api/me/tenants?limit=100' + (after ? `&afterTenantId=${encodeURIComponent(after)}` : ''), { signal }), startedAt)
    },
    async branches(tenantId, signal) {
      return parseBranches(await http.request(`/api/tenants/${encodeURIComponent(tenantId)}/branches?limit=100&offset=0`, { signal }), tenantId)
    },
    async access(tenantId, branchId, signal) {
      const startedAt = performance.now()
      return parseAccess(await http.request(`/api/tenants/${encodeURIComponent(tenantId)}/access${branchId ? '?branchId=' + encodeURIComponent(branchId) : ''}`, { signal }), tenantId, branchId, startedAt)
    },
  }
}
