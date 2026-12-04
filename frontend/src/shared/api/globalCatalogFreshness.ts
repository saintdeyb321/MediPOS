import type { QueryClient } from '@tanstack/react-query'

const channelName = 'medipos-global-catalog'
const listeners = new WeakMap<QueryClient, BroadcastChannel>()

function invalidate(client: QueryClient) {
  return client.invalidateQueries({ predicate: ({ queryKey: key }) =>
    key[0] === 'platform' && key[2] === 'global-products' ||
    key[0] === 'official-catalog' && key[2] === 'publications' ||
    key[0] === 'tenant' && key[3] === 'catalog-global' })
}

function openChannel() {
  try { return typeof BroadcastChannel === 'undefined' ? undefined : new BroadcastChannel(channelName) }
  catch { return undefined }
}

export function subscribeToGlobalCatalog(client: QueryClient) {
  const channel = openChannel()
  if (!channel) return
  listeners.set(client, channel)
  channel.onmessage = event => { if (event.data === 'published') void invalidate(client) }
  return () => { listeners.delete(client); channel.close() }
}

export function globalCatalogPublished(client: QueryClient) {
  const pendingReads = invalidate(client)
  // Send only a freshness signal. Each tab reads again under its own active session.
  try { listeners.get(client)?.postMessage('published') }
  catch { /* Tabs still revalidate their own queries on focus or reconnect. */ }
  return pendingReads
}
