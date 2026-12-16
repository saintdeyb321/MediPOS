import { array, decimal, nullable, object, oneOf, text, uuid } from './contracts'
import type { TenantScope } from './contracts'
import { ApiError, HttpClient } from './http'
import { compare, zero } from './decimal'

const quantities = { physicalStockBase: decimal, sellableStockBase: decimal }
const branch = object({ branchId: uuid, branchName: text, ...quantities })
const product = object({ businessProductId: uuid, productName: text, internalCode: text, ...quantities, branches: array(branch),
  retailPrice: value => value == null ? null : decimal(value), productType: value => value == null ? null : oneOf('retail', 'medicine')(value) })
const availability = object({ tenantId: uuid, branchId: nullable(uuid), products: array(product) })
export type ProductAvailability = ReturnType<typeof product>

export async function readAvailability(http: HttpClient, scope: TenantScope, branchId: string | null,
  selection: { ids?: readonly string[]; q?: string; offset?: number; limit?: number; activeOnly?: boolean }, signal?: AbortSignal) {
  const limit = selection.limit ?? 50
  const params = new URLSearchParams({ limit: String(limit), offset: String(selection.offset ?? 0) })
  if (branchId) params.set('branchId', uuid(branchId))
  if (selection.ids?.length) params.set('productIds', selection.ids.map(uuid).join(','))
  if (selection.q) params.set('q', selection.q)
  if (selection.activeOnly) params.set('activeOnly', 'true')
  const data = availability(await http.request(`/api/tenants/${uuid(scope.tenantId)}/inventory/availability?${params}`, { signal, exactNumbers: true }))
  function valid(row: Pick<ProductAvailability, keyof typeof quantities>) {
    return compare(row.sellableStockBase, zero) >= 0 && compare(row.physicalStockBase, row.sellableStockBase) >= 0
  }
  if (data.tenantId !== scope.tenantId || data.branchId !== branchId || data.products.length > limit ||
    new Set(data.products.map(row => row.businessProductId)).size !== data.products.length ||
    data.products.some(row => !valid(row) || selection.ids && !selection.ids.includes(row.businessProductId) || !row.branches.length ||
      new Set(row.branches.map(item => item.branchId)).size !== row.branches.length ||
      row.branches.some(item => !valid(item) || branchId && item.branchId !== branchId)))
    throw new ApiError(0, 'client.unexpected_response')
  return data.products
}
