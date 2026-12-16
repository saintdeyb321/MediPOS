import { useEffect, useMemo, useState } from 'react'
import type { ReactNode } from 'react'
import { QueryClient, QueryClientProvider, useQueryClient } from '@tanstack/react-query'
import type { Session } from '../../features/access'
import { AuthContext, RuntimeContext, sessionAudience } from '../../features/access'
import type { Runtime } from '../../features/access'
import { subscribeToGlobalCatalog } from '../../shared/api/globalCatalogFreshness'
import { ToastProvider } from '../../shared/ui/ToastProvider'
function SessionBoundary({ runtime, children }: { runtime: Runtime; children: ReactNode }) {
  const queryClient = useQueryClient()
  const [expired, setExpired] = useState(runtime.initiallyExpired ?? false)
  useEffect(() => {
    const identity = (session: Session | null | undefined) => sessionAudience(session)?.join('/') ?? null
    let audience = identity(queryClient.getQueryData<Session | null>(['session']))
    return queryClient.getQueryCache().subscribe(event => {
      if (event.type !== 'updated' || event.query.queryKey[0] !== 'session' || event.action.type !== 'success') return
      const next = identity(event.query.state.data as Session | null | undefined)
      if (audience && audience !== next) {
        const predicate = (query: { queryKey: readonly unknown[] }) => query.queryKey[0] !== 'session'
        void queryClient.cancelQueries({ predicate })
        queryClient.removeQueries({ predicate })
      }
      audience = next
    })
  }, [queryClient])
  useEffect(() => runtime.http?.subscribeUnauthorized(() => {
    if (queryClient.getQueryData<Session | null>(['session'])) {
      void queryClient.cancelQueries()
      // Keep the session query's observer attached while invalidating its value.
      // Removing and recreating that query can leave a mounted route observing old data.
      queryClient.removeQueries({ predicate: query => query.queryKey[0] !== 'session' })
      queryClient.setQueryData(['session'], null)
      setExpired(true)
    }
  }), [queryClient, runtime.http])
  useEffect(() => {
    const http = runtime.http
    if (!http) return
    const controller = new AbortController()
    let lastSignalAt = -Infinity
    let lastSessionKey = ''
    const signalActivity = (event: Event) => {
      if (!event.isTrusted || document.visibilityState !== 'visible') return
      const session = queryClient.getQueryData<Session | null>(['session'])
      if (!session?.activityExpiresAtUtc) return
      let activityPath = '/auth/activity'
      if (session.commercialOwnerActivity) {
        const match = /^\/boticas\/([^/]+)\/(?:configuracion$|sucursales\/([^/]+)|vista\/global(?:\/|$))/.exec(window.location.pathname)
        if (!match?.[1]) return
        const scope = new URLSearchParams({ tenantId: match[1] })
        if (match[2]) scope.set('branchId', match[2])
        activityPath += '?' + scope
      }
      const sessionKey = sessionAudience(session)?.join('/') + activityPath
      const now = performance.now()
      if (sessionKey === lastSessionKey && now - lastSignalAt < 60_000) return
      lastSessionKey = sessionKey
      lastSignalAt = now
      void http.request(activityPath, { method: 'POST', signal: controller.signal }).catch(() => {})
    }
    window.addEventListener('pointerdown', signalActivity, { passive: true })
    window.addEventListener('keydown', signalActivity)
    return () => {
      controller.abort()
      window.removeEventListener('pointerdown', signalActivity)
      window.removeEventListener('keydown', signalActivity)
    }
  }, [queryClient, runtime.http])
  return <AuthContext.Provider value={{ expired, reset: () => setExpired(false) }}>{children}</AuthContext.Provider>
}
export function RuntimeProvider({ runtime, children }: { runtime: Runtime; children: ReactNode }) {
  const client = useMemo(() => new QueryClient({ defaultOptions: {
    queries: { retry: false, gcTime: 60_000, refetchOnWindowFocus: true }, mutations: { retry: false },
  } }), [])
  useEffect(() => () => { void client.cancelQueries(); client.clear() }, [client])
  useEffect(() => subscribeToGlobalCatalog(client), [client])
  return <RuntimeContext.Provider value={runtime}><QueryClientProvider client={client}>
    <SessionBoundary runtime={runtime}><ToastProvider>{children}</ToastProvider></SessionBoundary>
  </QueryClientProvider></RuntimeContext.Provider>
}
