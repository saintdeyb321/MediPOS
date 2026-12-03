import { describe, expect, it, vi } from 'vitest'
import { offlineReadGrant, offlineReadModule, verifyOfflineRead } from './offlineReadPolicy'
import { lease } from './offline.test.support'
import { workspace } from '../../test/operations'

describe('offline reading grants', () => {
  it('only opens an explicitly allowed module under all flags and a clean route', () => {
    const path = workspace.base + '/productos'
    vi.stubEnv('VITE_MB03_POS_OFFLINE', 'true')
    vi.stubEnv('VITE_MB02_DIRECT_POSTING', 'true')
    try {
      expect(offlineReadModule(path, '')).toBeNull()
      vi.stubEnv('VITE_PF1_OFFLINE_READ', 'true')
      expect(offlineReadModule(path, '')).toBe('productos')
      expect(offlineReadModule(path, '?editar=1')).toBeNull()
      expect(offlineReadModule(workspace.base + '/reportes', '')).toBeNull()
    } finally { vi.unstubAllEnvs() }
  })

  it('honors identity, role, current lease, revocation, rollback of the clock and session expiry', () => {
    const saved = lease()
    const now = saved.preparedAt
    const session = { userId: saved.userId, expiresAtUtc: new Date(now + 50_000).toISOString() }
    const context = { ...workspace.access, ...saved, role: 'owner' as const, branchAssigned: true, withinSchedule: true,
      licenseExpiresAt: new Date(now + 80_000).toISOString(), evaluatedAtUtc: new Date(now).toISOString() }
    const grant = offlineReadGrant('productos', context, session)!
    expect(verifyOfflineRead(grant, saved, null, now)).toBe(true)
    expect(verifyOfflineRead(grant, { ...saved, branchId: 'different' }, null, now)).toBe(false)
    expect(verifyOfflineRead(grant, { ...saved, userId: 'different' }, null, now)).toBe(false)
    expect(verifyOfflineRead(grant, saved, 'revoked', now)).toBe(false)
    expect(verifyOfflineRead(grant, saved, null, now - 2000)).toBe(false)
    expect(verifyOfflineRead(grant, saved, null, now + 50_000)).toBe(false)
    expect(offlineReadGrant('productos', { ...context, role: 'pharmacist' }, session)).toBeNull()
    expect(offlineReadGrant('inventario', { ...context, role: 'pharmacist' }, session)).not.toBeNull()
    expect(offlineReadGrant('inventario', { ...context, role: 'cashier' }, session)).toBeNull()
    expect(offlineReadGrant('inventario', { ...context, membershipIsActive: false }, session)).toBeNull()
  })
})
