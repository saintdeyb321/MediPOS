import { parseExactJson, stringifyExactJson } from './exactJson'

export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly traceId?: string
  readonly outcomeUnknown: boolean
  readonly retryAfterSeconds?: number
  constructor(status: number, code: string, traceId?: string, outcomeUnknown = false, retryAfterSeconds?: number) {
    super(code); this.name = 'ApiError'; this.status = status; this.code = code; this.traceId = traceId; this.outcomeUnknown = outcomeUnknown; this.retryAfterSeconds = retryAfterSeconds
  }
}
type BinaryResponse = { mediaType: 'application/zip' | 'application/octet-stream' | 'application/json'; maxBytes: number }

async function boundedBytes(response: Response, limit: BinaryResponse, signal: AbortSignal) {
  const mediaType = response.headers.get('Content-Type')?.split(';')[0]?.trim().toLowerCase()
  const length = response.headers.get('Content-Length')
  if (mediaType !== limit.mediaType || !response.body ||
    length !== null && (!/^\d+$/.test(length) || Number(length) < 1 || Number(length) > limit.maxBytes)) {
    void response.body?.cancel().catch(() => undefined)
    throw new Error('binary response')
  }
  const reader = response.body.getReader()
  try {
    const bytes = new Uint8Array(length === null ? limit.maxBytes : Number(length))
    let used = 0
    for (;;) {
      signal.throwIfAborted()
      const { done, value } = await reader.read()
      if (done) break
      if (value.length > bytes.length - used) throw new Error('binary response limit')
      bytes.set(value, used)
      used += value.length
    }
    signal.throwIfAborted()
    if (!used || length !== null && used !== Number(length)) throw new Error('binary response size')
    return bytes.subarray(0, used)
  } catch (error) {
    void reader.cancel().catch(() => undefined)
    throw error
  } finally {
    reader.releaseLock()
  }
}

