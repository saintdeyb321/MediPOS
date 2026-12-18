import { useQuery } from '@tanstack/react-query'
import { sessionAudience, useRuntime, useTenantWorkspace } from '../access'
import type { TenantWorkspace } from '../access'
import { scopedKey, tenantKey } from '../../shared/api/contracts'
import { purchasingApi } from './api'

export function suppliersKey(w: TenantWorkspace) {
  const audience = [...sessionAudience(w.session)!, w.access.membershipId]
  return w.access.role !== 'owner' && w.branchId ? scopedKey({ tenantId: w.tenantId, branchId: w.branchId }, 'suppliers', ...audience)
    : tenantKey(w, 'suppliers', ...audience)
}

export function useSuppliers(offset: number, enabled = true, search = '', includeInactive = false) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const owner = w.access.role === 'owner'
  return useQuery({
    queryKey: [...suppliersKey(w), offset, search, includeInactive],
    queryFn: ({ signal }) => owner ? purchasingApi(http!).ownerSuppliers(w, offset, 20, signal, search, includeInactive)
      : purchasingApi(http!).suppliers({ tenantId: w.tenantId, branchId: w.branchId! }, offset, 20, signal, search),
    enabled: Boolean(http && enabled && (owner || w.branchId)), staleTime: 40_000, gcTime: 180_000,
  })
}
