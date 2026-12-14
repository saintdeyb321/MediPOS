import { IDBFactory } from 'fake-indexeddb'
import { beforeEach, expect, it, vi } from 'vitest'
import { JsonNumber, parseExactJson, stringifyExactJson } from '../../shared/api/exactJson'
import { offlineLeaseExpiry, offlineAmounts, prepareOffline, queueOfflineSale, synchronizeOutbox } from './workflow'
import { authorizeOfflineWrites, blockOfflineTenant, offlineStorage, offlineWritesAllowed } from './storage'
import { envelope, id, item, lease } from './offline.test.support'
import { HttpClient } from '../../shared/api/http'
import { createMediPosService } from '../access'
import { workspace } from '../../test/operations'

it('bounds offline authority by the verified shift, license, session and elapsed verification time', () => {
  const start = Date.parse('2026-10-06T12:00:00Z')
  const after = (minutes: number) => new Date(start + minutes * 60_000).toISOString()
  const access = { ...workspace.access, role: 'cashier' as const, scheduleEndsAtUtc: after(2), licenseExpiresAt: after(20) }
  expect(offlineLeaseExpiry(start, start, after(30), access)).toBe(start + 120_000)
  expect(() => offlineLeaseExpiry(start, start, after(30), { ...access, scheduleEndsAtUtc: undefined })).toThrow()
  expect(offlineLeaseExpiry(start, start, after(30), { ...access, role: 'owner' })).toBe(start + 20 * 60_000)
  expect(offlineLeaseExpiry(start, start, after(1), access)).toBe(start + 60_000)
})

