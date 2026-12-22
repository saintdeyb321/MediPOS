import { postDocument, postedDocument, recoverOperation } from '../../shared/api/operations'
import type { OperationIntention } from '../../shared/api/operations'
import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, branchPath, dateOnly, decimal, nullable, object, requireScope, text, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope, TenantScope } from '../../shared/api/contracts'
import type { PurchaseDistributionAllocation } from '../purchasing'
import type { JsonNumber } from '../../shared/api/exactJson'

// Backend: Inventory/InventoryDirectoryQueries.cs, ProductStockDetails.
const optionalName = (value: unknown) => value === undefined ? undefined : nullable(text)(value)
export interface ProductStock { businessProductId: string; productName?: string | null; quantityAvailableBase: JsonNumber; physicalQuantityBase?: JsonNumber | null }
const stock = array(object<ProductStock>({ businessProductId: uuid, productName: optionalName, quantityAvailableBase: decimal,
  physicalQuantityBase: value => value === undefined ? undefined : nullable(decimal)(value) }))
export interface LotStock { inventoryLotId: string; businessProductId: string; productName?: string | null; batchNumber: string | null; expirationDate: string | null;
  quantityAvailableBase: JsonNumber; reservedQuantityBase?: JsonNumber; sellableQuantityBase?: JsonNumber; internalLotCode?: string | null; isExpired?: boolean }
export interface ExpiringLot { inventoryLotId: string; branchId: string; businessProductId: string; productName: string; quantityAvailableBase: JsonNumber; expirationDate: string; costValue: JsonNumber | null; potentialSaleValue: JsonNumber }
export interface OpeningRow { productCode: string; quantityBase: JsonNumber; unitCostBase: JsonNumber; batchNumber: string | null; expirationDate: string | null }
export interface ReviewedOpeningRow { productCode: string; productUnitId: string; expectedProductVersion: number; quantity: JsonNumber; unitCost: JsonNumber; batchNumber: string | null; expirationDate: string | null }
const openingRow = object<OpeningRow>({ productCode: text, quantityBase: decimal, unitCostBase: decimal, batchNumber: nullable(text), expirationDate: nullable(dateOnly) })
export interface Adjustment { inventoryLotId: string; stockMovementId: string; before: JsonNumber; after: JsonNumber }
export interface StockThreshold { id: string; tenantId: string; branchId: string; businessProductId: string; minimumStockBase: JsonNumber; updatedAt: string; updatedByActorId: string }
const lots = array(object<LotStock>({ inventoryLotId: uuid, businessProductId: uuid, productName: optionalName, batchNumber: nullable(text), expirationDate: nullable(dateOnly), quantityAvailableBase: decimal,
  reservedQuantityBase: value => value === undefined ? undefined : decimal(value), sellableQuantityBase: value => value === undefined ? undefined : decimal(value),
  internalLotCode: optionalName, isExpired: value => value === undefined ? undefined : boolean(value) }))
const expiring = array(object<ExpiringLot>({ inventoryLotId: uuid, branchId: uuid, businessProductId: uuid, productName: text, quantityAvailableBase: decimal, expirationDate: dateOnly, costValue: nullable(decimal), potentialSaleValue: decimal }))
const adjustment = object<Adjustment>({ inventoryLotId: uuid, stockMovementId: uuid, before: decimal, after: decimal })
const threshold = object<StockThreshold>({ id: uuid, tenantId: uuid, branchId: uuid, businessProductId: uuid, minimumStockBase: decimal, updatedAt: utc, updatedByActorId: uuid })
const movement = object({ id: uuid, branchId: uuid, branchName: text, businessProductId: uuid, productName: text, kind: text,
  quantityDeltaBase: decimal, occurredAt: utc })
const openingSummary = object({ id: uuid, branchId: uuid, reference: text, createdAt: utc })
const openingDetails = object({ document: openingSummary, lines: array(object({ id: uuid, productName: text, quantityBase: decimal,
  unitCostBase: decimal, batchNumber: nullable(text), expirationDate: nullable(dateOnly) })) })
