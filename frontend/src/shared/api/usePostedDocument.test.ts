import { act, renderHook, waitFor } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { ApiError } from './http'
import { usePostedDocument } from './usePostedDocument'

const key = 'test/direct'
const original = '019a0162-0000-7000-8000-000000000041'

afterEach(() => { vi.unstubAllGlobals(); localStorage.clear() })

it('reads the original after remount and preserves its key when the server has no receipt yet', async () => {
  vi.stubGlobal('navigator', { locks: { request: async (_key: string, _options: unknown, work: (lock: object) => Promise<void>) => work({}) } })
  const write = vi.fn().mockRejectedValue(new ApiError(0, 'client.outcome_unknown', undefined, true))
  const recover = vi.fn().mockRejectedValueOnce(new ApiError(404, 'operation.not_observed')).mockResolvedValueOnce({ id: original })
  const first = renderHook(() => usePostedDocument(key, recover, true))
  await act(() => first.result.current.submit(write))
  const request = localStorage.getItem(key)
  expect(request).toBeTruthy()
  first.unmount()

  const reloaded = renderHook(() => usePostedDocument(key, recover, true))
  await waitFor(() => expect(reloaded.result.current.error).toMatchObject({ status: 404 }))
  expect(localStorage.getItem(key)).toBe(request)
  await act(() => reloaded.result.current.submit(write))
  expect(write).toHaveBeenCalledTimes(1)
  await act(() => reloaded.result.current.recover())
  expect(recover.mock.calls.map(call => call[0])).toEqual([request, request])
  expect(reloaded.result.current.verified).toBe(original)
  const visit = vi.fn()
  await act(() => reloaded.result.current.open(visit))
  expect(visit).toHaveBeenCalledExactlyOnceWith(original)
  expect(localStorage.getItem(key)).toBeNull()
})

it('serializes two submitters and keeps the original intention until its document is opened', async () => {
  let held = false
  vi.stubGlobal('navigator', { locks: { request: async (_key: string, _options: unknown, work: (lock: object | null) => Promise<void>) => {
    if (held) return work(null)
    held = true
    try { await work({}) } finally { held = false }
  } } })
  const recover = vi.fn()
  const first = renderHook(() => usePostedDocument(key, recover, true))
  const second = renderHook(() => usePostedDocument(key, recover, true))
  let resolveResponse!: (result: { id: string }) => void
  const response = new Promise<{ id: string }>(resolve => { resolveResponse = resolve })
  const write = vi.fn(() => response)
  let running: Promise<void>
  act(() => { running = first.result.current.submit(write) })
  await act(() => second.result.current.submit(write))
  expect(write).toHaveBeenCalledTimes(1)
  const requestId = localStorage.getItem(key)
  expect(requestId).toBeTruthy()
  await act(async () => { resolveResponse({ id: original }); await running })
  await act(() => second.result.current.submit(write))
  expect(write).toHaveBeenCalledTimes(1)
  expect(localStorage.getItem(key)).toBe(requestId)
  expect(recover).not.toHaveBeenCalled()
})

it('keeps the receipt if the workspace unmounts before navigation takes the lock', async () => {
  localStorage.setItem(key, original)
  const recover = vi.fn().mockResolvedValue({ id: original })
  const request = vi.fn().mockImplementation(async (_key: string, _options: unknown, work: (lock: object) => void) => work({}))
  vi.stubGlobal('navigator', { locks: { request } })
  const mounted = renderHook(() => usePostedDocument(key, recover, true))
  await waitFor(() => expect(mounted.result.current.verified).toBe(original))

  let grant!: () => void
  request.mockImplementationOnce((_key: string, _options: unknown, work: (lock: object) => void) =>
    new Promise<void>(resolve => { grant = () => { work({}); resolve() } }))
  const visit = vi.fn()
  const opening = mounted.result.current.open(visit)
  mounted.unmount()
  grant()
  await opening
  expect(visit).not.toHaveBeenCalled()
  expect(localStorage.getItem(key)).toBe(original)
})
