import { branchPath, object, text, uuid } from './contracts'
import type { BranchScope, TenantScope } from './contracts'
import { parseExactJson } from './exactJson'
import { ApiError, HttpClient } from './http'

export const postedDocument = object({ id: uuid })
export async function postDocument(http: HttpClient, scope: BranchScope, path: string, body: unknown, id: string, signal: AbortSignal) {
  const response = await http.request(branchPath(scope) + path, { method: 'POST', body, signal, exactNumbers: true, intention: { id: uuid(id), branchId: scope.branchId } })
  try { return postedDocument(response) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
}

export interface OperationIntention { id: string; branchId?: string }
export async function recoverOperation(http: HttpClient, scope: BranchScope, id: string, kind: string | readonly string[], signal?: AbortSignal): Promise<unknown> {
  return readReceipt(http, `${branchPath(scope)}/operations/${uuid(id)}`, id, kind, signal)
}
export async function recoverCatalogOperation(http: HttpClient, scope: TenantScope, id: string, kind: string, signal?: AbortSignal): Promise<unknown> {
  return readReceipt(http, `/api/tenants/${uuid(scope.tenantId)}/catalog/operations/${uuid(id)}`, id, kind, signal)
}
async function readReceipt(http: HttpClient, path: string, id: string, kind: string | readonly string[], signal?: AbortSignal) {
  const receipt = object({ requestId: uuid, kind: text, resultJson: text })(await http.request(path, { signal }))
  if (receipt.requestId.toLowerCase() !== id.toLowerCase() || !(typeof kind === 'string' ? receipt.kind === kind : kind.includes(receipt.kind)))
    throw new ApiError(0, 'client.unexpected_response')
  return parseExactJson(receipt.resultJson)
}
