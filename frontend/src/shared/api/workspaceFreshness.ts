import type { QueryClient } from '@tanstack/react-query'

export function invalidateWorkspaceReads(client: QueryClient, tenantId: string, branches: readonly string[], resources: readonly string[]) {
  const affected = new Set(resources)
  if (affected.has('stock-availability')) affected.add('stock-movements')
  return client.invalidateQueries({
    predicate: query => {
      const [kind, tenant, scope, resource] = query.queryKey
      return kind === 'tenant' && tenant === tenantId &&
        (scope === 'consolidated' || typeof scope === 'string' && branches.includes(scope)) &&
        affected.has(String(resource))
    },
  })
}

export function invalidateTenantResources(client: QueryClient, tenantId: string, resources: readonly string[]) {
  return client.invalidateQueries({ predicate: ({ queryKey: [kind, tenant, , resource] }) =>
    kind === 'tenant' && tenant === tenantId && resources.includes(String(resource)) })
}
