import type { QueryClient } from '@tanstack/react-query'
import { invalidateTenantResources, invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'

export function invalidateSupplyReads(client: QueryClient, tenantId: string, branchId?: string) {
  const stockResources = [
    'stock-availability', 'home-dashboard', 'purchase-history', 'product-search',
    'stock', 'inventory-lots', 'inventory-expiring', 'inventory-openings',
  ]
  if (branchId) void invalidateWorkspaceReads(client, tenantId, [branchId], stockResources)
  else void invalidateTenantResources(client, tenantId, [...stockResources, 'stock-movements'])
  void invalidateTenantResources(client, tenantId, [
    'purchase-costs', 'stock-intake-cost', 'purchase-payables', 'catalog-products', 'catalog-detail',
    'pos-products', 'transfers', 'owner-report', 'branch-overview', 'notifications', 'notification-count',
  ])
}
