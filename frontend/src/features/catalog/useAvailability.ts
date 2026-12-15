import { useQuery } from '@tanstack/react-query'
import { sessionAudience, useRuntime, useTenantWorkspace } from '../access'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { readAvailability } from '../../shared/api/availability'

export function useAvailability(selection: { ids?: readonly string[]; q?: string; offset?: number; limit?: number; activeOnly?: boolean },
  breakdown = false, enabled = true) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const branchId = breakdown ? null : w.branchId
  const parameters = [...sessionAudience(w.session)!, w.access.membershipId, selection]
  return useQuery({
    queryKey: branchId ? scopedKey({ tenantId: w.tenantId, branchId }, 'stock-availability', ...parameters)
      : consolidatedKey(w, 'stock-availability', ...parameters),
    queryFn: ({ signal }) => readAvailability(http!, w, branchId, selection, signal),
    enabled: Boolean(http && enabled && w.viewReady !== false && (!selection.ids || selection.ids.length)),
    staleTime: 25_000, gcTime: 120_000, refetchOnReconnect: 'always',
  })
}
