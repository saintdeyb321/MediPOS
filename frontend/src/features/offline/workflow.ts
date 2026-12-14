import { ApiError, HttpClient } from '../../shared/api/http'
import { checkoutStorageKey, isTransportLoss, legacyConfirmationKey } from '../../shared/api/posOffline'
import { add, commercialLine, commercialMoneyInput, compare, decimalInput, isCommercialMoney, maximumQuantity, zero } from '../../shared/api/decimal'
import type { MediPosService, Workspace } from '../access'
import { cashApi } from '../cash'
import { canonicalJson, payloadHash } from './canonical'
import { offlineApi } from './api'
import type { CatalogItem, EventEnvelope, SalePayloadLine } from './api'
import { priceFor } from '../../shared/api/presentationPricing'
import { authorizeOfflineWrites, leaseValid, offlineStorage, offlineWritesAllowed, scopeKey } from './storage'
import type { OfflineLease, OfflineScope } from './storage'

export function offlineLeaseExpiry(requestStarted: number, serverTime: number, sessionEnd: string, access: Workspace['access']): number {
  const licenseEnd = Date.parse(access.licenseExpiresAt ?? '')
  const shiftEnd = access.role === 'owner' ? Infinity : Date.parse(access.scheduleEndsAtUtc ?? '')
  const lifetime = Math.min(30 * 60_000, Date.parse(sessionEnd) - serverTime, licenseEnd - serverTime, shiftEnd - serverTime)
  if (!Number.isFinite(lifetime) || lifetime <= 0) throw new Error('No hay una vigencia verificada para la contingencia.')
  return requestStarted + lifetime
}

export const preparationRenewalLead = 60_000

export async function prepareOffline(w: Workspace, service: MediPosService, http: HttpClient, signal: AbortSignal, automaticCashId?: string): Promise<OfflineLease> {
  const scope = { userId: w.session.userId, membershipId: w.access.membershipId, tenantId: w.tenantId, branchId: w.branchId }
  const work = async () => {
    if (signal.aborted) throw signal.reason
    const generation = offlineStorage.generation()
    const licenseBlock = offlineStorage.licenseBlock(scope.tenantId)
    const mayCommit = () => !signal.aborted && offlineStorage.generation() === generation && offlineStorage.licenseBlock(scope.tenantId) === licenseBlock
    try {
      if (await offlineStorage.revocation(scope)) throw new Error('Concilia primero la revocación original.')
      return await prepare(w, scope, service, http, signal, mayCommit, automaticCashId)
    } catch (error) {
      if (mayCommit() && error instanceof ApiError && [401, 403, 404].includes(error.status)) await offlineStorage.lock()
      throw error
    }
  }
  if (automaticCashId && !navigator.locks) throw new Error('El navegador no puede coordinar la preparación entre pestañas.')
  return navigator.locks ? navigator.locks.request('medipos-offline-prepare', { signal }, work) : work()
}

