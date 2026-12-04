import { useEffect, useEffectEvent } from 'react'

export function useDebouncedCommit(draft: string, current: string, apply: () => void, enabled = true) {
  const commit = useEffectEvent(apply)
  useEffect(() => {
    if (!enabled || draft === current) return
    const timer = window.setTimeout(() => commit(), 280)
    return () => window.clearTimeout(timer)
  }, [draft, current, enabled])
}
