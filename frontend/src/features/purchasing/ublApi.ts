import { array, boolean, branchPath, dateOnly, decimal, nullable, object, oneOf, text, uint, uuid } from '../../shared/api/contracts'
import type { BranchScope } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import type { HttpClient } from '../../shared/api/http'
import type { JsonNumber } from '../../shared/api/exactJson'

const document = object({ id: uuid, branchId: uuid, supplierId: nullable(uuid), sourceFileName: text,
  supplierRuc: text, buyerRuc: text, originalDocumentId: text, issueDate: dateOnly, currencyCode: text, declaredTotal: decimal,
  status: oneOf('imported', 'requires_review', 'reviewed', 'converted_to_draft', 'rejected'), version: uint, relatedPurchaseId: nullable(uuid) })
const line = object({ id: uuid, lineNumber: uint, description: text, supplierProductCode: nullable(text), buyerProductCode: nullable(text),
  standardProductCode: nullable(text), documentaryQuantity: decimal, documentaryUnit: text, unitPrice: decimal, tax: decimal,
  suggestedBusinessProductId: nullable(uuid), suggestedProductUnitId: nullable(uuid), suggestionStatus: text,
  reviewStatus: oneOf('requires_review', 'ready'), reviewNotes: nullable(text), receivedQuantity: nullable(decimal) })
export type UblDocument = ReturnType<typeof document>
export type UblLine = ReturnType<typeof line>
export type LineReview = { lineId: string; ready: true; businessProductId: string; productUnitId: string; receivedQuantity: JsonNumber;
  unitCost: JsonNumber; presentationConfirmed: true; notes: string; receipts: { quantity: JsonNumber; batchNumber: string | null; expirationDate: string | null }[] }

export function supplierUblApi(http: HttpClient, scope: BranchScope) {
  const root = branchPath(scope) + '/supplier-ubl-imports'
  const path = (id: string) => `${root}/${uuid(id)}`
  function scoped(value: unknown, id?: string) {
    const row = document(value)
    if (row.branchId !== scope.branchId || (id && row.id !== id)) throw new ApiError(0, 'client.unexpected_response')
    return row
  }
  async function mutate(url: string, method: 'POST' | 'PUT', body: unknown, id: string) {
    const raw = await http.request(url, { method, body, exactNumbers: true })
    try { return scoped(raw, id) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  return {
    async upload(file: File) {
      const raw = await http.request(root, { method: 'POST', xmlBody: file, exactNumbers: true, timeoutMs: 30_000 })
      try { return scoped(raw) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async list(offset: number, signal: AbortSignal) {
      const page = object({ imports: array(document), hasMore: boolean })(await http.request(`${root}?offset=${offset}&limit=20`, { signal, exactNumbers: true }))
      if (page.imports.some(row => row.branchId !== scope.branchId)) throw new ApiError(0, 'client.unexpected_response')
      return page
    },
    async read(id: string, signal?: AbortSignal) { return scoped(await http.request(path(id), { signal, exactNumbers: true }), id) },
    async lines(id: string, offset: number, signal?: AbortSignal) {
      return object({ lines: array(line), hasMore: boolean })(await http.request(`${path(id)}/lines?offset=${offset}&limit=20`, { signal, exactNumbers: true }))
    },
    review(row: UblDocument, supplierId: string | null, action: 'save_review' | 'complete_review', lines: LineReview[]) {
      return mutate(path(row.id) + '/review', 'PUT', { expectedVersion: row.version, supplierId, action,
        notes: action === 'complete_review' ? 'Operador confirmó la revisión completa del documento.' : 'Operador guardó la correspondencia revisada.', lines }, row.id)
    },
    convert(row: UblDocument) { return mutate(path(row.id) + '/purchase-draft', 'POST', { expectedVersion: row.version }, row.id) },
  }
}