async function prepare(w: Workspace, scope: OfflineScope, service: MediPosService, http: HttpClient, signal: AbortSignal,
  mayCommit: () => boolean, automaticCashId?: string): Promise<OfflineLease> {
  if (!('serviceWorker' in navigator) || !navigator.serviceWorker.controller) throw new Error('La PWA aún no controla esta página. Recarga con conexión y comprueba que el navegador permite Service Worker antes de preparar contingencia.')
  const api = offlineApi(http); const old = await offlineStorage.lease()
  if (automaticCashId) await verifyPreparation(w, service, http, signal, automaticCashId)
  const same = old && scopeKey(old) === scopeKey(scope)
  let device = same ? old.device : null
  if (!device) {
    const reserved = await offlineStorage.registration(scope)
    const label = reserved ?? 'MediPOS navegador ' + crypto.randomUUID()
    await offlineStorage.reserveRegistration(scope, label)
    if (reserved) {
      for (let offset = 0; offset < 10000; offset += 100) {
        const page = await api.devices(w, offset, signal); device = page.find(row => row.deviceLabel === label) ?? null
        if (device || page.length < 100) break
      }
      // A missing read cannot disprove an in-flight registration. Do not create with a new label.
      if (!device) throw new Error('El registro original aún no aparece. Vuelve a consultar; no registraremos otro dispositivo a ciegas.')
    } else {
      try { device = await api.register(w, label, signal) }
      catch (error) {
        // Known pre-send/HTTP rejection is distinct from a lost receipt. Only the former releases this intention.
        if (error instanceof ApiError && !error.outcomeUnknown) await offlineStorage.releaseUnsentRegistration(scope, label)
        throw error
      }
    }
  }
  if (device.status !== 'active') throw new ApiError(403, 'sync.device_denied')
  let kind: 'snapshot' | 'changes' = same ? 'changes' : 'snapshot'; let cursor: string | null = same ? old.cursor : null
  let reset = !same; let catalogVersion: 1 | 2 | undefined; let items: CatalogItem[] = []; let resynced = false; let complete = false
  for (let pages = 0; pages < 200; pages++) {
    const page = await api.catalog(w, device.deviceId, kind, cursor, signal)
    if (page.requiresFullResync) {
      if (resynced) throw new Error('El servidor requiere resincronización. No se renovó la contingencia.')
      resynced = true; reset = true; kind = 'snapshot'; cursor = null; items = []; catalogVersion = undefined; continue
    }
    if (page.isFullSnapshot !== (kind === 'snapshot')) throw new ApiError(0, 'client.unexpected_response')
    if (page.schemaVersion !== 1 && page.schemaVersion !== 2 ||
      catalogVersion !== undefined && catalogVersion !== page.schemaVersion ||
      !reset && same && (old.catalogVersion ?? 1) !== page.schemaVersion) throw new ApiError(0, 'client.unexpected_response')
    catalogVersion = page.schemaVersion
    items.push(...page.items); cursor = page.nextCursor
    if (!page.hasMore) { complete = true; break }
  }
  if (!complete || !cursor || signal.aborted) throw new Error('La descarga no terminó. No se sustituyó el catálogo anterior.')
  // Fresh session/access/cash after all pages; cached membership never authorizes a new lease.
  const monotonicStart = performance.now()
  const requestStarted = Date.now()
  const { session, access, cash } = await verifyPreparation(w, service, http, signal, automaticCashId)
  const now = Date.now(); const server = Date.parse(session.serverTimeUtc)
  if (Math.abs(now - server) > 60_000) throw new Error('Corrige la hora del equipo antes de preparar la contingencia.')
  if (same && now < old.lastObservedAt - 1000) throw new Error('Corrige la hora del equipo antes de renovar la contingencia.')
  const deadline = offlineLeaseExpiry(requestStarted, server, session.activityExpiresAtUtc ?? session.expiresAtUtc, access)
  // After taking the lock and confirming current authority, another tab's recent renewal still wins.
  const keep = automaticCashId && same && old.cashSessionId === cash.cashSessionId && leaseValid(old, now) &&
    old.expiresAt - now > preparationRenewalLead
  const expiresAt = keep ? Math.min(old.expiresAt, deadline) : deadline
  if (expiresAt <= now || !mayCommit()) throw new Error('La sesión/licencia ya no permite preparar contingencia.')
  const lease: OfflineLease = { ...scope, device, tenantName: w.tenantName, branchName: w.branch.name, cashSessionId: cash.cashSessionId,
    expiresAt, preparedAt: keep ? old.preparedAt : now, lastObservedAt: same ? Math.max(old.lastObservedAt, now) : now,
    nonce: keep && !reset && items.length === 0 ? old.nonce : crypto.randomUUID(), cursor, catalogVersion }
  await offlineStorage.prepare(lease, items, reset, mayCommit)
  const verifiedFor = Math.min(expiresAt - requestStarted, deadline - requestStarted)
  authorizeOfflineWrites(lease, monotonicStart + verifiedFor)
  return lease
}

async function verifyPreparation(w: Workspace, service: MediPosService, http: HttpClient, signal: AbortSignal, cashId?: string) {
  const session = await service.session(signal)
  if (!session?.expiresAtUtc || !session.serverTimeUtc || session.userId !== w.session.userId)
    throw new ApiError(401, 'auth.session_required')
  const access = await service.access(w.tenantId, w.branchId, signal)
  if (!access.isAllowed || access.context?.membershipId !== w.access.membershipId || access.context.userId !== session.userId ||
    access.context.role !== w.access.role)
    throw new ApiError(403, 'access.context_changed')
  const cash = (await cashApi(http).current(w, signal)).session
  if (!cash || cash.membershipId !== w.access.membershipId || cash.openedByActorId !== session.userId || cashId && cash.cashSessionId !== cashId)
    throw new ApiError(403, 'offline.cash_unverified')
  return { session: { ...session, expiresAtUtc: session.expiresAtUtc, serverTimeUtc: session.serverTimeUtc }, access: access.context, cash }
}

