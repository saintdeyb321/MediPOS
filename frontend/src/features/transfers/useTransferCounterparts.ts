import { skipToken, useQuery } from '@tanstack/react-query'
import { useRuntime, useTenantWorkspace } from '../access'
import { scopedKey, tenantKey } from '../../shared/api/contracts'
import { transfersApi } from './api'

export function useTransferCounterparts(enabled: boolean) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const scope = w.branchId ? { tenantId: w.tenantId, branchId: w.branchId } : null
  const audience = [w.session.userId, w.access.membershipId]
  return useQuery({
    queryKey: scope ? scopedKey(scope, 'transfer-counterparts', ...audience) : tenantKey(w, 'transfer-counterparts-disabled', ...audience),
    queryFn: http && scope && enabled ? ({ signal }) => transfersApi(http).counterparts(scope, signal) : skipToken,
    retry: false,
  })
}
