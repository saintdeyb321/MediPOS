import { useQuery } from '@tanstack/react-query'
import { useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { catalogApi } from './api'
import type { Category } from './api'
import type { TenantWorkspace } from '../access'

export const categoryDirectoryKey = (w: TenantWorkspace) => ['tenant', w.tenantId, 'catalog-categories', w.session.userId, w.access.membershipId] as const

export function useCategories() {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  return useQuery({ queryKey: [...categoryDirectoryKey(w), 'selection'], queryFn: async ({ signal }) => {
    if (!http) throw new ApiError(0, 'client.https_required')
    const result: Category[] = []
    for (let page = 0; page <= 10000; page += 100) {
      const rows = await catalogApi(http).categories(w, page, 100, signal, { search: '', includeInactive: true }); result.push(...rows)
      if (rows.length < 100) return result
    }
    throw new ApiError(0, 'catalog.category_page_limit')
  }, enabled: Boolean(http), retry: false, staleTime: 30_000 })
}
