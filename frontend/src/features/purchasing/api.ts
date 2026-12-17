import { postDocument, postedDocument, recoverOperation } from '../../shared/api/operations'
import type { OperationIntention } from '../../shared/api/operations'
import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, branchPath, dateOnly, decimal, nullable, object, oneOf, text, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope, TenantScope } from '../../shared/api/contracts'
import type { JsonNumber } from '../../shared/api/exactJson'

// PurchasingEndpoints + PurchaseDirectoryQueries + ReplacePurchaseLinesHandler.
export interface Supplier { id: string; name: string; ruc: string | null; contact: string | null; isActive: boolean; createdAt: string }
export interface SupplierInput { name: string; ruc: string | null; contact: string | null }
export interface Purchase { id: string; branchId: string; supplierId: string | null; documentReference: string | null; status: 'draft' | 'confirmed'; createdAt: string; confirmedAt: string | null; createdByActorId: string; confirmedByActorId: string | null }
export interface PurchaseLineInput { businessProductId: string; productUnitId: string; quantity: JsonNumber; unitCost: JsonNumber; batchNumber: string | null; expirationDate: string | null }
export interface PurchaseLine { id: string; businessProductId: string; quantity: JsonNumber; unitNameSnapshot: string; conversionToBaseSnapshot: JsonNumber; baseQuantity: JsonNumber; unitCost: JsonNumber; batchNumber: string | null; expirationDate: string | null }
export interface PurchaseView { purchase: Purchase; lines: PurchaseLine[]; revision: string; fromSupplierInvoice?: boolean }
const supplier = object<Supplier>({ id: uuid, name: text, ruc: nullable(text), contact: nullable(text), isActive: boolean, createdAt: utc })
const purchase = object<Purchase>({ id: uuid, branchId: uuid, supplierId: nullable(uuid), documentReference: nullable(text), status: oneOf('draft', 'confirmed'), createdAt: utc, confirmedAt: nullable(utc), createdByActorId: uuid, confirmedByActorId: nullable(uuid) })
const line = object<PurchaseLine>({ id: uuid, businessProductId: uuid, quantity: decimal, unitNameSnapshot: text, conversionToBaseSnapshot: decimal, baseQuantity: decimal, unitCost: decimal, batchNumber: nullable(text), expirationDate: nullable(dateOnly) })
export function purchasePage(offset: number, limit: number) {
  if (!Number.isInteger(offset) || offset < 0 || offset > 10000 || !Number.isInteger(limit) || limit < 1 || limit > 100) throw new RangeError('Invalid page')
  return new URLSearchParams({ offset: String(offset), limit: String(limit) })
}
function scoped(data: unknown, scope: BranchScope, id?: string) {
  const result = purchase(data)
  if (result.branchId.toLowerCase() !== uuid(scope.branchId).toLowerCase() || id && result.id.toLowerCase() !== uuid(id).toLowerCase()) throw new ApiError(0, 'client.unexpected_response')
  return result
}
async function write<T>(http: HttpClient, path: string, method: 'POST' | 'PUT', body: unknown, decode: (data: unknown) => T, signal?: AbortSignal, intention?: OperationIntention) {
  const data = await http.request(path, { method, body, signal, exactNumbers: true, intention })
  try { return decode(data) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
}
export function purchasingApi(http: HttpClient) {
  const root = (scope: TenantScope) => `/api/tenants/${uuid(scope.tenantId)}`
  return {
    async history(scope: TenantScope, branchId: string | null, offset: number, signal?: AbortSignal, search = '') {
      const query = purchasePage(offset, 20)
      if (search) query.set('q', search)
      if (branchId) query.set('branchId', uuid(branchId))
      const rows = array(purchase)(await http.request(`${root(scope)}/purchases/history?${query}`, { signal, exactNumbers: true }))
      if (rows.length > 20 || branchId && rows.some(row => row.branchId !== branchId)) throw new ApiError(0, 'client.unexpected_response')
      return rows
    },
    receive: (scope: BranchScope, supplierId: string | null, documentReference: string | null, lines: { line: PurchaseLineInput; expectedProductVersion: number }[], id: string, signal: AbortSignal) =>
      postDocument(http, scope, '/purchase-receipts', { supplierId, documentReference, lines }, id, signal),
    async recoverReceipt(scope: BranchScope, id: string, signal: AbortSignal) {
      return postedDocument(await recoverOperation(http, scope, id, 'purchase-receipt-v1', signal))
    },
    async recoverSupplier(scope: BranchScope, id: string, signal?: AbortSignal) { return supplier(await recoverOperation(http, scope, id, 'supplier', signal)) },
    async recoverCreation(scope: BranchScope, id: string, signal?: AbortSignal) { return scoped(await recoverOperation(http, scope, id, 'purchase-draft', signal), scope) },
    async suppliers(scope: BranchScope, offset = 0, limit = 20, signal?: AbortSignal, search = '') {
      const query = purchasePage(offset, limit)
      if (search) query.set('q', search)
      return array(supplier)(await http.request(`${branchPath(scope)}/suppliers?${query}`, { signal, exactNumbers: true }))
    },
    async ownerSuppliers(scope: TenantScope, offset = 0, limit = 20, signal?: AbortSignal, search = '') {
      const query = purchasePage(offset, limit)
      if (search) query.set('q', search)
      return array(supplier)(await http.request(`${root(scope)}/suppliers?${query}`, { signal, exactNumbers: true }))
    },
    createSupplier: (scope: BranchScope, input: SupplierInput, signal?: AbortSignal, intention?: OperationIntention) => write(http, root(scope) + '/suppliers', 'POST', input, supplier, signal, intention),
    create: (scope: BranchScope, supplierId: string | null, documentReference: string | null, signal: AbortSignal, intention: OperationIntention) =>
      write(http, branchPath(scope) + '/purchases', 'POST', { supplierId: supplierId === null ? null : uuid(supplierId), documentReference }, data => scoped(data, scope), signal, intention),
    async read(scope: BranchScope, id: string, signal?: AbortSignal): Promise<PurchaseView> {
      const result = object({ purchase, lines: array(line), revision: text, fromSupplierInvoice: value => value === undefined ? false : boolean(value) })(await http.request(`${branchPath(scope)}/purchases/${uuid(id)}`, { signal, exactNumbers: true }))
      scoped(result.purchase, scope, id); return result
    },
    lines: (scope: BranchScope, id: string, lines: PurchaseLineInput[], expectedRevision: string, signal?: AbortSignal) =>
      write(http, `${root(scope)}/purchases/${uuid(id)}/lines`, 'PUT', { lines, expectedRevision }, array(line), signal),
    confirm: (scope: BranchScope, id: string, expectedRevision: string, signal?: AbortSignal) =>
      write(http, `${root(scope)}/purchases/${uuid(id)}/confirm`, 'POST', { expectedRevision }, data => {
        const result = scoped(data, scope, id)
        if (result.status !== 'confirmed' || !result.confirmedAt || !result.confirmedByActorId) throw new ApiError(0, 'client.unexpected_response')
        return result
      }, signal),
    async search(scope: BranchScope, reference: string, offset = 0, limit = 20, signal?: AbortSignal) {
      const query = purchasePage(offset, limit); query.set('reference', reference)
      return array(purchase)(await http.request(`${branchPath(scope)}/purchases/search?${query}`, { signal, exactNumbers: true })).map(row => scoped(row, scope))
    },
  }
}