export function inventoryApi(http: HttpClient) {
  async function read<T>(scope: BranchScope, resource: string, decode: (data: unknown) => T, productId: string | undefined, offset: number, limit: number, signal?: AbortSignal) {
    if (!Number.isInteger(offset) || offset < 0 || offset > 10000 || !Number.isInteger(limit) || limit < 1 || limit > 100) throw new RangeError('Invalid paging')
    const query = new URLSearchParams({ offset: String(offset), limit: String(limit) })
    if (productId !== undefined) query.set('productId', uuid(productId))
    return decode(await http.request(`${branchPath(scope)}/inventory/${resource}?${query}`, { signal, exactNumbers: true }))
  }
  async function write<T>(path: string, method: 'POST' | 'PUT', body: unknown, decode: (data: unknown) => T, signal?: AbortSignal, intention?: OperationIntention) {
    const data = await http.request(path, { method, body, signal, exactNumbers: true, intention })
    try { return decode(data) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  const openings = (scope: BranchScope) => branchPath(scope) + '/inventory/openings'
  return {
    async openings(scope: BranchScope, offset: number, signal?: AbortSignal) {
      const rows = array(openingSummary)(await http.request(`${openings(scope)}?offset=${offset}&limit=20`, { signal }))
      if (rows.length > 20 || rows.some(row => row.branchId !== scope.branchId)) throw new ApiError(0, 'client.unexpected_response')
      return rows
    },
    async opening(scope: BranchScope, id: string, signal?: AbortSignal) {
      const result = openingDetails(await http.request(`${openings(scope)}/${uuid(id)}`, { signal, exactNumbers: true }))
      if (result.document.id !== id || result.document.branchId !== scope.branchId || result.lines.length > 200)
        throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async movements(scope: TenantScope, branchId: string | null, offset: number, signal?: AbortSignal, productId?: string) {
      const query = new URLSearchParams({ offset: String(offset), limit: '20' })
      if (branchId) query.set('branchId', uuid(branchId))
      if (productId) query.set('productId', uuid(productId))
      const rows = array(movement)(await http.request(`/api/tenants/${uuid(scope.tenantId)}/inventory/movements?${query}`, { signal, exactNumbers: true }))
      if (rows.length > 20 || rows.some(row => branchId && row.branchId !== branchId || productId && row.businessProductId !== productId)) throw new ApiError(0, 'client.unexpected_response')
      return rows
    },
    async openingTemplate(scope: BranchScope, signal: AbortSignal) {
      const data = await http.request(openings(scope) + '/template', { responseType: 'blob', signal })
      if (!(data instanceof Blob)) throw new ApiError(0, 'client.unexpected_response')
      return data
    },
    async previewOpening(scope: BranchScope, file: Blob, signal: AbortSignal) {
      return array(openingRow)(await http.request(openings(scope) + '/preview', { method: 'POST', xlsxBody: file, exactNumbers: true, signal }))
    },
    receiveOpening: (scope: BranchScope, reference: string, rows: OpeningRow[], id: string, signal: AbortSignal) =>
      postDocument(http, scope, '/inventory/openings', { reference, rows }, id, signal),
    receiveReviewedOpening: (scope: BranchScope, reference: string, rows: ReviewedOpeningRow[], id: string, signal: AbortSignal,
      distribution?: PurchaseDistributionAllocation[], dispatchNow?: boolean) =>
      postDocument(http, scope, '/inventory/openings/reviewed', { reference, rows,
        ...(distribution?.length ? { distribution } : {}), ...(dispatchNow ? { dispatchNow } : {}) }, id, signal),
    async recoverOpening(scope: BranchScope, id: string, signal: AbortSignal) {
      return postedDocument(await recoverOperation(http, scope, id, 'inventory-opening-v1', signal))
    },
    async recover(scope: BranchScope, id: string, kind: 'adjustment' | 'minimum', signal?: AbortSignal) {
      const data = await recoverOperation(http, scope, id, kind, signal)
      if (kind === 'adjustment') return adjustment(data)
      const result = threshold(data); requireScope(result, scope); return result
    },
    stock: (scope: BranchScope, productId: string | undefined, offset = 0, limit = 50, signal?: AbortSignal) => read(scope, 'stock', stock, productId, offset, limit, signal),
    lots: (scope: BranchScope, productId: string | undefined, offset = 0, limit = 20, signal?: AbortSignal) => read(scope, 'lots', lots, productId, offset, limit, signal),
    async expiring(scope: BranchScope, productId: string | undefined, offset = 0, limit = 20, signal?: AbortSignal) {
      const result = await read(scope, 'expiring-lots', expiring, productId, offset, limit, signal)
      result.forEach(row => requireScope({ tenantId: scope.tenantId, branchId: row.branchId }, scope)); return result
    },
    adjust: (scope: BranchScope, lotId: string, quantityDeltaBase: JsonNumber, reason: string, signal?: AbortSignal, intention?: OperationIntention) =>
      write(`/api/tenants/${uuid(scope.tenantId)}/inventory/lots/${uuid(lotId)}/adjustments`, 'POST', { quantityDeltaBase, reason }, data => {
        const result = adjustment(data)
        if (result.inventoryLotId.toLowerCase() !== lotId.toLowerCase()) throw new ApiError(0, 'client.unexpected_response')
        return result
      }, signal, intention),
    minimum: (scope: BranchScope, productId: string, minimumStockBase: JsonNumber, signal?: AbortSignal, intention?: OperationIntention) =>
      write(`${branchPath(scope)}/products/${uuid(productId)}/stock-threshold`, 'PUT', { minimumStockBase }, data => {
        const result = threshold(data); requireScope(result, scope)
        if (result.businessProductId.toLowerCase() !== productId.toLowerCase()) throw new ApiError(0, 'client.unexpected_response')
        return result
      }, signal, intention),
  }
}
