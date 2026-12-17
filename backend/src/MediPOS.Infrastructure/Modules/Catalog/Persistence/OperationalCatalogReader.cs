using System.Data;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.SearchProducts;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace MediPOS.Infrastructure.Modules.Catalog.Persistence;

internal sealed class OperationalCatalogReader(MediPosDbContext context, PresentationPricingOptions pricing) : IOperationalCatalogReader
{
    public async Task<IReadOnlyList<BusinessProductDetails>> ReadAsync(Guid tenantId, string query, Guid? categoryId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var rows = context.BusinessProducts.AsNoTracking().Where(p => p.TenantId == tenantId && p.IsActive);
        if (categoryId.HasValue) rows = rows.Where(p => p.CategoryId == categoryId.Value);
        if (query.Length > 0)
        {
            var pattern = "%" + query.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            rows = rows.Where(p => EF.Functions.ILike(p.Name, pattern) || EF.Functions.ILike(p.InternalCode, pattern) || EF.Functions.ILike(p.BrandOrLaboratory, pattern) || p.Barcode != null && EF.Functions.ILike(p.Barcode, pattern));
        }
        return (await rows.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(offset).Take(limit).ToListAsync(token)).Select(BusinessProductDetails.From).ToArray();
    }

    public async Task<IReadOnlyList<PosProductMatch>> ReadPosAsync(Guid tenantId, Guid branchId,
        Guid? categoryId, Guid? productId, int offset, int limit, DateOnly today, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        await PosProductProjection.SetReadOnlyAsync(context, transaction, token);
        var query = context.BusinessProducts.AsNoTracking().Where(p => p.TenantId == tenantId && p.IsActive);
        if (categoryId.HasValue) query = query.Where(p => p.CategoryId == categoryId.Value);
        if (productId.HasValue) query = query.Where(p => p.Id == productId.Value);
        var page = await query.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(offset).Take(limit)
            .Select(p => new { p.Id, p.Name, p.ProductType, p.BrandOrLaboratory, p.InternalCode, p.Barcode, p.RetailPrice, p.WholesalePrice })
            .ToListAsync(token);
        if (page.Count == 0)
            return [];

        var ids = page.Select(p => p.Id).ToArray();
        var stock = await context.Database.SqlQueryRaw<ProductAvailability>(AvailabilitySql,
            new NpgsqlParameter("tenant", tenantId), new NpgsqlParameter("branch", branchId),
            new NpgsqlParameter("today", NpgsqlDbType.Date) { Value = today }, new NpgsqlParameter("ids", ids))
            .ToDictionaryAsync(row => row.ProductId, row => row.Quantity, token);
        var attributes = await PosProductProjection.ReadAttributesAsync(context, ids, pricing.Enabled, token);
        await transaction.CommitAsync(token);
        return page.Select(row => new PosProductMatch(row.Id, row.Name, row.ProductType, row.BrandOrLaboratory, row.InternalCode,
            row.Barcode, row.RetailPrice, row.WholesalePrice, stock.GetValueOrDefault(row.Id),
            attributes[row.Id].Units, attributes[row.Id].Medicine)).ToArray();
    }

    private const string AvailabilitySql = $$"""
        SELECT lot.business_product_id AS "ProductId", SUM(lot.quantity_available_base - lot.reserved_quantity_base) AS "Quantity"
        FROM inventory_lots AS lot
        JOIN business_products AS p ON p.tenant_id = lot.tenant_id AND p.id = lot.business_product_id
        WHERE lot.tenant_id = @tenant AND lot.branch_id = @branch AND lot.business_product_id = ANY(@ids)
            AND {{PosProductProjection.EligibleLotSql}}
        GROUP BY lot.business_product_id
        """;

    private sealed record ProductAvailability(Guid ProductId, decimal Quantity);
}