beforeEach(() => vi.stubGlobal('indexedDB', new IDBFactory()))
it('uses exact conversion and ToEven line rounding while treating stock as advisory', async () => {
  const l = lease(); const p = item(undefined, '2.12')
  await offlineStorage.prepare(l, [p], true)
  authorizeOfflineWrites(l, performance.now() + 60_000)
  const lines = [{ item: p, unitId: id(9), quantity: '0.125' }]
  expect(offlineAmounts(lines).total.literal).toBe('0.26')
  const e = await queueOfflineSale(l, lines, 'cash', '0.26', l.preparedAt)
  const body = parseExactJson(e.payload) as { totalAmountSnapshot: JsonNumber; monetaryPolicy: string }
  expect(body.totalAmountSnapshot.literal).toBe('26e-2'); expect(e.payloadHash).toMatch(/^[a-f0-9]{64}$/)
  expect(body.monetaryPolicy).toBe('pen-cents')
  expect((await offlineStorage.outbox(l))[0]?.status).toBe('pending')
  await expect(queueOfflineSale(l, lines, 'cash', '0.27')).rejects.toThrow(/coincidir/)
  await expect(queueOfflineSale(l, lines, 'cash', '0.26', l.expiresAt)).rejects.toThrow(/venció/)
  p.product!.retailPrice = new JsonNumber('0.00025')
  await expect(queueOfflineSale(l, lines, 'cash', '0.26')).rejects.toThrow(/propietario/)
  p.product!.retailPrice = new JsonNumber('0')
  await expect(queueOfflineSale(l, lines, 'cash', '0')).rejects.toThrow(/positivo/)
})
it('blocks new offline sales at the verified deadline even if the wall clock is still before expiry', async () => {
  const l = lease()
  const original = envelope()
  await offlineStorage.prepare(l, [], true)
  await offlineStorage.enqueue(l, original)
  const line = { item: item(undefined, '2.12'), unitId: id(9), quantity: '1' }
  await expect(queueOfflineSale(l, [line], 'cash', '2.12', l.preparedAt)).rejects.toThrow(/verificar la vigencia/)
  const time = vi.spyOn(performance, 'now').mockReturnValue(100)
  try {
    authorizeOfflineWrites(l, 200)
    time.mockReturnValue(200)
    await expect(queueOfflineSale(l, [line], 'cash', '2.12', l.preparedAt)).rejects.toThrow(/verificar la vigencia/)
    expect((await offlineStorage.outbox(l, true)).map(row => row.envelope)).toEqual([original])
  } finally { time.mockRestore() }
})
it('invalidates a known restriction for its botica and preserves the preparation of another botica', async () => {
  const l = lease()
  await offlineStorage.prepare(l, [], true)
  authorizeOfflineWrites(l, performance.now() + 20_000)
  blockOfflineTenant(id(81))
  expect(offlineWritesAllowed(l)).toBe(true)
  blockOfflineTenant(l.tenantId)
  expect(offlineWritesAllowed(l)).toBe(false)
  authorizeOfflineWrites(l, performance.now() + 20_000)
  expect(offlineWritesAllowed(l)).toBe(true)
})
it('rejects duplicate lines and inexact base conversions', () => {
  const line = { item: item(undefined, '2.12'), unitId: id(9), quantity: '1' }
  expect(() => offlineAmounts([line, line])).toThrow(/dupliques/)
  line.item.product!.units[0]!.conversionToBase = new JsonNumber('0.000000000001')
  expect(() => offlineAmounts([{ ...line, quantity: '0.000000000001' }])).toThrow(/precisión/)
})
it('does not send pending writes after a real-session denial or under another user', async () => {
  const l = lease(); await offlineStorage.prepare(l, [], true); await offlineStorage.enqueue(l, envelope())
  const fetcher = vi.fn<typeof fetch>().mockImplementation(async () => new Response('{"code":"auth.session_required"}', { status: 401, headers: { 'Content-Type': 'application/json' } }))
  const http = new HttpClient(fetcher); const service = createMediPosService(http)
  await expect(synchronizeOutbox(l, service, http, new AbortController().signal)).rejects.toBeDefined()
  expect(fetcher.mock.calls.filter(([, init]) => init?.method === 'POST')).toHaveLength(0)
  expect((await offlineStorage.outbox(l, true))[0]?.status).toBe('pending')
})
it('replays the original event and payload after a lost batch response', async () => {
  const l = lease(); const e = envelope(); await offlineStorage.prepare(l, [], true); await offlineStorage.enqueue(l, e)
  const sent: Array<{ events: unknown[]; batchRequestId: string }> = []; const time = new Date().toISOString()
  const fetcher = vi.fn<typeof fetch>().mockImplementation(async (path, init) => {
    if (String(path) === '/auth/csrf') return Response.json({ requestToken: 'unit-csrf' })
    expect(init?.method).toBe('POST'); sent.push(JSON.parse(String(init?.body)))
    if (sent.length === 1) throw new TypeError('Synthetic lost response')
    return Response.json({ protocolVersion: 1, deviceId: l.device.deviceId, serverReceivedAtUtc: time,
      results: [{ eventId: e.eventId, status: 'accepted', resultCode: 'sync.sale_accepted', receiptId: id(12), resultReferenceId: id(13), receivedAtUtc: time, processedAtUtc: time, isReplay: true, retryable: false }],
      pendingCount: 0, acceptedCount: 1, conflictCount: 0, rejectedCount: 0 })
  })
  const http = new HttpClient(fetcher); const service = createMediPosService(http)
  vi.spyOn(service, 'session').mockResolvedValue({ userId: l.userId })
  vi.spyOn(service, 'access').mockResolvedValue({ isAllowed: true, code: 'access.allowed', context: { ...workspace.access, userId: l.userId, tenantId: l.tenantId, branchId: l.branchId, membershipId: l.membershipId } })
  const signal = new AbortController().signal
  await expect(synchronizeOutbox(l, service, http, signal, true)).rejects.toMatchObject({ outcomeUnknown: true })
  expect((await offlineStorage.outbox(l))[0]).toMatchObject({ status: 'pending', envelope: e })
  await expect(synchronizeOutbox(l, service, http, signal, true)).resolves.toBe(true)
  expect(sent.map(batch => batch.events)).toEqual([[e], [e]])
  expect(sent[0]?.batchRequestId).not.toBe(sent[1]?.batchRequestId) // Transport tracing only.
  expect((await offlineStorage.outbox(l))[0]).toMatchObject({ status: 'accepted', envelope: e })
})

