import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, branchPath, dateOnly, decimal, nullable, object, oneOf, text, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope, TenantScope } from '../../shared/api/contracts'
import type { JsonNumber } from '../../shared/api/exactJson'
import { compare } from '../../shared/api/decimal'
import { recoverOperation } from '../../shared/api/operations'
import type { OperationIntention } from '../../shared/api/operations'

// TransferEndpoints / TransferContracts / GetTransfersHandler. The initial request accepts an intention key.
export const states = ['requested', 'approved', 'in_transit', 'received', 'cancelled'] as const
export type TransferState = typeof states[number]
export type TransferGroup = 'pending' | 'completed'
const counterpart = object({ id: uuid, name: text })
export type TransferCounterpart = ReturnType<typeof counterpart>
export const stateLabel: Record<TransferState, string> = { requested: 'Solicitada', approved: 'Aprobada', in_transit: 'En tránsito', received: 'Recibida', cancelled: 'Cancelada' }
export type GoodsAction = 'create' | 'approve' | 'cancel' | 'dispatch' | 'receive'
export interface TransferSummary { id: string; sourceBranchId: string; sourceBranchName: string; destinationBranchId: string; destinationBranchName: string; status: TransferState; requestedAt: string; updatedAt: string; hasDifferences?: boolean; dispatchedBy?: string | null }
export interface TransferLine { id: string; businessProductId: string; productUnitIdSnapshot: string; requestedQuantity: JsonNumber; requestedBaseQuantity: JsonNumber; unitNameSnapshot: string; conversionToBaseSnapshot: JsonNumber }
export interface TransferEvent { id: string; eventType: 'requested' | 'approved' | 'dispatched' | 'received' | 'cancelled'; actorId: string; occurredAt: string; reason: string | null }
export interface TransferAllocation { id: string; transferLineId: string; sourceInventoryLotId: string; sourcePurchaseLineId: string | null; sourceOpeningLineId?: string | null; businessProductId: string; batchNumber: string | null; expirationDate: string | null; effectiveExpirationDate?: string | null; hasEffectiveExpiration?: boolean; dispatchedQuantityBase: JsonNumber; receivedQuantityBase: JsonNumber | null; differenceBase: JsonNumber | null }
export interface Transfer extends TransferSummary { tenantId: string; lines: TransferLine[]; events: TransferEvent[]; allocations: TransferAllocation[]; reservedAllocations?: DispatchSelection[] }
export interface TransferLineInput { businessProductId: string; productUnitId: string; quantity: JsonNumber }
export interface DirectTransferLine extends TransferLineInput { lots: { inventoryLotId: string; quantityBase: JsonNumber }[] }
export interface DispatchSelection { transferLineId: string; inventoryLotId: string; quantityBase: JsonNumber }
export interface ReceiptSelection { allocationId: string; quantityBase: JsonNumber }
const summaryShape = { id: uuid, sourceBranchId: uuid, sourceBranchName: text, destinationBranchId: uuid, destinationBranchName: text, status: oneOf(...states), requestedAt: utc, updatedAt: utc,
  hasDifferences: (value: unknown) => value === undefined ? undefined : boolean(value),
  dispatchedBy: (value: unknown) => value === undefined ? undefined : nullable(uuid)(value) }
