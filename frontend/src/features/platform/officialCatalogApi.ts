import { array, boolean, nullable, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import type { HttpClient } from '../../shared/api/http'
import { ApiError } from '../../shared/api/http'

const source = object({ code: text, institution: text, officialReference: text, reuseAuthorization: text, coverage: text, recordIdentifierDescription: text })
const input = object({ source, version: text, sha256: text })
const scopes = object({ canImport: boolean, canReview: boolean, canPublish: boolean, inputs: array(input) })
const batch = object({ id: uuid, sourceCode: text, sourceVersion: text, sourceChecksumSha256: text,
  status: text, totalRows: uint, validRows: uint, invalidRows: uint, duplicateRows: uint })
const row = object({ id: uuid, rowNumber: uint, originalName: text, originalRegistration: nullable(text),
  validationStatus: text, validationErrorCodes: array(text), duplicateSignals: array(text) })
const component = object({ ingredient: text, strength: text })
const proposal = object({ productType: oneOf('medicine', 'retail'), name: text, laboratory: text, registration: nullable(text),
  presentation: text, components: array(component), dosageForm: text, route: nullable(text), categoryId: nullable(uuid),
  officialIdentity: nullable(text), identityVerified: boolean, clinicalDataVerified: boolean })
const match = object({ globalProductId: uuid, kind: oneOf('official_identity', 'exact', 'potential'), name: text })
const candidate = object({ id: uuid, importBatchId: uuid, status: text, version: uint, approvedVersion: nullable(uint), errors: array(text),
  proposal, duplicateEvidence: array(match), publishedGlobalProductId: nullable(uuid) })
const page = object({ candidates: array(candidate), hasMore: boolean })
const decision = object({ id: uuid, version: uint, action: text, atUtc: utc, reason: text })
const detail = object({ curation: candidate, batch, decisions: array(decision), hasMoreDecisions: boolean,
  publication: nullable(object({ approvedVersion: uint, publishedAtUtc: utc })) })
export type OfficialInput = ReturnType<typeof input>
export type OfficialCandidate = ReturnType<typeof candidate>
export type OfficialProposal = ReturnType<typeof proposal>
export type OfficialReview = {
  expectedVersion: number; action: 'save_correction' | 'request_correction' | 'reject' | 'approve'; reason: string
  correctedProposal?: OfficialProposal; duplicateResolution?: 'unresolved' | 'distinct' | 'link_existing'; existingGlobalProductId?: string
}
const root = '/platform/official-catalog'

export function officialCatalogApi(http: HttpClient) {
  async function read<T>(path: string, decode: (value: unknown) => T, signal?: AbortSignal) {
    return decode(await http.request(root + path, { exactNumbers: true, signal }))
  }
  async function write<T>(path: string, body: unknown, decode: (value: unknown) => T, signal: AbortSignal, file?: File) {
    const result = await http.request(root + path, { method: 'POST', body, officialCsvBody: file,
      exactNumbers: true, signal, timeoutMs: file ? 60_000 : undefined })
    try { return decode(result) }
    catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  return {
    scopes: (signal: AbortSignal) => read('/sources', scopes, signal),
    rows: (id: string, offset: number, signal: AbortSignal) => read('/imports/' + uuid(id) + '?offset=' + offset,
      object({ batch, rows: array(row), hasMore: boolean }), signal),
    candidates: (offset: number, signal: AbortSignal) => read('/candidates?offset=' + offset, page, signal),
    candidate: (id: string, signal: AbortSignal) => read('/candidates/' + uuid(id), value => {
      const result = detail(value)
      if (result.curation.id !== id || result.curation.importBatchId !== result.batch.id) throw new Error('Different official candidate')
      return result
    }, signal),
    stage: (input: OfficialInput, file: File, signal: AbortSignal) => write('/imports?' + new URLSearchParams({
      source: input.source.code, version: input.version, file: file.name,
    }), undefined, value => {
      const saved = batch(value)
      if (saved.sourceCode !== input.source.code || saved.sourceVersion !== input.version || saved.sourceChecksumSha256 !== input.sha256)
        throw new Error('Different official batch')
      return saved
    }, signal, file),
    prepare: (id: string, signal: AbortSignal) => write('/rows/' + uuid(id) + '/prepare', {}, candidate, signal),
    review: (id: string, review: OfficialReview, signal: AbortSignal) => write('/candidates/' + uuid(id) + '/review', review, candidate, signal),
    publish: (id: string, version: number, signal: AbortSignal) => write('/candidates/' + uuid(id) + '/publish',
      { approvedVersion: version }, object({ candidateId: uuid, globalProductId: uuid, approvedVersion: uint }), signal),
  }
}
