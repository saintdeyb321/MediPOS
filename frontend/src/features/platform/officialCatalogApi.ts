import { array, boolean, nullable, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import type { HttpClient } from '../../shared/api/http'
import { ApiError } from '../../shared/api/http'

const source = object({ code: text, institution: text, officialReference: text, reuseAuthorization: text, coverage: text, recordIdentifierDescription: text })
const optionalUtc = (value: unknown) => value === undefined ? null : nullable(utc)(value)
const input = object({ source, version: text, sha256: text, originalWorkbookSha256: value => value === undefined ? null : nullable(text)(value),
  sourcePublishedAtUtc: optionalUtc, devReferenceOnly: value => value === undefined ? false : boolean(value) })
const scopes = object({ canImport: boolean, canReview: boolean, canPublish: boolean, inputs: array(input) })
const batch = object({ id: uuid, sourceCode: text, sourceVersion: text, sourceChecksumSha256: text,
  sourcePublishedAtUtc: optionalUtc, status: text, totalRows: uint, validRows: uint, invalidRows: uint, duplicateRows: uint })
const comparison = object({ added: uint, changed: uint, unchanged: uint, exceptions: uint })
function sourceRow(value: unknown) {
  const rowNumber = value && typeof value === 'object' && 'XlsxRow' in value ? value.XlsxRow : null
  return typeof rowNumber === 'string' && /^\d{1,7}$/.test(rowNumber) ? rowNumber : null
}
const row = object({ rawFields: sourceRow, id: uuid, rowNumber: uint, originalName: text, originalRegistration: nullable(text),
  validationStatus: text, validationErrorCodes: array(text), duplicateSignals: array(text) })
const component = object({ ingredient: text, strength: text })
const proposal = object({ productType: oneOf('medicine', 'retail'), name: text, laboratory: text, registration: nullable(text),
  presentation: text, components: array(component), dosageForm: text, route: nullable(text), categoryId: nullable(uuid),
  officialIdentity: nullable(text), identityVerified: boolean, clinicalDataVerified: boolean })
const match = object({ globalProductId: uuid, kind: oneOf('official_identity', 'exact', 'potential'), name: text })
const candidate = object({ id: uuid, importBatchId: uuid, status: text, version: uint, approvedVersion: nullable(uint), errors: array(text),
  proposal, duplicateEvidence: array(match), publishedGlobalProductId: nullable(uuid) })
const page = object({ candidates: array(candidate), hasMore: boolean })
const observed = array(object({ candidateId: uuid, version: uint, status: text, approvedVersion: nullable(uint), publishedVersion: nullable(uint) }))
const bulkResult = array(object({ candidateId: uuid, confirmed: boolean, code: nullable(text) }))
export type OfficialBatchIntent = { mode: 'approve' | 'publish'; items: { candidateId: string; version: number }[] }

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
function verifiedBatch(value: unknown, input: OfficialInput) {
  const saved = batch(value)
  const expected = input.sourcePublishedAtUtc
  const observed = saved.sourcePublishedAtUtc
  // Both values originate from .NET UTC timestamps. Compare all six persisted microsecond digits.
  const timestamp = (value: string | null) => value?.replace(/(?:\.([0-9]{1,7}))?(?:Z|\+00:00)$/, (_, fraction: string | undefined) =>
    '.' + (fraction ?? '').padEnd(7, '0') + 'Z') ?? null
  if (saved.sourceCode !== input.source.code || saved.sourceVersion !== input.version || saved.sourceChecksumSha256 !== input.sha256 ||
    timestamp(observed) !== timestamp(expected))
    throw new Error('Different official batch')
  return saved
}

const refreshMetadata = object({ name: text, laboratory: text, categoryId: nullable(uuid) })
const refreshRevision = object({ id: uuid, status: text, version: uint, approvedVersion: nullable(uint),
  changeClassification: text, sourceVersion: text, globalProductId: uuid, previous: refreshMetadata, proposed: nullable(refreshMetadata) })
const refreshTarget = nullable(object({ publicationId: uuid, importBatchId: uuid, blockCode: nullable(text), refresh: nullable(refreshRevision) }))
export type OfficialRefreshTarget = NonNullable<ReturnType<typeof refreshTarget>>
export type OfficialRefreshDecision = { action: 'save_correction' | 'approve' | 'keep_previous'; reason: string; correctedProposal?: OfficialProposal }

const root = '/platform/official-catalog'

export function officialCatalogApi(http: HttpClient) {
  async function read<T>(path: string, decode: (value: unknown) => T, signal?: AbortSignal) {
    return decode(await http.request(root + path, { exactNumbers: true, signal }))
  }
  async function write<T>(path: string, body: unknown, decode: (value: unknown) => T, signal: AbortSignal, file?: File, workbook = false) {
    const result = await http.request(root + path, { method: 'POST', body, ...(file && (workbook ? { officialXlsxBody: file } : { officialCsvBody: file })),
      exactNumbers: true, signal, timeoutMs: file ? 60_000 : undefined })
    try { return decode(result) }
    catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  return {
    async processDevReferencePage(batchId: string, offset: number, signal: AbortSignal) {
      if (!Number.isInteger(offset) || offset < 0 || offset > 100_000) throw new ApiError(0, 'client.invalid_request')
      const value = await http.request(root + '/imports/dev-reference-page', { method: 'POST', body: { batchId: uuid(batchId), offset }, signal, exactNumbers: true, timeoutMs: 60_000 })
      const result = object({ scanned: uint, published: uint, previouslyPublished: uint, exceptions: uint, nextOffset: nullable(uint) })(value)
      if (result.scanned !== result.published + result.previouslyPublished + result.exceptions || result.scanned > 500 ||
        result.nextOffset !== null && (result.scanned === 0 || result.nextOffset !== offset + result.scanned))
        throw new ApiError(0, 'client.outcome_unknown', undefined, true)
      return result
    },
    scopes: (signal: AbortSignal) => read('/sources', scopes, signal),
    publications: (signal: AbortSignal) => read('/publications',
      array(object({ sourceCode: text, sourceVersion: text, publishedAtUtc: utc })), signal),
    rows: (id: string, offset: number, exceptions: boolean, signal: AbortSignal) => read('/imports/' + uuid(id) + '?offset=' + offset + (exceptions ? '&exceptions=true' : ''),
      object({ batch, rows: array(row), hasMore: boolean }), signal),
    candidates: (id: string, offset: number, queue: string, signal: AbortSignal) => read('/candidates?' + new URLSearchParams({
      offset: String(offset), batchId: uuid(id), ...(queue ? { queue } : {}),
    }), page, signal),
    candidate: (id: string, signal: AbortSignal) => read('/candidates/' + uuid(id), value => {
      const result = detail(value)
      if (result.curation.id !== id || result.curation.importBatchId !== result.batch.id) throw new Error('Different official candidate')
      return result
    }, signal),
    refreshTarget: (id: string, signal: AbortSignal) => read('/candidates/' + uuid(id) + '/refresh', object({ target: refreshTarget }), signal),
    prepareRefresh: (id: string, target: OfficialRefreshTarget, signal: AbortSignal) =>
      write('/candidates/' + uuid(id) + '/refresh', { publicationId: target.publicationId, importBatchId: target.importBatchId }, refreshRevision, signal),
    reviewRefresh: (id: string, version: number, decision: OfficialRefreshDecision, signal: AbortSignal) =>
      write('/refreshes/' + uuid(id) + '/review', { expectedVersion: version, ...decision }, value => {
        const result = refreshRevision(value)
        if (result.id !== id || result.version <= version) throw new Error('Different refresh revision')
        return result
      }, signal),
    applyRefresh: (id: string, version: number, signal: AbortSignal) =>
      write('/refreshes/' + uuid(id) + '/apply', { approvedVersion: version }, value => {
        const result = object({ refreshId: uuid, globalProductId: uuid, version: uint, productVersion: uint, alreadyApplied: boolean })(value)
        if (result.refreshId !== id || result.version <= version) throw new Error('Different refresh receipt')
        return result
      }, signal),
    stage: (input: OfficialInput, file: File, signal: AbortSignal) => write('/imports?' + new URLSearchParams({
      source: input.source.code, version: input.version, file: file.name,
    }), undefined, value => verifiedBatch(value, input), signal, file, Boolean(input.originalWorkbookSha256)),
    importBySource: (input: OfficialInput, signal: AbortSignal) => read('/imports/by-source?' + new URLSearchParams({
      source: input.source.code, version: input.version,
    }), value => verifiedBatch(value, input), signal),
    compare: (input: OfficialInput, baseline: string, signal: AbortSignal) => {
      const query = new URLSearchParams({ source: input.source.code, version: input.version })
      if (baseline) query.set('baseline', baseline)
      return read('/imports/comparison?' + query, comparison, signal)
    },
    prepareRows: (rowIds: string[], signal: AbortSignal) =>
      write('/rows/bulk-prepare', { rowIds: rowIds.map(uuid) }, bulkResult, signal),
    decideBatch: (intent: OfficialBatchIntent, reason: string, signal: AbortSignal) =>
      write('/candidates/bulk-' + intent.mode, { items: intent.items, ...(intent.mode === 'approve' ? { reason } : {}) }, bulkResult, signal),
    observeBatch: (intent: OfficialBatchIntent, signal: AbortSignal) => read('/candidates/observed?' + new URLSearchParams({
      ids: intent.items.map(item => uuid(item.candidateId)).join(','),
    }), observed, signal),
    prepare: (id: string, signal: AbortSignal) => write('/rows/' + uuid(id) + '/prepare', {}, candidate, signal),
    review: (id: string, review: OfficialReview, signal: AbortSignal) => write('/candidates/' + uuid(id) + '/review', review, candidate, signal),
    publish: (id: string, version: number, signal: AbortSignal) => write('/candidates/' + uuid(id) + '/publish',
      { approvedVersion: version }, value => {
        const result = object({ candidateId: uuid, globalProductId: uuid, approvedVersion: uint })(value)
        if (result.candidateId !== id || result.approvedVersion !== version) throw new Error('Different publication receipt')
        return result
      }, signal),
  }
}
