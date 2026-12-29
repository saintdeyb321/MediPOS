import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, branchPath, decimal, nullable, object, oneOf, text, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope, TenantScope } from '../../shared/api/contracts'
import type { JsonNumber } from '../../shared/api/exactJson'
import { compare, fits, maximumMoney } from '../../shared/api/decimal'
import { recoverOperation } from '../../shared/api/operations'
import type { OperationIntention } from '../../shared/api/operations'
import { equalId, pageQuery } from './api'
import type { TransferGroup } from './api'

// CashTransferEndpoints and CashTransferContracts. Cash is separate from goods transfers.
export interface CashTransfer { id: string; tenantId: string; sourceBranchId: string; sourceCashSessionId: string; destinationBranchId: string; destinationCashSessionId: string | null; amount: JsonNumber; status: 'in_transit' | 'received'; dispatchedAt: string; dispatchedByActorId: string; receivedAt: string | null; receivedByActorId: string | null; discrepancyCount?: JsonNumber | null; discrepancyAt?: string | null; settledAmount?: JsonNumber | null }
const optionalNullable = <T,>(decode: (value: unknown) => T) => (value: unknown) => value === undefined ? undefined : nullable(decode)(value)
const detail = object<CashTransfer>({ id: uuid, tenantId: uuid, sourceBranchId: uuid, sourceCashSessionId: uuid, destinationBranchId: uuid, destinationCashSessionId: nullable(uuid), amount: decimal, status: oneOf('in_transit', 'received'), dispatchedAt: utc, dispatchedByActorId: uuid, receivedAt: nullable(utc), receivedByActorId: nullable(uuid), discrepancyCount: optionalNullable(decimal), discrepancyAt: optionalNullable(utc), settledAmount: optionalNullable(decimal) })
function scoped(data: unknown, scope: TenantScope, id?: string) {
  const result = detail(data)
  if (!equalId(result.tenantId, scope.tenantId) || id && !equalId(result.id, id) || !fits(result.amount, maximumMoney, 4) ||
    (result.status === 'received' ? !result.destinationCashSessionId || !result.receivedAt || !result.receivedByActorId || equalId(result.sourceCashSessionId, result.destinationCashSessionId) : result.destinationCashSessionId !== null || result.receivedAt !== null || result.receivedByActorId !== null)) throw new ApiError(0, 'client.unexpected_response')
  return result
}
const requestStatus = oneOf('requested', 'approved', 'rejected')
const requestDetail = object({
  id: uuid, sourceBranchId: uuid, destinationBranchId: uuid, amount: decimal, requestedAt: utc, requestedBy: uuid,
  status: requestStatus, decidedAt: nullable(utc), decidedBy: nullable(uuid), rejectionReason: nullable(text), transferId: nullable(uuid),
})
const historyRow = object({
  id: uuid, sourceBranchId: uuid, destinationBranchId: uuid, amount: decimal, date: utc,
  status: oneOf('requested', 'approved', 'rejected', 'in_transit', 'received'), sourceBranchName: text, destinationBranchName: text,
  requestId: nullable(uuid), transferId: nullable(uuid), hasDifference: boolean, dispatchedBy: nullable(uuid),
})
export type CashRequest = ReturnType<typeof requestDetail>
export type CashDirectoryRow = ReturnType<typeof historyRow>
export type CashDirectoryFilter = CashDirectoryRow['status'] | TransferGroup | '' | 'differences' | 'incoming'
export const cashRequestSettled = (value: CashRequest, action: string) => action === 'create' || value.status === action

