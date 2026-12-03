import type { AccessContext, Session } from '../access'
import { posOfflineEnabled } from '../../shared/api/posOffline'
import { leaseValid, scopeKey } from './storage'
import type { OfflineLease } from './storage'

export type OfflineReadModule = 'productos' | 'inventario'
export type OfflineReadGrant = {
  scope: Pick<AccessContext, 'userId' | 'tenantId' | 'membershipId'> & { branchId: string }
  issuedAt: number
  expiresAt: number
}
export function offlineReadModule(path: string, search: string): OfflineReadModule | null {
  if (!posOfflineEnabled() || import.meta.env.VITE_PF1_OFFLINE_READ !== 'true' || search) return null
  const match = /^\/boticas\/[^/]+\/sucursales\/[^/]+\/(productos|inventario)\/?$/.exec(path)
  return match?.[1] as OfflineReadModule | undefined ?? null
}

export function offlineReadGrant(module: OfflineReadModule, context: AccessContext, session: Session): OfflineReadGrant | null {
  if (!context.branchId || context.userId !== session.userId || !context.membershipIsActive || !context.branchAssigned ||
    !context.withinSchedule || context.role !== 'owner' && (module !== 'inventario' || context.role !== 'pharmacist')) return null
  const issuedAt = Date.parse(context.evaluatedAtUtc)
  const deadlines = [session.expiresAtUtc, session.activityExpiresAtUtc, context.licenseExpiresAt, context.scheduleEndsAtUtc]
  const expiresAt = Math.min(issuedAt + 30 * 60_000, ...deadlines.filter((date): date is string => typeof date === 'string').map(date => Date.parse(date)))
  if (!Number.isFinite(issuedAt) || !Number.isFinite(expiresAt) || expiresAt <= issuedAt) return null
  return { scope: { userId: context.userId, tenantId: context.tenantId, branchId: context.branchId, membershipId: context.membershipId },
    issuedAt, expiresAt }
}

export function verifyOfflineRead(grant: OfflineReadGrant, lease: OfflineLease | null, revoked: string | null, now = Date.now()) {
  return Boolean(lease && !revoked && scopeKey(grant.scope) === scopeKey(lease) && leaseValid(lease, now) &&
    now >= grant.issuedAt - 1000 && now < grant.expiresAt)
}