it('keeps paused v2 pending without rewriting its hash or blocking v1', async () => {
  const l = { ...lease(), catalogVersion: 2 as const }
  const product = item()
  const unit = product.product!.units[0]!
  unit.conversionToBase = new JsonNumber('10.125')
  unit.presentationPrice = { version: 17, retail: new JsonNumber('1.12'), wholesaleMode: 'unavailable', wholesale: null }
  await offlineStorage.prepare(l, [product], true)
  authorizeOfflineWrites(l, performance.now() + 60_000)
  const cached = (await offlineStorage.catalog(l))[0]!
  const v2 = await queueOfflineSale(l, [{ item: cached, unitId: id(9), quantity: '2' }], 'cash', '2.24', l.preparedAt)
  expect(v2.schemaVersion).toBe(2)
  const body = parseExactJson(v2.payload) as { lines: { presentationPriceVersion: JsonNumber }[]; totalAmountSnapshot: JsonNumber }
  expect(body.lines[0]!.presentationPriceVersion.literal).toBe('17e0')
  expect(body.totalAmountSnapshot.literal).toBe('224e-2')
  const v1 = envelope()
  await offlineStorage.enqueue(l, v1)

  const sent: unknown[][] = []
  const fetcher = vi.fn<typeof fetch>().mockImplementation(async (path, init) => {
    if (String(path) === '/auth/csrf') return Response.json({ requestToken: 'unit-csrf' })
    const { events } = JSON.parse(String(init?.body))
    sent.push(events)
    if (events[0].schemaVersion === 2) return Response.json({ code: 'sync.pricing_unavailable' }, { status: 409 })
    return Response.json({ protocolVersion: 1, deviceId: l.device.deviceId, serverReceivedAtUtc: new Date().toISOString(),
      results: [{ eventId: v1.eventId, status: 'accepted', resultCode: 'sync.sale_accepted', receiptId: id(12), resultReferenceId: id(13),
        receivedAtUtc: new Date().toISOString(), processedAtUtc: new Date().toISOString(), isReplay: true, retryable: false }],
      pendingCount: 0, acceptedCount: 1, conflictCount: 0, rejectedCount: 0 })
  })
  const http = new HttpClient(fetcher); const service = createMediPosService(http)
  vi.spyOn(service, 'session').mockResolvedValue({ userId: l.userId })
  vi.spyOn(service, 'access').mockResolvedValue({ isAllowed: true, code: 'access.allowed', context: { ...workspace.access, userId: l.userId, tenantId: l.tenantId, branchId: l.branchId, membershipId: l.membershipId } })
  const signal = new AbortController().signal
  await expect(synchronizeOutbox(l, service, http, signal, true)).resolves.toBe(true)
  await expect(synchronizeOutbox(l, service, http, signal, true)).rejects.toMatchObject({ status: 409, code: 'sync.pricing_unavailable' })
  expect(sent).toEqual([[v1], [v2]])
  const rows = await offlineStorage.outbox(l)
  expect(rows.find(row => row.id === v2.eventId)).toMatchObject({ status: 'pending', envelope: v2 })
  expect(rows.find(row => row.id === v1.eventId)).toMatchObject({ status: 'accepted', envelope: v1 })
})

function preparationFixture(expiresIn = 180_000, catalogVersion: 1 | 2 = 1) {
  const now = Date.now()
  const scope = { userId: workspace.session.userId, membershipId: workspace.access.membershipId,
    tenantId: workspace.tenantId, branchId: workspace.branchId }
  const prior = { ...lease(), ...scope, expiresAt: now + expiresIn, catalogVersion, device: { ...lease().device, branchId: scope.branchId } }
  const list = vi.fn((path: string) => {
    if (!path.includes('/catalog/')) throw new Error('Unexpected request')
    return { schemaVersion: catalogVersion, items: [item('3')], nextCursor: 'next' as string | null, isFullSnapshot: false, requiresFullResync: false }
  })
  const http = new HttpClient(async path => {
    if (String(path).endsWith('/cash-sessions/current')) return Response.json({ session: { ...scope, cashSessionId: prior.cashSessionId,
      openedByActorId: scope.userId, openingAmount: 0, openedAt: new Date(now).toISOString() } })
    return new Response(stringifyExactJson({ branchId: scope.branchId, serverGeneratedAtUtc: new Date(now).toISOString(),
      stockAsOfUtc: new Date(now).toISOString(), hasMore: false, resultCode: null, stockIsAdvisory: true, ...list(String(path)) }), { headers: { 'Content-Type': 'application/json' } })
  })
  const service = createMediPosService(http)
  vi.spyOn(service, 'session').mockImplementation(async () => ({ userId: scope.userId,
    expiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(), serverTimeUtc: new Date().toISOString() }))
  vi.spyOn(service, 'access').mockResolvedValue({ isAllowed: true, code: 'access.allowed', context: {
    ...workspace.access, scheduleEndsAtUtc: new Date(now + 3_600_000).toISOString(),
    licenseExpiresAt: new Date(now + 3_600_000).toISOString(),
  } })
  vi.stubGlobal('navigator', Object.assign(Object.create(navigator), {
    locks: { request: async (_key: string, _options: unknown, run: () => Promise<unknown>) => run() },
    serviceWorker: { controller: {} },
  }))
  return { prior, http, service, list, prepare: (online = prior.cashSessionId) => prepareOffline(workspace, service, http, new AbortController().signal, online) }
}