export interface OfflineCartLine { item: CatalogItem; unitId: string; quantity: string; priceKind?: SalePayloadLine['priceKind'] }
export function offlineAmounts(lines: OfflineCartLine[], catalogVersion: 1 | 2 = 1) {
  if (!lines.length || lines.length > 200) throw new Error('Agrega de 1 a 200 líneas.')
  const keys = new Set<string>(); let total = zero
  const payloadLines: SalePayloadLine[] = lines.map(line => {
    const product = line.item.product; const unit = product?.units.find(unit => unit.productUnitId === line.unitId && unit.isActive)
    const quantity = decimalInput(line.quantity, maximumQuantity, 12)
    const priceKind = line.priceKind ?? 'retail'
    const key = line.item.businessProductId + '/' + line.unitId + '/' + priceKind
    if (!product?.isActive || !unit || !quantity || keys.has(key)) throw new Error('Revisa producto, presentación y cantidad; no dupliques una línea.')
    keys.add(key)
    const price = priceFor(priceKind, catalogVersion === 2 ? unit.presentationPrice : undefined, unit.conversionToBase,
      priceKind === 'retail' ? product.retailPrice : product.wholesalePrice)
    if (!price) throw new Error('No hay precio para la presentación y modalidad elegidas.')
    if (!isCommercialMoney(price.amount)) throw new Error('Pide al propietario que revise este precio con hasta dos decimales y actualiza el catálogo.')
    const amounts = commercialLine(quantity, unit.conversionToBase, price.amount, Boolean(price.review))
    if (!amounts) throw new Error('La conversión de cantidad o importe excede la precisión admitida.')
    total = add(total, amounts.total)
    return { businessProductId: product.businessProductId, productUnitId: unit.productUnitId, quantity, conversionToBaseSnapshot: unit.conversionToBase, unitPriceSnapshot: price.amount, priceKind, ...(price.review ? { presentationPriceVersion: price.review.version } : {}) }
  })
  if (!isCommercialMoney(total)) throw new Error('Total fuera del rango admitido.')
  return { lines: payloadLines, total }
}
export async function queueOfflineSale(lease: OfflineLease, lines: OfflineCartLine[], method: string, payment: string, now = Date.now(), conservative = false): Promise<EventEnvelope> {
  if (!leaseValid(lease, now)) throw new Error('La contingencia venció. Reconecta antes de continuar.')
  if (!offlineWritesAllowed(lease)) throw new Error('Reconecta para verificar la vigencia antes de guardar otra venta.')
  if (!['cash', 'yape', 'plin', 'card', 'transfer'].includes(method)) throw new Error('Medio de pago inválido.')
  const amounts = offlineAmounts(lines, lease.catalogVersion ?? 1); const amount = commercialMoneyInput(payment)
  if (!amount || compare(amount, amounts.total) !== 0) throw new Error('El pago debe ser positivo y coincidir exactamente con el total provisional. No se procesa un cobro externo.')
  const payload = canonicalJson({ branchId: lease.branchId, cashSessionId: lease.cashSessionId, lines: amounts.lines, payments: [{ method, amount }], totalAmountSnapshot: amounts.total, monetaryPolicy: 'pen-cents' })
  const at = new Date(now); const lima = new Date(now - 5 * 60 * 60_000).toISOString().slice(0, 10)
  const envelope: EventEnvelope = { eventId: crypto.randomUUID(), deviceId: lease.device.deviceId,
    ...(lease.catalogVersion === 2 ? { eventType: 'offline_sale.v2', schemaVersion: 2 } as const : { eventType: 'offline_sale.v1', schemaVersion: 1 } as const),
    clientOccurredAtUtc: at.toISOString(), clientLocalDate: lima, clientTimeZoneId: 'America/Lima', payload, payloadHash: await payloadHash(payload) }
  await offlineStorage.enqueue(lease, envelope, conservative ? Date.now() : now, conservative ? amounts.lines : undefined, () => offlineWritesAllowed(lease))
  return envelope
}

