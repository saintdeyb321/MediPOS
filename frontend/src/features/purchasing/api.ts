import { postDocument, postedDocument, recoverCatalogOperation, recoverOperation } from '../../shared/api/operations'
import type { OperationIntention } from '../../shared/api/operations'
import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, branchPath, dateOnly, decimal, nullable, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import { decodeProductDetail } from '../catalog'
import type { BranchScope, TenantScope } from '../../shared/api/contracts'
import type { JsonNumber } from '../../shared/api/exactJson'

// PurchasingEndpoints + PurchaseDirectoryQueries + ReplacePurchaseLinesHandler.
export interface Supplier { id: string; name: string; ruc: string | null; contact: string | null; isActive: boolean; createdAt: string; revision?: number }
export interface SupplierInput { name: string; ruc: string | null; contact: string | null }
export interface Purchase { id: string; branchId: string; supplierId: string | null; documentReference: string | null; status: 'draft' | 'confirmed'; createdAt: string; confirmedAt: string | null; createdByActorId: string; confirmedByActorId: string | null; commercialDate?: string | null; supplierNameSnapshot?: string | null; documentarySource?: string | null; paymentCondition?: 'cash' | 'credit' | null; dueDate?: string | null; documentaryTotal?: JsonNumber | null }
export interface PurchaseTerms { commercialDate: string; paymentCondition: 'cash' | 'credit'; dueDate: string | null; documentaryTotal: JsonNumber; document: { type: string; series: string; number: string } | null }
export interface PurchasePayment { id: string; requestId: string; amount: JsonNumber; reference: string; reversesPaymentId: string | null; registeredAt: string }
export interface PaymentInput { amount: JsonNumber | null; reference: string; reversesPaymentId?: string }
export interface PurchaseLineInput { businessProductId: string; productUnitId: string; quantity: JsonNumber; unitCost: JsonNumber; batchNumber: string | null; expirationDate: string | null; netCostConfirmed?: boolean }
export interface PurchasePriceChange { lineIndex: number; retailPrice: JsonNumber }
export interface PurchaseDistributionAllocation { lineIndex: number; destinationBranchId: string; quantity: JsonNumber }
export interface PurchaseLine { id: string; businessProductId: string; quantity: JsonNumber; unitNameSnapshot: string; conversionToBaseSnapshot: JsonNumber; baseQuantity: JsonNumber; unitCost: JsonNumber; batchNumber: string | null; expirationDate: string | null }
export interface PurchaseDistributionStatus { transferId: string; destinationBranchId: string; destinationBranchName: string; status: 'requested' | 'approved' | 'in_transit' | 'received' | 'cancelled' }
export interface PurchaseView { purchase: Purchase; lines: PurchaseLine[]; revision: string; fromSupplierInvoice?: boolean; distribution?: PurchaseDistributionStatus[] }
const supplier = object<Supplier>({ id: uuid, name: text, ruc: nullable(text), contact: nullable(text), isActive: boolean, createdAt: utc,
  revision: value => value === undefined ? undefined : uint(value) })
const purchase = object<Purchase>({ id: uuid, branchId: uuid, supplierId: nullable(uuid), documentReference: nullable(text), status: oneOf('draft', 'confirmed'), createdAt: utc, confirmedAt: nullable(utc), createdByActorId: uuid, confirmedByActorId: nullable(uuid), commercialDate: value => nullable(dateOnly)(value ?? null), supplierNameSnapshot: value => nullable(text)(value ?? null), documentarySource: value => nullable(text)(value ?? null), paymentCondition: value => nullable(oneOf('cash', 'credit'))(value ?? null), dueDate: value => nullable(dateOnly)(value ?? null), documentaryTotal: value => nullable(decimal)(value ?? null) })
const payment = object<PurchasePayment>({ id: uuid, requestId: uuid, amount: decimal, reference: text, reversesPaymentId: nullable(uuid), registeredAt: utc })
const paymentBalance = object({ principal: decimal, paid: decimal, balance: decimal, dueDate: dateOnly, status: oneOf('pending', 'partial', 'paid'), entries: array(payment) })
const costObservation = object({ productId: uuid, purchaseId: uuid, commercialDate: nullable(dateOnly), confirmedAt: utc, supplierId: nullable(uuid),
  supplierName: nullable(text), unitName: text, unitCost: decimal, conversionToBase: decimal })
const outstandingPurchase = object({ purchaseId: uuid, branchId: uuid, reference: nullable(text), supplier: nullable(text),
  dueDate: dateOnly, principal: decimal, paid: decimal })
