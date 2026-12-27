import { useInfiniteQuery, useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import type { Branch, OperationalAccess, Session } from './contracts'
import { isUuid, openLicense, sessionAudience } from './contracts'
import { useRuntime } from './useSession'
import { ApiError } from '../../shared/api/http'

export function useTenantDirectory(session: Session | null | undefined, chooser = false) {
  const { service } = useRuntime()
  return useInfiniteQuery({
    queryKey: ['tenants', ...sessionAudience(session) ?? []],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => service.tenants(pageParam, signal),
    getNextPageParam: page => page.nextAfterTenantId ?? undefined,
    enabled: Boolean(session), staleTime: 30_000, refetchOnMount: chooser ? 'always' : true,
    refetchOnReconnect: 'always', refetchInterval: chooser ? 60_000 : false,
  })
}

export function useAlternativeTenant(session: Session | null | undefined, currentTenant: string) {
  const directory = useTenantDirectory(session)
  const eligible = directory.data?.pages.flatMap(page => page.items).filter(tenant =>
    tenant.tenantId !== currentTenant && openLicense(tenant.license)) ?? []
  const deadline = Math.min(...eligible.map(tenant => tenant.licenseDeadline ?? Infinity))
  const expired = useLicenseBoundary(Number.isFinite(deadline) ? deadline : undefined, directory.refetch)
  const ready = Boolean(session) && directory.isSuccess && !directory.isFetching && !expired
  const available = ready && eligible.length > 0
  const fetchNext = ready && !available && directory.hasNextPage
  const { fetchNextPage } = directory
  useEffect(() => {
    if (fetchNext) void fetchNextPage({ cancelRefetch: false })
  }, [fetchNext, fetchNextPage])
  return available
}

// The delay is anchored to the server's evaluation and the start of its request.
// A reached boundary starts a verification and never extends a grant from local time.
export function useLicenseBoundary(deadline: number | undefined, recheck: () => unknown) {
  const [reached, setReached] = useState<number>()
  useEffect(() => {
    if (deadline === undefined) return
    const boundary = deadline
    let timer: number
    function check() {
      const remaining = boundary - performance.now()
      if (remaining > 0) timer = window.setTimeout(check, Math.min(Math.ceil(remaining), 2_147_483_647))
      else { setReached(boundary); void recheck() }
    }
    check()
    return () => clearTimeout(timer)
  }, [deadline, recheck])
  return deadline !== undefined && reached === deadline
}

export function branchDirectoryKey(tenantId: string, session: Session | null | undefined) {
  return ['tenant', tenantId, 'branches', ...sessionAudience(session) ?? []] as const
}

export function useBranchDirectory(tenantId: string, session: Session | null | undefined, freshOnEntry = false) {
  const { service } = useRuntime()
  return useQuery<Branch[]>({
    queryKey: branchDirectoryKey(tenantId, session),
    queryFn: ({ signal }) => service.branches(tenantId, signal),
    enabled: Boolean(session) && isUuid(tenantId), staleTime: 30_000,
    refetchOnMount: freshOnEntry ? 'always' : true, refetchOnReconnect: 'always',
    refetchInterval: freshOnEntry ? query => query.state.error instanceof ApiError && query.state.error.code === 'access.license_denied' ? 60_000 : false : false,
  })
}

export function useTenantAccess(tenantId: string, session: Session | null | undefined, enabled = true) {
  const { service } = useRuntime()
  return useQuery({
    queryKey: workspaceAccessKey(tenantId, null, session),
    queryFn: ({ signal }) => service.access(tenantId, null, signal),
    enabled: Boolean(session) && isUuid(tenantId) && enabled,
    staleTime: 15_000, gcTime: 90_000, refetchInterval: 60_000, refetchOnWindowFocus: 'always', refetchOnReconnect: 'always',
  })
}

export function workspaceAccessKey(tenantId: string, branchId: string | null, session: Session | null | undefined) {
  return ['tenant', tenantId, branchId ?? 'tenant-access', 'access', ...sessionAudience(session) ?? []] as const
}

export function verifiedAccess(result: OperationalAccess | undefined, session: Session | null | undefined, tenantId: string, branchId: string | null) {
  const context = result?.context
  if (context?.userId === session?.userId && context && context.tenantId === tenantId &&
    context.branchId === branchId && context.membershipIsActive) return context
  return null
}
