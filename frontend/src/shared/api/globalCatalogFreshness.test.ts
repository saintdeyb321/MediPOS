import { waitFor } from '@testing-library/react'
import { QueryClient } from '@tanstack/react-query'
import { expect, it } from 'vitest'
import { globalCatalogPublished, subscribeToGlobalCatalog } from './globalCatalogFreshness'

it('signals other tabs to revalidate only global catalog data without sharing query results', async () => {
  const publishingTab = new QueryClient()
  const readingTab = new QueryClient()
  const platform = ['platform', 'admin-identity', 'global-products', '', 50]
  const publications = ['official-catalog', 'admin-identity', 'publications']
  const owner = ['tenant', 'business', 'branch', 'catalog-global', 'owner-identity']
  const inventory = ['tenant', 'business', 'branch', 'stock', 'owner-identity']
  publishingTab.setQueryData(platform, ['Admin-owned cache'])
  publishingTab.setQueryData(publications, ['Previously published'])
  readingTab.setQueryData(owner, ['Owner-owned cache'])
  readingTab.setQueryData(inventory, ['Tenant stock'])
  const stopPublishingTab = subscribeToGlobalCatalog(publishingTab)
  const stopReadingTab = subscribeToGlobalCatalog(readingTab)
  try {
    await globalCatalogPublished(publishingTab)
    expect(publishingTab.getQueryState(platform)?.isInvalidated).toBe(true)
    expect(publishingTab.getQueryState(publications)?.isInvalidated).toBe(true)
    await waitFor(() => expect(readingTab.getQueryState(owner)?.isInvalidated).toBe(true))
    expect(readingTab.getQueryData(owner)).toEqual(['Owner-owned cache'])
    expect(readingTab.getQueryData(platform)).toBeUndefined()
    expect(readingTab.getQueryState(inventory)?.isInvalidated).toBe(false)
  } finally {
    stopPublishingTab?.(); stopReadingTab?.()
    publishingTab.clear(); readingTab.clear()
  }
})