const line = object<PurchaseLine>({ id: uuid, businessProductId: uuid, quantity: decimal, unitNameSnapshot: text, conversionToBaseSnapshot: decimal, baseQuantity: decimal, unitCost: decimal, batchNumber: nullable(text), expirationDate: nullable(dateOnly) })
const distributionStatus = array(object<PurchaseDistributionStatus>({ transferId: uuid, destinationBranchId: uuid, destinationBranchName: text,
  status: oneOf('requested', 'approved', 'in_transit', 'received', 'cancelled') }))
const workbookLine = object({ row: uint, sku: text, presentation: text, productId: nullable(uuid), unitId: nullable(uuid),
  quantity: text, cost: text, batch: text, expiration: text, destinations: array(object({ branchId: uuid, quantity: decimal })), errors: array(text),
  nature: value => nullable(oneOf('purchase', 'existing'))(value ?? null) })
export type WorkbookLine = ReturnType<typeof workbookLine>
export type IntakeKind = 'purchase' | 'existing'
export const intakeKindLabel = { purchase: 'Nueva compra', existing: 'Stock inicial', mixed: 'Ingreso mixto' } as const
export interface IntakeLineInput {
  productId: string; unitId: string; expectedProductVersion: number; quantity: JsonNumber
  cost: JsonNumber | null; manufacturerBatch: string | null; expiration: string | null; nature: IntakeKind
}
export interface IntakeInput {
  date: string; supplierId: string | null; identifier: string | null; lines: IntakeLineInput[]
}
export interface IntakeAllocation { lineId: string; branchId: string; quantity: JsonNumber; inBaseUnits?: boolean }
const intakeSummary = object({ id: uuid, kind: oneOf('purchase', 'existing', 'mixed'), date: dateOnly, supplierName: nullable(text),
  documentReference: nullable(text), identifier: value => nullable(text)(value ?? null), total: nullable(decimal), isDistributed: boolean, version: uint })
const intakeLine = object({ id: uuid, productId: uuid, productName: text, unitName: text, conversionToBase: decimal,
  quantity: decimal, quantityBase: decimal, cost: nullable(decimal), lotCode: text, manufacturerBatch: nullable(text),
  expiration: nullable(dateOnly), originalExpiration: nullable(dateOnly), expirationRevision: uint,
  nature: value => nullable(oneOf('purchase', 'existing'))(value ?? null) })