const summary = object<TransferSummary>(summaryShape)
const dispatchSelections = array(object<DispatchSelection>({ transferLineId: uuid, inventoryLotId: uuid, quantityBase: decimal }))
const detail = object<Transfer>({ ...summaryShape, tenantId: uuid,
  reservedAllocations: value => value === undefined ? undefined : dispatchSelections(value),
  lines: array(object<TransferLine>({ id: uuid, businessProductId: uuid, productUnitIdSnapshot: uuid, requestedQuantity: decimal, requestedBaseQuantity: decimal, unitNameSnapshot: text, conversionToBaseSnapshot: decimal })),
  events: array(object<TransferEvent>({ id: uuid, eventType: oneOf('requested', 'approved', 'dispatched', 'received', 'cancelled'), actorId: uuid, occurredAt: utc, reason: nullable(text) })),
  allocations: array(object<TransferAllocation>({ id: uuid, transferLineId: uuid, sourceInventoryLotId: uuid, sourcePurchaseLineId: nullable(uuid), sourceOpeningLineId: value => value === undefined ? undefined : nullable(uuid)(value), businessProductId: uuid, batchNumber: nullable(text), expirationDate: nullable(dateOnly), effectiveExpirationDate: value => value === undefined ? undefined : nullable(dateOnly)(value), hasEffectiveExpiration: value => value === undefined ? undefined : boolean(value), dispatchedQuantityBase: decimal, receivedQuantityBase: nullable(decimal), differenceBase: nullable(decimal) })),
})
export const equalId = (a: string, b: string) => a.toLowerCase() === b.toLowerCase()
export function pageQuery(offset: number, limit: number) {
  if (!Number.isInteger(offset) || offset < 0 || offset > 10000 || !Number.isInteger(limit) || limit < 1 || limit > 100) throw new RangeError('Invalid transfer page')
  return new URLSearchParams({ offset: String(offset), limit: String(limit) })
}
function scoped(data: unknown, scope: TenantScope, id?: string) {
  const result = detail(data)
  if (!equalId(result.tenantId, scope.tenantId) || id && !equalId(result.id, id) || equalId(result.sourceBranchId, result.destinationBranchId) ||
    result.lines.length < 1 || result.lines.length > 200 || result.allocations.length > 1000 || new Set(result.lines.map(row => row.id.toLowerCase())).size !== result.lines.length ||
    result.allocations.some(row => !result.lines.some(line => equalId(line.id, row.transferLineId) && equalId(line.businessProductId, row.businessProductId)))) throw new ApiError(0, 'client.unexpected_response')
  return result
}
export function transfersApi(http: HttpClient) {
  const root = (scope: TenantScope) => `/api/tenants/${uuid(scope.tenantId)}/transfers`
  async function post(scope: TenantScope, path: string, body: unknown, signal?: AbortSignal, id?: string, intention?: OperationIntention) {
    const data = await http.request(root(scope) + path, { method: 'POST', body, signal, exactNumbers: true, intention })
    try { return scoped(data, scope, id) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  return {
    async counterparts(scope: BranchScope, signal?: AbortSignal): Promise<TransferCounterpart[]> {
      const results: TransferCounterpart[] = []
      const seen = new Set([scope.branchId.toLowerCase()])
      for (let offset = 0; offset <= 10000; offset += 100) {
        const page = array(counterpart)(await http.request(branchPath(scope) + '/transfer-counterparts?' + pageQuery(offset, 100), { signal }))
        if (page.length > 100) throw new ApiError(0, 'client.unexpected_response')
        for (const row of page) {
          const id = row.id.toLowerCase()
          if (seen.has(id)) throw new ApiError(0, 'client.unexpected_response')
          seen.add(id)
          results.push(row)
        }
        if (page.length < 100) return results
      }
      throw new ApiError(0, 'client.unexpected_response')
    },
    async fefo(scope: BranchScope, productId: string, quantity: JsonNumber, signal?: AbortSignal) {
      const query = new URLSearchParams({ productId: uuid(productId), quantityBase: quantity.literal })
      return array(object({ inventoryLotId: uuid, quantityBase: decimal }))(await http.request(
        `${branchPath(scope)}/transfers/fefo?${query}`, { signal, exactNumbers: true }))
    },
    async list(scope: TenantScope, branchId: string | undefined, status: TransferState | undefined, offset = 0, signal?: AbortSignal,
      filter?: { direction?: 'source' | 'destination'; differences?: boolean; group?: TransferGroup }) {
      const query = pageQuery(offset, 20); if (branchId) query.set('branchId', uuid(branchId)); if (status) query.set('status', oneOf(...states)(status))
      if (filter?.direction && branchId) query.set('direction', filter.direction)
      if (filter?.differences) query.set('differences', 'true')
      if (filter?.group) query.set('group', filter.group)
      const result = array(summary)(await http.request(`${root(scope)}?${query}`, { signal, exactNumbers: true }))
      if (result.length > 20 || result.some(row => status && row.status !== status || branchId && !equalId(row.sourceBranchId, branchId) && !equalId(row.destinationBranchId, branchId))) throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async read(scope: TenantScope, id: string, signal?: AbortSignal) { return scoped(await http.request(`${root(scope)}/${uuid(id)}`, { signal, exactNumbers: true }), scope, id) },
    async recoverCreation(scope: BranchScope, requestId: string, actorId: string, signal?: AbortSignal) {
      const result = scoped(await recoverOperation(http, scope, requestId, ['transfer-request', 'transfer-direct-v1'], signal), scope)
      const event = result.events[0]
      const requested = result.status === 'requested' && event?.eventType === 'requested' && equalId(result.destinationBranchId, scope.branchId)
      const sent = result.status === 'in_transit' && result.events.length === 1 && event?.eventType === 'dispatched' && equalId(result.sourceBranchId, scope.branchId)
      if ((!requested && !sent) || !event || !equalId(event.actorId, actorId))
        throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async send(scope: BranchScope, destination: string, lines: DirectTransferLine[], requestId: string, signal?: AbortSignal) {
      const data = await http.request(`${branchPath(scope)}/transfers/direct`, {
        method: 'POST', body: { destinationBranchId: uuid(destination), lines }, exactNumbers: true, signal,
        intention: { id: uuid(requestId), branchId: uuid(scope.branchId) },
      })
      try {
        const result = scoped(data, scope)
        if (result.status !== 'in_transit' || !equalId(result.sourceBranchId, scope.branchId) || !equalId(result.destinationBranchId, destination) ||
          result.events.length !== 1 || result.events[0]!.eventType !== 'dispatched') throw new Error()
        return result
      } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async create(scope: BranchScope, sourceBranchId: string, destinationBranchId: string, lines: TransferLineInput[], requestId: string, signal?: AbortSignal) {
      const result = await post(scope, '', { sourceBranchId: uuid(sourceBranchId), destinationBranchId: uuid(destinationBranchId), lines }, signal, undefined, { id: uuid(requestId), branchId: uuid(destinationBranchId) })
      if (!equalId(result.sourceBranchId, sourceBranchId) || !equalId(result.destinationBranchId, destinationBranchId) || result.lines.length !== lines.length || lines.some(line => !result.lines.some(row => equalId(row.businessProductId, line.businessProductId) && equalId(row.productUnitIdSnapshot, line.productUnitId) && compare(row.requestedQuantity, line.quantity) === 0))) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
      return result
    },
    approve: (scope: BranchScope, id: string, signal?: AbortSignal) => post(scope, `/${uuid(id)}/approve`, {}, signal, id),
    cancel: (scope: BranchScope, id: string, reason: string, signal?: AbortSignal) => post(scope, `/${uuid(id)}/cancel`, { reason }, signal, id),
    dispatch: (scope: BranchScope, id: string, allocations: DispatchSelection[], signal?: AbortSignal) => post(scope, `/${uuid(id)}/dispatch`, { allocations }, signal, id),
    receive: (scope: BranchScope, id: string, quantities: ReceiptSelection[], signal?: AbortSignal, observation?: string, ownerExceptionReason?: string) =>
      post(scope, `/${uuid(id)}/receive`, { quantities, ...(observation && { observation }), ...(ownerExceptionReason && { ownerExceptionReason }) }, signal, id),
  }
}
