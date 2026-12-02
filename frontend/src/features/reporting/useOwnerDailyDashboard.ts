import { useQuery } from '@tanstack/react-query'
import { useRuntime, useWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { scopedKey } from '../../shared/api/contracts'
import { reportsApi } from './api'
import { initialFilters } from './filters'

export function useOwnerDailyDashboard() {
  const w = useWorkspace()
  const { http } = useRuntime()
  const filters = { ...initialFilters(w.branchId, w.access.evaluatedAtUtc), kind: 'dashboard' as const, period: 'day' as const }
  return useQuery({ queryKey: scopedKey(w, 'home-dashboard', w.session.userId, w.session.expiresAtUtc, w.access.membershipId, 'day', filters.from), queryFn: ({ signal }) => { if (!http) throw new ApiError(0, 'client.https_required'); return reportsApi(http).read(w, filters, signal) }, enabled: Boolean(http) && w.access.role === 'owner', retry: false, staleTime: 0, refetchOnWindowFocus: query => query.state.status === 'success' })
}
