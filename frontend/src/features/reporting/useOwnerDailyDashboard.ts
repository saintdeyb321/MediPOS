import { useQuery } from '@tanstack/react-query'
import { sessionAudience, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { reportsApi } from './api'
import { initialFilters } from './filters'

export function useOwnerDailyDashboard() {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const filters = { ...initialFilters(w.branchId ?? '', w.access.evaluatedAtUtc), kind: 'dashboard' as const, period: 'day' as const }
  const keys = [...sessionAudience(w.session)!, w.access.membershipId, filters.from]
  return useQuery({ queryKey: w.branchId ? scopedKey({ ...w, branchId: w.branchId }, 'home-dashboard', ...keys) : consolidatedKey(w, 'home-dashboard', ...keys),
    queryFn: ({ signal }) => { if (!http) throw new ApiError(0, 'client.https_required'); return reportsApi(http).read(w, filters, signal) },
    enabled: Boolean(http) && w.access.role === 'owner', retry: false, staleTime: 20_000, gcTime: 120_000 })
}
