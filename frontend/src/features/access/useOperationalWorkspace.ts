import { posOfflineEnabled } from '../../shared/api/posOffline'
import { useEffect } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useParams } from 'react-router'
import { useBranchDirectory, workspaceAccessKey } from './useAccessDirectories'
import { isUuid } from './contracts'
import { useRuntime, useSession } from './useSession'

export function useOperationalWorkspace() {
  const { tenantId = '', scope = 'sucursales', branchId: selection = '' } = useParams(); const { service } = useRuntime()
  const session = useSession()
  const global = scope === 'vista' && selection === 'global'
  const branchId = global ? null : selection
  const valid = isUuid(tenantId) && (global || scope === 'sucursales' && isUuid(branchId))
  const client = useQueryClient()
  useEffect(() => {
    const predicate = (query: { queryKey: readonly unknown[] }) => query.queryKey[0] === 'tenant' &&
      (query.queryKey[1] !== tenantId || isUuid(query.queryKey[2]) && query.queryKey[2] !== branchId)
    void client.cancelQueries({ predicate })
    client.removeQueries({ predicate: query => predicate(query) && query.queryKey[1] !== tenantId })
  }, [client, tenantId, branchId])
  // The server reauthorizes each operation. A view shares the admission of its actual scope.
  const access = useQuery({ queryKey: workspaceAccessKey(tenantId, branchId, session.data),
    queryFn: ({ signal }) => service.access(tenantId, branchId, signal), enabled: valid && Boolean(session.data),
    networkMode: posOfflineEnabled() ? 'always' : 'online', staleTime: 15_000, gcTime: 90_000,
    refetchOnWindowFocus: 'always', refetchOnReconnect: 'always', refetchInterval: 60_000 })
  const branches = useBranchDirectory(valid && access.data?.code !== 'access.license_denied' ? tenantId : '', session.data)
  return { tenantId, branchId, global, valid, branches, access, session }
}
