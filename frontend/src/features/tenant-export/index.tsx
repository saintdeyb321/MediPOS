import { useQuery } from '@tanstack/react-query'
import { useRuntime, useWorkspace } from '../access'
import { scopedKey } from '../../shared/api/contracts'
import { readExportCapability } from './api'
import { TenantExportPanel } from './TenantExportPanel'

export function OwnerExportSection() {
  const w = useWorkspace()
  const { http } = useRuntime()
  const capability = useQuery({
    queryKey: scopedKey(w, 'export-capability', w.session.userId, w.access.membershipId, w.session.expiresAtUtc),
    queryFn: ({ signal }) => readExportCapability(http!, w, signal),
    enabled: Boolean(http && w.access.role === 'owner' && w.access.membershipIsActive),
    staleTime: 0, retry: false,
  })
  return capability.isSuccess && capability.isFetchedAfterMount
    ? <TenantExportPanel capability={capability.data} /> : null
}
