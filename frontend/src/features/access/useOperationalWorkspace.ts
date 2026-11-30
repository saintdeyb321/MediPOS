import { posOfflineEnabled } from '../../shared/api/posOffline'
import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useLocation, useParams } from 'react-router'
import { useBranchDirectory, useTenantDirectory } from './useAccessDirectories'
import { isUuid } from './contracts'
import { useRuntime, useSession } from './useSession'

export function useOperationalWorkspace() {
  const { tenantId = '', branchId = '' } = useParams(); const { service } = useRuntime()
  const { pathname } = useLocation(); const session = useSession()
  // Returning to a previously visited path must await that visit's own access response.
  const [visit, setVisit] = useState({ pathname, number: 0 })
  const visitNumber = visit.pathname === pathname ? visit.number : visit.number + 1
  if (visit.pathname !== pathname) setVisit({ pathname, number: visitNumber })
  const valid = isUuid(tenantId) && isUuid(branchId)
  const client = useQueryClient()
  useEffect(() => {
    const predicate = (query: { queryKey: readonly unknown[] }) => query.queryKey[0] === 'tenant' && isUuid(query.queryKey[2]) &&
      (query.queryKey[1] !== tenantId || query.queryKey[2] !== branchId)
    void client.cancelQueries({ predicate })
    client.removeQueries({ predicate })
  }, [client, tenantId, branchId])
  const tenants = useTenantDirectory(session.data)
  const branches = useBranchDirectory(valid ? tenantId : '', session.data)
  // Recheck on every route, remount, focus and at least once per minute. This is presentation only;
  // every later business request still requires the backend's own authorization.
  const access = useQuery({ queryKey: ['tenant', tenantId, branchId, 'access', session.data?.userId, session.data?.expiresAtUtc, pathname, visitNumber], queryFn: ({ signal }) => service.access(tenantId, branchId, signal), enabled: valid && Boolean(session.data), networkMode: posOfflineEnabled() ? 'always' : 'online', staleTime: 0, gcTime: 0, refetchOnReconnect: 'always', refetchOnMount: 'always', refetchInterval: 60_000 })
  return { tenantId, branchId, valid, tenants, branches, access, session }
}
