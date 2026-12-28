import { useCallback, useEffect, useEffectEvent, useRef, useState, useSyncExternalStore } from 'react'
import { ApiError } from './http'
import { uuid } from './contracts'

type Submit = (requestId: string, signal: AbortSignal) => Promise<{ id: string }>

// Only the original request key survives reload. Web Locks serialize reservation across same-origin tabs.
export function usePostedDocument(storageKey: string, recover: Submit, connected: boolean, recoverAfterUncertainWrite = false) {
  const subscribe = useCallback((notify: () => void) => {
    const changed = (event: StorageEvent) => { if (!event.key || event.key === storageKey) notify() }
    window.addEventListener('storage', changed)
    return () => window.removeEventListener('storage', changed)
  }, [storageKey])
  const snapshot = useCallback(() => {
    try { return localStorage.getItem(storageKey) } catch { return 'storage-unavailable' }
  }, [storageKey])
  const pending = useSyncExternalStore(subscribe, snapshot)
  const [result, setResult] = useState<{ requestId: string; id: string } | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const active = useRef<AbortController | null>(null)
  useEffect(() => () => {
    active.current?.abort()
    active.current = null
  }, [storageKey])

  function update(value: string | null) {
    if (value === null) localStorage.removeItem(storageKey)
    else localStorage.setItem(storageKey, value)
    window.dispatchEvent(new StorageEvent('storage', { key: storageKey }))
  }
  async function run(write?: Submit) {
    if (active.current) return
    const controller = new AbortController()
    active.current = controller
    setBusy(true); setError(null)
    try {
      if (!navigator.locks) throw new Error('El navegador no permite coordinar la operación entre pestañas.')
      await navigator.locks.request(storageKey, { ifAvailable: true }, async lock => {
        if (!lock) throw new Error('La misma operación está en curso en otra pestaña.')
        if (controller.signal.aborted) return
        const previous = localStorage.getItem(storageKey)
        if (write && previous !== null) throw new Error('Consulta el resultado de la operación original.')
        if (!write && !previous) return
        const requestId = previous === null ? crypto.randomUUID() : uuid(previous)
        if (write) update(requestId)
        try {
          const posted = await (write ?? recover)(requestId, controller.signal)
          if (!controller.signal.aborted) setResult({ requestId, id: uuid(posted.id) })
        } catch (failure) {
          if (write && !controller.signal.aborted && snapshot() === requestId) {
            if (failure instanceof ApiError && !failure.outcomeUnknown) update(null)
            else if (recoverAfterUncertainWrite) {
              try {
                const posted = await recover(requestId, controller.signal)
                if (!controller.signal.aborted) setResult({ requestId, id: uuid(posted.id) })
                return
              } catch {
                // Keep the original request reserved until its receipt can be verified.
              }
            }
          }
          throw failure
        }
      })
    } catch (failure) { if (!controller.signal.aborted) setError(failure) }
    finally {
      if (active.current === controller) {
        active.current = null
        if (!controller.signal.aborted) setBusy(false)
      }
    }
  }
  const recoverOnEntry = useEffectEvent(() => {
    const request = snapshot()
    if (request && request !== 'storage-unavailable') void run()
  })
  useEffect(() => {
    if (!connected) return
    let current = true
    // Defer the read until the committed mount survives StrictMode's setup/cleanup cycle.
    queueMicrotask(() => { if (current) recoverOnEntry() })
    return () => { current = false }
  }, [connected, storageKey])

  const verified = pending && result?.requestId === pending ? result.id : null
  async function open(visit: (id: string) => void) {
    if (!verified || active.current) return
    const controller = new AbortController()
    active.current = controller
    try {
      await navigator.locks.request(storageKey, { ifAvailable: true }, lock => {
        if (controller.signal.aborted || snapshot() !== pending) return
        if (!lock) throw new Error('La misma operación está en curso en otra pestaña.')
        visit(verified)
        update(null)
        setResult(null)
        setError(null)
      })
    } catch (failure) { if (!controller.signal.aborted) setError(failure) }
    finally { if (active.current === controller) active.current = null }
  }
  return { busy, pending, verified, error, submit: (write: Submit) => run(write), recover: () => run(), open }
}