export const cashSettled = (value: CashTransfer, action: string) => action === 'create' || action === 'receive' && value.status === 'received' || action === 'report' && value.discrepancyCount != null
export function cashTransfersApi(http: HttpClient) {
  const root = (scope: TenantScope) => `/api/tenants/${uuid(scope.tenantId)}/cash-transfers`
  async function post(scope: BranchScope, path: string, body: unknown, signal?: AbortSignal, id?: string, intention?: OperationIntention) {
    const data = await http.request(path, { method: 'POST', body, signal, exactNumbers: true, intention })
    try { return scoped(data, scope, id) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  const tenant = (scope: TenantScope) => '/api/tenants/' + uuid(scope.tenantId)
  const requestPath = (scope: BranchScope, id: string) => branchPath(scope) + '/cash-transfer-requests/' + uuid(id)
  async function requestWrite(path: string, body: unknown, signal?: AbortSignal, intention?: OperationIntention) {
    const data = await http.request(path, { method: 'POST', body, signal, intention, exactNumbers: true })
    try { return requestDetail(data) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  return {
    async directory(scope: TenantScope, branchId: string | null, status: CashDirectoryFilter, offset: number, signal?: AbortSignal) {
      const query = pageQuery(offset, 20)
      if (branchId) query.set('branchId', uuid(branchId))
      if (status) query.set('status', status)
      const directory = object({ items: array(historyRow), hasMore: boolean, requestsAvailable: boolean })(
        await http.request(tenant(scope) + '/cash-transfer-directory?' + query, { signal, exactNumbers: true }))
      if (directory.items.length > 20 || directory.items.some(row => branchId &&
        !equalId(row.destinationBranchId, branchId) && !equalId(row.sourceBranchId, branchId))) throw new ApiError(0, 'client.unexpected_response')
      return directory
    },
    async request(scope: BranchScope, sourceBranchId: string, amount: JsonNumber, requestId: string, signal?: AbortSignal) {
      const result = await requestWrite(branchPath(scope) + '/cash-transfer-requests', { sourceBranchId: uuid(sourceBranchId), amount },
        signal, { id: uuid(requestId), branchId: uuid(scope.branchId) })
      if (result.status !== 'requested' || !equalId(result.destinationBranchId, scope.branchId) ||
        !equalId(result.sourceBranchId, sourceBranchId) || compare(result.amount, amount) !== 0)
        throw new ApiError(0, 'client.outcome_unknown', undefined, true)
      return result
    },
    async recoverRequest(scope: BranchScope, id: string, actorId: string, signal?: AbortSignal) {
      const result = requestDetail(await recoverOperation(http, scope, id, 'cash-transfer-request', signal))
      if (!equalId(result.destinationBranchId, scope.branchId) || !equalId(result.requestedBy, actorId))
        throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async readRequest(scope: TenantScope, id: string, signal?: AbortSignal) {
      const result = requestDetail(await http.request(tenant(scope) + '/cash-transfer-requests/' + uuid(id), { signal, exactNumbers: true }))
      if (!equalId(result.id, id)) throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async linkedRequest(scope: TenantScope, transferId: string, signal?: AbortSignal) {
      return object({ request: nullable(requestDetail) })(await http.request(root(scope) + '/' + uuid(transferId) + '/request', { signal, exactNumbers: true })).request
    },
    async decide(scope: BranchScope, id: string, approved: boolean, reason?: string, signal?: AbortSignal) {
      const result = await requestWrite(requestPath(scope, id) + '/decision', { approved, reason }, signal)
      if (!equalId(result.id, id) || !equalId(result.sourceBranchId, scope.branchId) || result.status !== (approved ? 'approved' : 'rejected'))
        throw new ApiError(0, 'client.outcome_unknown', undefined, true)
      return result
    },
    async dispatchRequest(scope: BranchScope, request: CashRequest, sessionId: string, requestId: string, signal?: AbortSignal) {
      const result = await post(scope, requestPath(scope, request.id) + '/dispatch', { sourceCashSessionId: uuid(sessionId) },
        signal, undefined, { id: uuid(requestId), branchId: uuid(scope.branchId) })
      if (!equalId(result.sourceBranchId, scope.branchId) || !equalId(result.destinationBranchId, request.destinationBranchId) ||
        !equalId(result.sourceCashSessionId, sessionId) || compare(result.amount, request.amount) !== 0)
        throw new ApiError(0, 'client.outcome_unknown', undefined, true)
      return result
    },
    async history(scope: TenantScope, branchId: string | null, status: CashTransfer['status'] | TransferGroup | '' | 'differences' | 'incoming', offset: number, signal?: AbortSignal) {
      const query = pageQuery(offset, 20)
      if (branchId) query.set('branchId', uuid(branchId))
      if (status) query.set('status', oneOf('in_transit', 'received', 'differences', 'incoming', 'pending', 'completed')(status))
      const row = object({ transfer: detail, sourceBranchName: text, destinationBranchName: text })
      const result = object({ items: array(row), hasMore: boolean })(await http.request(`${root(scope)}?${query}`, { signal, exactNumbers: true }))
      if (result.items.length > 20 || result.items.some(({ transfer }) => {
        scoped(transfer, scope)
        const selectedStatus = status === 'pending' ? 'in_transit' : status === 'completed' ? 'received' : status
        return (status === 'differences' ? transfer.discrepancyCount == null : status === 'incoming' ? transfer.status !== 'in_transit' || Boolean(branchId && !equalId(transfer.destinationBranchId, branchId)) : selectedStatus && transfer.status !== selectedStatus) || (branchId && !equalId(transfer.sourceBranchId, branchId) && !equalId(transfer.destinationBranchId, branchId))
      })) throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async balance(scope: BranchScope, cashSessionId: string, signal?: AbortSignal) {
      return object({ expectedCash: decimal })(await http.request(
        `${branchPath(scope)}/cash-transfers/balance/${uuid(cashSessionId)}`, { signal, exactNumbers: true }))
    },
    async pending(scope: BranchScope, destination: string | undefined, offset = 0, signal?: AbortSignal) {
      const query = pageQuery(offset, 20); if (destination) query.set('destinationBranchId', uuid(destination))
      const result = object({ items: array(detail), hasMore: boolean })(await http.request(`${root(scope)}/pending?${query}`, { signal, exactNumbers: true }))
      if (result.items.length > 20 || result.items.some(row => { scoped(row, scope); return row.status !== 'in_transit' || destination && !equalId(row.destinationBranchId, destination) })) throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async read(scope: TenantScope, id: string, signal?: AbortSignal) { return scoped(await http.request(`${root(scope)}/${uuid(id)}`, { signal, exactNumbers: true }), scope, id) },
    async recoverDispatch(scope: BranchScope, requestId: string, actorId: string, signal?: AbortSignal) {
      const result = scoped(await recoverOperation(http, scope, requestId, 'cash-transfer-dispatch', signal), scope)
      if (result.status !== 'in_transit' || !equalId(result.sourceBranchId, scope.branchId) || !equalId(result.dispatchedByActorId, actorId))
        throw new ApiError(0, 'client.unexpected_response')
      return result
    },
    async dispatch(scope: BranchScope, sourceCashSessionId: string, destinationBranchId: string, amount: JsonNumber, requestId: string, signal?: AbortSignal) {
      const result = await post(scope, `${branchPath(scope)}/cash-transfers`, { sourceCashSessionId: uuid(sourceCashSessionId), destinationBranchId: uuid(destinationBranchId), amount }, signal, undefined, { id: uuid(requestId), branchId: uuid(scope.branchId) })
      if (!equalId(result.sourceBranchId, scope.branchId) || !equalId(result.sourceCashSessionId, sourceCashSessionId) || !equalId(result.destinationBranchId, destinationBranchId) || compare(result.amount, amount) !== 0) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
      return result
    },
    async receive(scope: BranchScope, id: string, destinationCashSessionId: string, signal?: AbortSignal, countedAmount?: JsonNumber, resolution?: string, ownerExceptionReason?: string) {
      const result = await post(scope, `${root(scope)}/${uuid(id)}/receive`, { destinationCashSessionId: uuid(destinationCashSessionId), countedAmount, resolution, ownerExceptionReason }, signal, id)
      if (result.destinationCashSessionId && !equalId(result.destinationCashSessionId, destinationCashSessionId)) throw new ApiError(0, 'client.outcome_unknown', undefined, true)
      return result
    },
  }
}
