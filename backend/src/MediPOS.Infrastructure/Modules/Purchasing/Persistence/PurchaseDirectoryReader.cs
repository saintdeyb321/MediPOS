using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.Purchasing.CreateSupplier;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence;

internal sealed class PurchaseDirectoryReader(MediPosDbContext context, IPurchaseDistributionStore distribution) : IPurchaseDirectoryReader, IPurchaseCostReader
{
    public async Task<IReadOnlyList<PurchaseCostObservation>> ReadAsync(Guid tenantId, Guid[] products, Guid? supplierId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await context.Database.SqlQuery<PurchaseCostObservation>($"""
            SELECT DISTINCT ON (l.business_product_id)
                l.business_product_id AS "ProductId", p.id AS "PurchaseId", p.commercial_date AS "CommercialDate",
                p.confirmed_at AS "ConfirmedAt", p.supplier_id AS "SupplierId", p.supplier_name_snapshot AS "SupplierName",
                l.unit_name_snapshot AS "UnitName", l.unit_cost AS "UnitCost", l.conversion_to_base_snapshot AS "ConversionToBase"
            FROM public.purchase_lines l
            JOIN public.purchases p ON p.tenant_id = l.tenant_id AND p.id = l.purchase_id
            WHERE p.tenant_id = {tenantId} AND p.status = 'confirmed' AND l.net_cost_confirmed
                AND l.business_product_id = ANY({products}) AND ({supplierId.HasValue} = false OR p.supplier_id = CAST({supplierId} AS uuid))
            ORDER BY l.business_product_id, p.commercial_date DESC NULLS LAST, p.confirmed_at DESC, p.id DESC, l.id DESC
            """).ToArrayAsync(token).ConfigureAwait(false);
    }
    public async Task<IReadOnlyList<PurchaseCostObservation>> HistoryAsync(Guid tenantId, Guid productId, int offset, Guid? supplierId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await (from line in context.PurchaseLines.AsNoTracking()
                      join purchase in context.Purchases.AsNoTracking()
                          on new { line.TenantId, Id = line.PurchaseId } equals new { purchase.TenantId, purchase.Id }
                      where line.TenantId == tenantId && line.BusinessProductId == productId
                          && (!supplierId.HasValue || purchase.SupplierId == supplierId)
                          && line.NetCostConfirmed && purchase.Status == PurchaseStatus.Confirmed && purchase.ConfirmedAt != null
                      orderby purchase.CommercialDate.HasValue descending, purchase.CommercialDate descending,
                          purchase.ConfirmedAt descending, purchase.Id descending, line.Id descending
                      select new PurchaseCostObservation(productId, purchase.Id, purchase.CommercialDate, purchase.ConfirmedAt!.Value,
                          purchase.SupplierId, purchase.SupplierNameSnapshot, line.UnitNameSnapshot, line.UnitCost, line.ConversionToBaseSnapshot))
            .Skip(offset).Take(20).ToArrayAsync(token).ConfigureAwait(false);
    }
    public async Task<IReadOnlyList<PurchaseDetails>> HistoryAsync(Guid tenantId, Guid? branchId, int offset, int limit, CancellationToken token, string? search = null, Guid? supplierId = null)
    {
        context.SelectTenant(tenantId);
        var query = context.Purchases.AsNoTracking().Where(row => row.TenantId == tenantId &&
            (!branchId.HasValue || row.BranchId == branchId) && (!supplierId.HasValue || row.SupplierId == supplierId));
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = ContainsPattern(search);
            query = query.Where(row => row.DocumentReference != null && EF.Functions.ILike(row.DocumentReference, pattern, "!")
                || context.Suppliers.Any(supplier => supplier.TenantId == tenantId && supplier.Id == row.SupplierId
                    && (EF.Functions.ILike(supplier.Name, pattern, "!") || supplier.Ruc != null && EF.Functions.ILike(supplier.Ruc, pattern, "!"))));
        }
        var rows = await query.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Skip(offset).Take(limit).ToArrayAsync(token);
        return rows.Select(PurchaseDetails.From).ToArray();
    }
    public async Task<IReadOnlyList<SupplierDetails>> SuppliersAsync(Guid tenantId, int offset, int limit, CancellationToken token, string? search = null, bool includeInactive = false)
    {
        context.SelectTenant(tenantId);
        var query = context.Suppliers.AsNoTracking().Where(value => value.TenantId == tenantId && (includeInactive || value.IsActive));
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = ContainsPattern(search);
            query = query.Where(value => EF.Functions.ILike(value.Name, pattern, "!")
                || value.Ruc != null && EF.Functions.ILike(value.Ruc, pattern, "!"));
        }
        return await query.OrderBy(value => value.Id).Skip(offset).Take(limit)
            .Select(value => new SupplierDetails(value.Id, value.Name, value.Ruc, value.Contact, value.IsActive, value.CreatedAt, value.Revision)).ToListAsync(token).ConfigureAwait(false);
    }
    private static string ContainsPattern(string search) =>
        "%" + search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";

    public async Task<PurchaseView?> PurchaseAsync(Guid tenantId, Guid branchId, Guid purchaseId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var purchase = await context.Purchases.AsNoTracking().SingleOrDefaultAsync(value => value.Id == purchaseId && value.BranchId == branchId, token).ConfigureAwait(false);
        if (purchase is null) return null;
        var lines = await context.PurchaseLines.AsNoTracking().Where(value => value.PurchaseId == purchaseId).OrderBy(value => value.Id).ToListAsync(token).ConfigureAwait(false);
        var fromSupplierInvoice = await context.SupplierUblImports.AnyAsync(row => row.TenantId == tenantId && row.RelatedPurchaseId == purchaseId, token);
        return new(PurchaseDetails.From(purchase), lines.Select(PurchaseLineDetails.From).ToArray(), fromSupplierInvoice)
        { Distribution = await distribution.ReadAsync(tenantId, purchaseId, token).ConfigureAwait(false) };
    }
}