export async function requireReconciledOutbox(scope: OfflineScope) {
  try {
    if (!(await offlineStorage.outbox(scope, true)).some(row => row.status === 'pending')) return
  } catch { /* Fail closed if this browser cannot read its queue. */ }
  throw new ApiError(0, 'offline.events_pending')
}

// The direct checkout, legacy confirmation and local confirmation share this browser lock.
export async function queuePosOfflineSale(lease: OfflineLease, lines: OfflineCartLine[], method: string, payment: string, service: MediPosService, signal: AbortSignal) {
  const key = checkoutStorageKey(lease.userId, lease.membershipId, lease.tenantId, lease.branchId)
  if (!navigator.locks) throw new Error('El navegador no puede coordinar esta venta entre pestañas.')
  return navigator.locks.request(key, { ifAvailable: true }, async lock => {
    if (!lock || localStorage.getItem(key) !== null || localStorage.getItem(legacyConfirmationKey(key)) !== null)
      throw new Error('Consulta el resultado de la venta original antes de guardar otra.')
    if (signal.aborted) throw signal.reason
    try {
      const session = await service.session(signal)
      if (session?.userId !== lease.userId) await offlineStorage.lock()
    } catch (error) {
      if (!signal.aborted && isTransportLoss(error)) return queueOfflineSale(lease, lines, method, payment, Date.now(), true)
      if (error instanceof ApiError && (error.status === 401 || error.status === 403)) await offlineStorage.lock()
      throw error
    }
    throw new Error('El servidor respondió. Verifica la sesión, el acceso y la caja antes de cobrar.')
  })
}

// One batch at a time per browser when Web Locks is available. Server UUID idempotency also protects multiple tabs.
export async function synchronizeOutbox(scope: OfflineScope, service: MediPosService, http: HttpClient, signal: AbortSignal, manual = false) {
  const work = async () => {
    if (await offlineStorage.revocation(scope)) throw new Error('La revocación original debe conciliarse antes de enviar esta cola.')
    const all = await offlineStorage.outbox(scope, true)
    const eligible = all.filter(row => row.status === 'pending' && (manual || row.attempts < 6 && row.nextAttemptAt <= Date.now()))
    // Drain v1 independently when v2 processing is paused by server configuration.
    const first = eligible.find(row => row.envelope.schemaVersion === 1) ?? eligible[0]; if (!first || signal.aborted) return false
    const session = await service.session(signal)
    if (session?.userId !== scope.userId) { await offlineStorage.lock(); throw new Error('La sincronización requiere la misma cuenta vigente.') }
    const access = await service.access(scope.tenantId, scope.branchId, signal).catch(async (error: unknown) => {
      if (error instanceof ApiError && (error.status === 401 || error.status === 403)) await offlineStorage.lock()
      throw error
    })
    if (!access.isAllowed || access.context?.membershipId !== scope.membershipId || access.context.userId !== scope.userId) {
      await offlineStorage.lock(); throw new Error('La sincronización requiere la misma membresía vigente.')
    }
    if (signal.aborted) return false
    const rows = eligible.filter(row => row.envelope.deviceId === first.envelope.deviceId &&
      row.envelope.schemaVersion === first.envelope.schemaVersion).slice(0, 50)
    try {
      const result = await offlineApi(http).batch(scope, first.envelope.deviceId, rows.map(row => row.envelope), signal)
      await offlineStorage.acknowledge(scope, result.results)
      return true
    } catch (error) {
      const retryAllowed = error instanceof ApiError && (error.status === 0 || error.status === 429 || error.status >= 500)
      await offlineStorage.defer(scope, rows.map(row => row.id), retryAllowed)
      if (error instanceof ApiError && (error.status === 401 || error.status === 403)) await offlineStorage.lock()
      throw error
    }
  }
  if (navigator.locks) return navigator.locks.request('medipos-outbox-sync', { ifAvailable: true }, async lock => lock && !signal.aborted ? work() : false)
  return work()
}