export type UnauthorizedListener = () => void
export class HttpClient {
  private readonly listeners = new Set<UnauthorizedListener>()
  private readonly fetcher: typeof fetch
  private activeRequests = 0
  private activePlatformWrites = 0
  private readonly waiting: { platformWrite: boolean; enter: () => void }[] = []
  constructor(fetcher: typeof fetch = (...args) => fetch(...args)) { this.fetcher = fetcher }
  private admit(signal: AbortSignal, platformWrite: boolean): Promise<() => void> {
    // Focus can refresh directory/access/cash/search together. Respect the existing
    // server budgets (4 tenant requests, 2 auth requests) without retrying anything.
    return new Promise((resolve, reject) => {
      const cancel = () => {
        const index = this.waiting.indexOf(entry)
        if (index >= 0) this.waiting.splice(index, 1)
        signal.removeEventListener('abort', cancel); reject(signal.reason); this.dispatch()
      }
      const enter = () => {
        if (signal.aborted) { cancel(); return }
        signal.removeEventListener('abort', cancel); this.activeRequests++; if (platformWrite) this.activePlatformWrites++
        let released = false
        resolve(() => {
          if (released) return
          released = true; this.activeRequests--; if (platformWrite) this.activePlatformWrites--; this.dispatch()
        })
      }
      const entry = { platformWrite, enter }
      if (signal.aborted) { reject(signal.reason); return }
      this.waiting.push(entry); signal.addEventListener('abort', cancel, { once: true }); this.dispatch()
    })
  }
  private dispatch() {
    // Platform writes serialize within this tab. Reads use the shared request budget.
    while (this.activeRequests < 2) {
      const index = this.waiting.findIndex(entry => !entry.platformWrite || this.activePlatformWrites === 0)
      if (index < 0) return
      this.waiting.splice(index, 1)[0]!.enter()
    }
  }
  subscribeUnauthorized(listener: UnauthorizedListener) {
    this.listeners.add(listener)
    return () => { this.listeners.delete(listener) }
  }
  async request(path: string, options: { method?: 'GET' | 'POST' | 'PUT'; body?: unknown; xlsxBody?: Blob; xmlBody?: File; officialCsvBody?: Blob; officialXlsxBody?: Blob; signal?: AbortSignal; exactNumbers?: boolean; responseType?: 'blob'; binary?: BinaryResponse; timeoutMs?: number; idempotencyKey?: string; intention?: { id: string; branchId?: string } } = {}): Promise<unknown> {
    // Deliberately relative-only: production uses a single HTTPS origin, not a configurable API host.
    if (!/^\/(api|auth|platform)\//.test(path) || path.includes('\\') || /[\r\n]/.test(path)) throw new ApiError(0, 'client.invalid_path')
    if (window.location.protocol !== 'https:') throw new ApiError(0, 'client.https_required')
    const url = new URL(path, window.location.origin)
    if (url.origin !== window.location.origin || !/^\/(api|auth|platform)\//.test(url.pathname)) throw new ApiError(0, 'client.invalid_path')
    const method = options.method ?? 'GET'
    const binary = options.binary
    if (binary && (options.responseType || !Number.isSafeInteger(binary.maxBytes) || binary.maxBytes < 1 || binary.maxBytes > 8 * 1024 * 1024 ||
      !['application/zip', 'application/octet-stream', 'application/json'].includes(binary.mediaType))) throw new ApiError(0, 'client.invalid_request')
    if (options.idempotencyKey !== undefined && (method !== 'POST' || !['/platform/tenants', '/platform/tenants/with-owner'].includes(path) ||
      !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(options.idempotencyKey) ||
      options.idempotencyKey === '00000000-0000-0000-0000-000000000000')) throw new ApiError(0, 'client.invalid_request')
    if (options.intention && (method === 'GET' || !/^[0-9a-f-]{36}$/i.test(options.intention.id) ||
      options.intention.branchId !== undefined && !/^[0-9a-f-]{36}$/i.test(options.intention.branchId))) throw new ApiError(0, 'client.invalid_request')
    if (method === 'GET' && options.body !== undefined) throw new ApiError(0, 'client.invalid_request')
    // B1.6 accepts raw XLSX bytes only, bounded before CSRF or network I/O.
    if (options.xlsxBody !== undefined && (method !== 'POST' || options.body !== undefined || !(options.xlsxBody instanceof Blob) || options.xlsxBody.size < 1 || options.xlsxBody.size > 5 * 1024 * 1024)) throw new ApiError(0, 'client.invalid_request')
    const official = options.officialXlsxBody ?? options.officialCsvBody
    if (options.xmlBody !== undefined && (method !== 'POST' || !url.pathname.endsWith('/supplier-ubl-imports') ||
      options.xlsxBody || official || options.body !== undefined || !(options.xmlBody instanceof File) ||
      options.xmlBody.size < 1 || options.xmlBody.size > 5 * 1024 * 1024 || options.xmlBody.name.length > 180)) throw new ApiError(0, 'client.invalid_request')
    if (official !== undefined && (method !== 'POST' || url.pathname !== '/platform/official-catalog/imports' ||
      options.xlsxBody !== undefined || options.body !== undefined || (options.officialCsvBody !== undefined && options.officialXlsxBody !== undefined) ||
      !(official instanceof Blob) || official.size < 1 || official.size > 16 * 1024 * 1024)) throw new ApiError(0, 'client.invalid_request')
    // Encode before CSRF/network I/O. Never round an unsafe JS number into a request.
    const body = official ?? options.xlsxBody ?? options.xmlBody ?? (options.body === undefined ? undefined : stringifyExactJson(options.body))
    const timeoutMs = options.timeoutMs ?? 15_000
    if (!Number.isInteger(timeoutMs) || timeoutMs < 1000 || timeoutMs > 60_000) throw new ApiError(0, 'client.invalid_request')
    const timeout = AbortSignal.timeout(timeoutMs)
    const signal = options.signal?.aborted ? options.signal : options.signal ? AbortSignal.any([options.signal, timeout]) : timeout
    let sent = false
    let release: (() => void) | undefined
    try {
      const headers = new Headers({ Accept: binary ? binary.mediaType + ', application/problem+json' : options.responseType === 'blob' ? 'application/pdf, application/vnd.openxmlformats-officedocument.spreadsheetml.sheet, application/problem+json' : 'application/json' })
      if (options.idempotencyKey !== undefined) headers.set('Idempotency-Key', options.idempotencyKey)
      if (options.intention) {
        headers.set('Idempotency-Key', options.intention.id)
        if (options.intention.branchId) headers.set('X-MediPOS-Branch', options.intention.branchId)
      }
      if (method !== 'GET') {
        headers.set('X-CSRF-TOKEN', await this.csrf(signal))
        if (options.body !== undefined) headers.set('Content-Type', 'application/json')
        if (options.xmlBody) { headers.set('Content-Type', 'application/xml'); headers.set('X-MediPOS-File-Name', encodeURIComponent(options.xmlBody.name)) }
        if (options.officialCsvBody !== undefined) headers.set('Content-Type', 'text/csv; charset=utf-8')
        if (options.xlsxBody !== undefined || options.officialXlsxBody !== undefined) headers.set('Content-Type', 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')
      }
      let response: Response
      // CSRF acquisition finishes before taking the mutation's slot, avoiding a
      // nested request deadlock. Cancellation while queued never marks a POST sent.
      release = await this.admit(signal, method !== 'GET' && url.pathname.startsWith('/platform/'))
      try {
        sent = true
        response = await this.fetcher(path, {
          method, headers, credentials: 'same-origin', cache: 'no-store', redirect: 'error',
          body, signal,
        })
      } catch (error) {
        if (signal.aborted || error instanceof DOMException && error.name === 'AbortError') throw error
        throw new ApiError(0, method === 'GET' ? 'client.network_error' : 'client.outcome_unknown', undefined, method !== 'GET')
      }
      if (response.status === 401) this.listeners.forEach(listener => listener())
      if (response.status === 204 && response.ok) return undefined
      const delay = response.status === 429 ? response.headers.get('Retry-After') : null
      const retryAfter = delay && /^\d{1,4}$/.test(delay) ? Number(delay) : undefined
      let data: unknown
      try {
        if (response.ok && binary) return await boundedBytes(response, binary, signal)
        if (response.ok && options.responseType === 'blob') {
          const type = response.headers.get('Content-Type')?.split(';')[0]?.trim().toLowerCase()
          if (type !== 'application/pdf' && type !== 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet') throw new Error('media')
          return await response.blob()
        }
        if (!response.headers.get('Content-Type')?.match(/^application\/(json|problem\+json)(;|$)/i)) throw new Error('media')
        data = options.exactNumbers ? parseExactJson(await response.text()) : await response.json()
      } catch (error) {
        if (signal.aborted || error instanceof DOMException && error.name === 'AbortError') throw error
        const uncertain = method !== 'GET' && (response.ok || response.status >= 500)
        throw new ApiError(response.ok ? 0 : response.status, uncertain ? 'client.outcome_unknown' : response.status === 401 ? 'auth.session_required' : 'client.unexpected_response', undefined, uncertain, retryAfter)
      }
      if (!response.ok) {
        const problem = data && typeof data === 'object' ? data as Record<string, unknown> : {}
        const code = typeof problem.code === 'string' && /^[a-z0-9_.]{1,100}$/.test(problem.code) ? problem.code : `http.${response.status}`
        const trace = typeof problem.traceId === 'string' && /^[a-zA-Z0-9_-]{1,100}$/.test(problem.traceId) ? problem.traceId : undefined
        throw new ApiError(response.status, code, trace, method !== 'GET' && (response.status >= 500 || ['operation.in_progress', 'operation.intention_conflict'].includes(code)), retryAfter)
      }
      return data
    } catch (error) {
      if (options.signal?.aborted) {
        if (sent && method !== 'GET') throw new ApiError(0, 'client.outcome_unknown', undefined, true)
        throw error
      }
      if (timeout.aborted) throw new ApiError(0, sent && method !== 'GET' ? 'client.outcome_unknown' : 'client.timeout', undefined, sent && method !== 'GET')
      throw error
    } finally { release?.() }
  }
  async csrf(signal?: AbortSignal): Promise<string> {
    const data = await this.request('/auth/csrf', { signal })
    if (!data || typeof data !== 'object' || !('requestToken' in data) || typeof data.requestToken !== 'string' || !data.requestToken) throw new ApiError(0, 'client.unexpected_response')
    return data.requestToken
  }
  async login(signal?: AbortSignal, invitationTicket?: string) {
    const token = await this.csrf(signal)
    signal?.throwIfAborted()
    // OIDC is a top-level navigation. Fetching the challenge would follow Google's redirect via CORS.
    const form = document.createElement('form')
    form.method = 'POST'; form.action = '/auth/login'; form.hidden = true
    const input = document.createElement('input')
    input.type = 'hidden'; input.name = '__RequestVerificationToken'; input.value = token
    form.append(input)
    if (invitationTicket) {
      const invitation = document.createElement('input')
      invitation.type = 'hidden'; invitation.name = 'invitationTicket'; invitation.value = invitationTicket
      form.append(invitation)
    }
    document.body.append(form)
    try { form.submit() } finally { form.remove() }
  }
}