it('applies incremental rows and cursor to a current lease while preserving its deadline and outbox', async () => {
  const { prior, prepare } = preparationFixture()
  try {
    await offlineStorage.prepare(prior, [item('2')], true)
    const event = { ...envelope(), deviceId: prior.device.deviceId }
    await offlineStorage.enqueue(prior, event)
    const next = await prepare()
    expect(next.expiresAt).toBe(prior.expiresAt)
    expect(next.cursor).toBe('next')
    expect((await offlineStorage.catalog(next))[0]?.version.literal).toBe('3')
    expect((await offlineStorage.outbox(next))[0]?.envelope).toEqual(event)
  } finally { vi.unstubAllGlobals() }
})

it('renews an expiring lease only after current server authorization', async () => {
  const { prior, prepare, service } = preparationFixture(20_000)
  try {
    await offlineStorage.prepare(prior, [item('2')], true)
    const next = await prepare()
    expect(next.expiresAt).toBeGreaterThan(prior.expiresAt)
    expect(next.expiresAt - next.preparedAt).toBeLessThanOrEqual(30 * 60_000)
    expect(next.device.deviceId).toBe(prior.device.deviceId)
    expect(service.session).toHaveBeenCalled()
    vi.mocked(service.session).mockResolvedValue(null)
    await expect(prepare()).rejects.toMatchObject({ status: 401 })
    expect(await offlineStorage.lease()).toBeNull()
  } finally { vi.unstubAllGlobals() }
})

it('rebuilds the negotiated v2 snapshot from a v1 cursor without rewriting the queued envelope', async () => {
  const { prior, prepare, list } = preparationFixture()
  try {
    await offlineStorage.prepare(prior, [item('20')], true)
    const event = { ...envelope(), deviceId: prior.device.deviceId }
    await offlineStorage.enqueue(prior, event)
    list.mockImplementation(path => path.includes('/changes?')
      ? { schemaVersion: 2, items: [], nextCursor: null, isFullSnapshot: false, requiresFullResync: true }
      : { schemaVersion: 2, items: [item('22')], nextCursor: 'v2', isFullSnapshot: true, requiresFullResync: false })
    const next = await prepare()
    expect(list.mock.calls.map(([path]) => path.includes('/changes?'))).toEqual([true, false])
    expect(next).toMatchObject({ cursor: 'v2', catalogVersion: 2, expiresAt: prior.expiresAt })
    expect(next.nonce).not.toBe(prior.nonce)
    expect((await offlineStorage.catalog(next))[0]?.version.literal).toBe('22')
    expect((await offlineStorage.outbox(next))[0]?.envelope).toEqual(event)
    await expect(offlineStorage.catalog(prior)).rejects.toThrow()
  } finally { vi.unstubAllGlobals() }
})

it('rejects a changed cash session and preserves the event under its original scope', async () => {
  const { prior, prepare } = preparationFixture()
  try {
    await offlineStorage.prepare(prior, [item('2')], true)
    const event = { ...envelope(), deviceId: prior.device.deviceId }
    await offlineStorage.enqueue(prior, event)
    await expect(prepare(id(91))).rejects.toMatchObject({ status: 403, code: 'offline.cash_unverified' })
    expect(await offlineStorage.lease()).toBeNull()
    expect((await offlineStorage.outbox(prior, true))[0]?.envelope).toEqual(event)
  } finally { vi.unstubAllGlobals() }
})

it('leaves the prior deadline in force if the server or the local clock cannot revalidate it', async () => {
  const { prior, prepare, service } = preparationFixture(20_000)
  const event = { ...envelope(), deviceId: prior.device.deviceId }
  try {
    await offlineStorage.prepare(prior, [item('2')], true)
    await offlineStorage.enqueue(prior, event)
    vi.mocked(service.session).mockRejectedValueOnce(new Error('Transport unavailable'))
    await expect(prepare()).rejects.toThrow(/unavailable/)
    expect((await offlineStorage.lease())?.expiresAt).toBe(prior.expiresAt)
    await offlineStorage.touch(prior, Date.now() + 5000)
    await expect(prepare()).rejects.toThrow(/hora/)
    expect((await offlineStorage.lease())?.expiresAt).toBe(prior.expiresAt)
    expect((await offlineStorage.outbox(prior, true))[0]?.envelope).toEqual(event)
  } finally { vi.unstubAllGlobals() }
})
