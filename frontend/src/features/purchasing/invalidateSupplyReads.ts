import type { QueryClient } from '@tanstack/react-query'
import { invalidateTenantResources, invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'

export function invalidateSupplyReads(client: QueryClient, tenantId: string, branchId: string) {
  void invalidateWorkspaceReads(client, tenantId, [branchId], [
    'stock-availability', 'home-dashboard', 'purchase-history', 'product-search',
    'stock', 'inventory-lots', 'inventory-expiring', 'inventory-openings',
  ])
  void invalidateTenantResources(client, tenantId, [
    'purchase-costs', 'purchase-payables', 'catalog-products', 'catalog-detail',
    'pos-products', 'transfers', 'owner-report', 'branch-overview',
  ])
}
