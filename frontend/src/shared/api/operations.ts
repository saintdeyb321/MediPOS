import { branchPath, object, text, uuid } from './contracts'
import type { BranchScope } from './contracts'
import { parseExactJson } from './exactJson'
import { ApiError, HttpClient } from './http'

export const postedDocument = object({ id: uuid })
export async function postDocument(http: HttpClient, scope: BranchScope, path: string, body: unknown, id: string, signal: AbortSignal) {
  const response = await http.request(branchPath(scope) + path, { method: 'POST', body, signal, exactNumbers: true, intention: { id: uuid(id), branchId: scope.branchId } })
  try { return postedDocument(response) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
}

export interface OperationIntention { id: string; branchId: string }
export async function recoverOperation(http: HttpClient, scope: BranchScope, id: string, kind: string, signal?: AbortSignal): Promise<unknown> {
  const receipt = object({ requestId: uuid, kind: text, resultJson: text })(await http.request(`${branchPath(scope)}/operations/${uuid(id)}`, { signal }))
  if (receipt.requestId.toLowerCase() !== id.toLowerCase() || receipt.kind !== kind) throw new ApiError(0, 'client.unexpected_response')
  return parseExactJson(receipt.resultJson)
}
