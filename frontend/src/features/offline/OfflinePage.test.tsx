import 'fake-indexeddb/auto'
import { fireEvent, screen, waitFor } from '@testing-library/react'
import { afterEach, expect, it } from 'vitest'
import { id, json, mountOperation, operationServer, time, workspace } from '../../test/operations'
import { OfflinePage } from './OfflinePage'

const conflictId = id(208)
const scopeKey = 'medipos-conflict-v1/' + [workspace.session.userId, workspace.access.membershipId, workspace.tenantId, workspace.branchId].join('/')
const open = {
  id: conflictId, syncEventId: id(202), clientEventId: id(203), deviceId: id(204), branchId: workspace.branchId,
  conflictType: 'sale', conflictCode: 'synthetic_conflict', status: 'open', clientOccurredAtUtc: time,
  clientLocalDate: '2026-01-01', clientTimeZoneId: 'America/Lima', receivedAtUtc: time, detectedAtUtc: time,
  processedAtUtc: null, resolvedAtUtc: null, resolvedByMembershipId: null, resolutionCode: null,
  resolutionNote: null, lines: [],
}
const resolved = { ...open, status: 'resolved', resolvedAtUtc: time, resolvedByMembershipId: workspace.access.membershipId, resolutionCode: 'reviewed_no_posting' }
afterEach(() => sessionStorage.removeItem(scopeKey))

it('persists before sending, recovers the exact conflicted record through reload and never resends', async () => {
  const fake = operationServer()
  const respond = fake.fetcher.getMockImplementation()!
  let found = false
  fake.fetcher.mockImplementation(async (route, init) => {
    const path = String(route)
    if (path.endsWith('/resolve')) {
      expect(sessionStorage.getItem(scopeKey)).toBe(conflictId)
      throw new TypeError('Synthetic lost response')
    }
    if (path.includes('/sync/conflicts?')) return json({
      items: path.includes('status=open') ? [open] : found ? [resolved] : [{ ...resolved, id: id(209) }],
      offset: 0, limit: 20, hasMore: false,
    })
    return respond(route, init)
  })
  const first = mountOperation(fake, <OfflinePage />)
  fireEvent.change(await screen.findByRole('textbox', { name: 'Nota de revisión del conflicto' }), { target: { value: 'Revisión sintética' } })
  fireEvent.click(screen.getByRole('checkbox', { name: /Revisé el conflicto/ }))
  const send = screen.getByRole('button', { name: 'Resolver conflicto' })
  fireEvent.click(send)
  fireEvent.click(send)
  await screen.findByText(/Consulta el conflicto original en Resueltos/)
  expect(fake.writes()).toHaveLength(1)
  first.unmount()

  mountOperation(fake, <OfflinePage />)
  await screen.findByRole('heading', { name: 'synthetic_conflict · Resuelto' })
  expect(screen.queryByRole('button', { name: 'Conciliar el conflicto original' })).not.toBeInTheDocument()
  expect(sessionStorage.getItem(scopeKey)).toBe(conflictId)
  found = true
  fireEvent.click(screen.getByRole('button', { name: 'Consultar conflictos originales' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Conciliar el conflicto original' }))
  expect(sessionStorage.getItem(scopeKey)).toBeNull()
  expect(fake.writes()).toHaveLength(1)
})

it('keeps the reference and denies reconciliation if fresh conflict reads are forbidden', async () => {
  sessionStorage.setItem(scopeKey, conflictId)
  const fake = operationServer()
  fake.fetcher.mockImplementation(async () => json({ code: 'access.role_denied' }, 403))
  mountOperation(fake, <OfflinePage />)
  await screen.findByRole('heading', { name: 'No pudimos consultar conflictos' })
  await waitFor(() => expect(fake.fetcher).toHaveBeenCalledTimes(1))
  expect(screen.queryByRole('button', { name: 'Conciliar el conflicto original' })).not.toBeInTheDocument()
  expect(sessionStorage.getItem(scopeKey)).toBe(conflictId)
  expect(fake.writes()).toHaveLength(0)
})
