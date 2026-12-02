import { useSyncExternalStore } from 'react'

function subscribe(listener: () => void) {
  window.addEventListener('online', listener)
  window.addEventListener('offline', listener)
  return () => {
    window.removeEventListener('online', listener)
    window.removeEventListener('offline', listener)
  }
}

// Connectivity is a UI hint; the server still verifies authority and confirms sync.
export function useOnlineStatus() {
  return useSyncExternalStore(subscribe, () => navigator.onLine, () => false)
}
