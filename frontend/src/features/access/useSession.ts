import { posOfflineEnabled } from '../../shared/api/posOffline'
import { useContext } from 'react'
import { useQuery } from '@tanstack/react-query'
import { AuthContext, RuntimeContext, TenantWorkspaceContext, WorkspaceContext } from './contexts'
export function useRuntime() {
  const value = useContext(RuntimeContext)
  if (!value) throw new Error('Runtime provider missing')
  return value
}
export function useWorkspace() {
  const value = useContext(WorkspaceContext)
  if (!value) throw new Error('Workspace provider missing')
  return value
}
export function useTenantWorkspace() {
  const tenant = useContext(TenantWorkspaceContext)
  const branch = useContext(WorkspaceContext)
  const value = tenant ?? branch
  if (!value) throw new Error('Tenant workspace provider missing')
  return value
}
export const useAuthState = () => useContext(AuthContext)
export function useSession() {
  const { service } = useRuntime()
  const { expired } = useAuthState()
  return useQuery({ queryKey: ['session'], queryFn: ({ signal }) => service.session(signal), enabled: !expired, networkMode: posOfflineEnabled() ? 'always' : 'online', staleTime: 0, refetchOnMount: false, refetchOnReconnect: 'always', refetchInterval: 60_000 })
}