const intakeDetail = object({ intake: intakeSummary, lines: array(intakeLine), destinations: array(object({
  lineId: uuid, branchId: uuid, quantityBase: decimal,
})) })
const intakeHistoryPage = object({ total: uint, hasArchive: value => boolean(value ?? false), rows: array(object({
  id: uuid, source: oneOf('intake', 'purchase', 'opening'), branchId: nullable(uuid), date: dateOnly,
  identifier: nullable(text), supplierName: nullable(text), total: nullable(decimal), currency: nullable(text),
  distribution: nullable(oneOf('pending', 'distributed')), hasUnknownCost: boolean,
  nature: value => nullable(oneOf('purchase', 'existing', 'mixed'))(value ?? null),
})) })
export type IntakeDetail = ReturnType<typeof intakeDetail>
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
  async function workbook(path: string, signal?: AbortSignal) {
    const downloaded = await http.request(path, { responseType: 'blob', signal })
    if (!(downloaded instanceof Blob) || !downloaded.size) throw new ApiError(0, 'client.unexpected_response')
    return downloaded
  }
  async function previewWorkbook(scope: TenantScope, path: string, file: Blob, signal?: AbortSignal) {
    const response = await http.request(path, { method: 'POST', xlsxBody: file, exactNumbers: true, signal })
    const preview = object({ products: array(decodeProductDetail), lines: array(workbookLine) })(response)
    if (preview.lines.length > 200 || preview.products.some(row => row.product.tenantId !== scope.tenantId)) throw new ApiError(0, 'client.unexpected_response')
    return preview
  }
  return {
    purchaseWorkbook: (scope: BranchScope, signal?: AbortSignal) => workbook(`${branchPath(scope)}/purchase-workbook`, signal),
    previewPurchaseWorkbook: (scope: BranchScope, file: Blob, signal?: AbortSignal) =>
      previewWorkbook(scope, `${branchPath(scope)}/purchase-workbook/preview`, file, signal),
    intakeWorkbook: (scope: TenantScope) => workbook(`${root(scope)}/stock-intakes/workbook`),
    previewIntakeWorkbook: (scope: TenantScope, kind: IntakeKind, file: Blob) =>
      previewWorkbook(scope, `${root(scope)}/stock-intakes/workbook/preview?existing=${kind === 'existing'}`, file),
    intakeHistory: async (scope: TenantScope, offset: number, search: string, date: string, until: string, signal?: AbortSignal) => {
      const query = new URLSearchParams({ offset: String(offset) })
      if (search) query.set('q', search)
      if (date) query.set('date', dateOnly(date))
      if (until) query.set('until', dateOnly(until))
      const page = intakeHistoryPage(await http.request(`${root(scope)}/stock-intakes/history?${query}`, { signal, exactNumbers: true }))
      if (page.rows.length !== Math.min(10, Math.max(0, page.total - offset)) ||
          page.rows.some(row => row.source === 'intake' ? row.branchId || !row.distribution : !row.branchId || row.distribution))
        throw new ApiError(0, 'client.unexpected_response')
      return page
    },
    intakeCost: async (scope: TenantScope, productId: string, signal?: AbortSignal) =>
      object({ cost: nullable(object({ lastCostBase: decimal, averageCostBase: decimal, lastDate: dateOnly, previousCostBase: nullable(decimal) })) })(
        await http.request(`${root(scope)}/stock-intakes/costs/${uuid(productId)}`, { signal, exactNumbers: true })),
    intake: async (scope: TenantScope, id: string, signal?: AbortSignal) => {
      const result = intakeDetail(await http.request(`${root(scope)}/stock-intakes/${uuid(id)}`, { signal, exactNumbers: true }))
      if (result.intake.id !== id) throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    receiveIntake: (scope: TenantScope, input: IntakeInput, id: string, signal: AbortSignal) =>
      write(http, `${root(scope)}/stock-intakes/v2`, 'POST', input, postedDocument, signal, { id }),
    intakeIdentifier: async (scope: TenantScope, date: string, signal?: AbortSignal) =>
      object({ identifier: text })(await http.request(`${root(scope)}/stock-intakes/identifier?date=${dateOnly(date)}`, { signal })).identifier,
    distributeIntake: (scope: TenantScope, intakeId: string, expectedVersion: number, allocations: IntakeAllocation[], id: string, signal: AbortSignal) =>
      write(http, `${root(scope)}/stock-intakes/${uuid(intakeId)}/distribution`, 'POST', { expectedVersion, allocations }, postedDocument, signal, { id }),
    reviseIntakeExpiration: (scope: TenantScope, intakeId: string, lineId: string,
      input: { expectedRevision: number; expiration: string | null; reason: string }, id: string, signal: AbortSignal) =>
      write(http, `${root(scope)}/stock-intakes/${uuid(intakeId)}/lots/${uuid(lineId)}/expiration`, 'POST', input, postedDocument, signal, { id }),
    recoverIntakeExpiration: async (scope: TenantScope, id: string, signal: AbortSignal) =>
      postedDocument(await recoverCatalogOperation(http, scope, id, 'stock-intake-expiration-v1', signal)),
    recoverIntake: async (scope: TenantScope, id: string, distribution: boolean, signal: AbortSignal) =>
      postedDocument(await recoverCatalogOperation(http, scope, id, distribution ? 'stock-intake-distribution-v1' : 'stock-intake-v1', signal)),
    async history(scope: TenantScope, branchId: string | null, offset: number, signal?: AbortSignal, search = '', supplierId?: string) {
      const query = purchasePage(offset, 20)
      if (search) query.set('q', search)
      if (supplierId) query.set('supplierId', uuid(supplierId))
      if (branchId) query.set('branchId', uuid(branchId))
      const rows = array(purchase)(await http.request(`${root(scope)}/purchases/history?${query}`, { signal, exactNumbers: true }))
      if (rows.length > 20 || rows.some(row => (branchId && row.branchId !== branchId) || (supplierId && row.supplierId !== supplierId))) throw new ApiError(0, 'client.unexpected_response')
      return rows
    },
    receive: (scope: BranchScope, supplierId: string | null, documentReference: string | null, lines: { line: PurchaseLineInput; expectedProductVersion: number }[], id: string, signal: AbortSignal, terms?: PurchaseTerms, priceChanges?: PurchasePriceChange[], distribution?: PurchaseDistributionAllocation[], dispatchNow?: boolean) =>
      postDocument(http, scope, '/purchase-receipts', { supplierId, documentReference, lines, ...(terms ? { terms } : {}), ...(priceChanges?.length ? { priceChanges } : {}), ...(distribution?.length ? { distribution } : {}), ...(dispatchNow ? { dispatchNow } : {}) }, id, signal),
    async costs(scope: TenantScope, productIds: string[], signal?: AbortSignal, supplierId?: string) {
      const query = new URLSearchParams({ products: productIds.map(uuid).join(',') })
      if (supplierId) query.set('supplierId', uuid(supplierId))
      return array(costObservation)(await http.request(`${root(scope)}/purchases/costs?${query}`, { signal, exactNumbers: true }))
    },
    costHistory: async (scope: TenantScope, productId: string, offset: number, signal?: AbortSignal, supplierId?: string) =>
      array(costObservation)(await http.request(`${root(scope)}/purchases/costs/${uuid(productId)}?offset=${offset}${supplierId ? `&supplierId=${uuid(supplierId)}` : ''}`, { signal, exactNumbers: true })),
    payables: async (scope: TenantScope, offset: number, signal?: AbortSignal, supplierId?: string) =>
      array(outstandingPurchase)(await http.request(`${root(scope)}/purchases/payables?offset=${offset}&limit=20${supplierId ? `&supplierId=${uuid(supplierId)}` : ''}`, { signal, exactNumbers: true })),
    payments: async (scope: TenantScope, id: string, signal?: AbortSignal) =>
      paymentBalance(await http.request(`${root(scope)}/purchases/${uuid(id)}/payments`, { signal, exactNumbers: true })),
    pay: (scope: TenantScope, id: string, input: PaymentInput, requestId: string, signal: AbortSignal) =>
      write(http, `${root(scope)}/purchases/${uuid(id)}/payments`, 'POST', input, payment, signal, { id: requestId }),
    async recoverReceipt(scope: BranchScope, id: string, signal: AbortSignal) {
      return postedDocument(await recoverOperation(http, scope, id, 'purchase-receipt-v1', signal))
    },
    async recoverSupplier(scope: BranchScope, id: string, signal?: AbortSignal) { return supplier(await recoverOperation(http, scope, id, 'supplier', signal)) },
    async recoverOwnerSupplier(scope: TenantScope, id: string, edit: boolean, signal: AbortSignal) {
      return supplier(await recoverCatalogOperation(http, scope, id, edit ? 'supplier-maintenance' : 'supplier', signal))
    },
    async recoverContextualSupplier(scope: BranchScope, id: string, signal?: AbortSignal) { return supplier(await recoverOperation(http, scope, id, 'supplier-context', signal)) },
    async recoverCreation(scope: BranchScope, id: string, signal?: AbortSignal) { return scoped(await recoverOperation(http, scope, id, 'purchase-draft', signal), scope) },
    async suppliers(scope: BranchScope, offset = 0, limit = 20, signal?: AbortSignal, search = '') {
      const query = purchasePage(offset, limit)
      if (search) query.set('q', search)
      return array(supplier)(await http.request(`${branchPath(scope)}/suppliers?${query}`, { signal, exactNumbers: true }))
    },
    async ownerSuppliers(scope: TenantScope, offset = 0, limit = 20, signal?: AbortSignal, search = '', includeInactive = false) {
      const query = purchasePage(offset, limit)
      if (search) query.set('q', search)
      if (includeInactive) query.set('includeInactive', 'true')
      return array(supplier)(await http.request(`${root(scope)}/suppliers?${query}`, { signal, exactNumbers: true }))
    },
    createSupplier: (scope: TenantScope, input: SupplierInput, signal?: AbortSignal, intention?: OperationIntention) => write(http, root(scope) + '/suppliers', 'POST', input, supplier, signal, intention),
    maintainSupplier: (scope: TenantScope, row: Supplier, input: SupplierInput & { isActive: boolean }, id: string, signal: AbortSignal) =>
      write(http, `${root(scope)}/suppliers/${uuid(row.id)}`, 'PUT', { ...input, expectedRevision: row.revision }, result => {
        const updated = supplier(result)
        if (updated.id !== row.id || updated.revision === undefined) throw new ApiError(0, 'client.unexpected_response')
        return updated
      }, signal, { id }),
    createContextualSupplier: (scope: BranchScope, input: SupplierInput, signal: AbortSignal, intention: OperationIntention) =>
      write(http, branchPath(scope) + '/suppliers', 'POST', input, supplier, signal, intention),
    // Compatibility contract for older clients. Supply only uses reviewed posting and receipt recovery.
    create: (scope: BranchScope, supplierId: string | null, documentReference: string | null, signal: AbortSignal, intention: OperationIntention) =>
      write(http, branchPath(scope) + '/purchases', 'POST', { supplierId: supplierId === null ? null : uuid(supplierId), documentReference }, data => scoped(data, scope), signal, intention),
    async read(scope: BranchScope, id: string, signal?: AbortSignal): Promise<PurchaseView> {
      const result = object({ purchase, lines: array(line), revision: text, fromSupplierInvoice: value => value === undefined ? false : boolean(value),
        distribution: value => value === undefined ? [] : distributionStatus(value) })(await http.request(`${branchPath(scope)}/purchases/${uuid(id)}`, { signal, exactNumbers: true }))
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
