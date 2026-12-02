using MediPOS.Application.Modules.Inventory;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Inventory.Persistence;

internal sealed class InventoryDirectoryReader(MediPosDbContext context) : IInventoryDirectoryReader
{
    public async Task<IReadOnlyList<ProductStockDetails>> StockAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var products = context.BusinessProducts.AsNoTracking().Where(value => value.TenantId == tenantId);
        var page = context.InventoryLots.AsNoTracking().Where(value => value.TenantId == tenantId && value.BranchId == branchId && (!productId.HasValue || value.BusinessProductId == productId))
            .GroupBy(value => value.BusinessProductId).OrderBy(group => group.Key).Skip(offset).Take(limit)
            .Select(group => new { Id = group.Key, Quantity = group.Sum(value => value.QuantityAvailableBase) });
        return await (from stock in page
                      join product in products on stock.Id equals product.Id into matches
                      from product in matches.DefaultIfEmpty()
                      orderby stock.Id
                      select new ProductStockDetails(stock.Id, stock.Quantity, product == null ? null : product.Name))
            .ToListAsync(token).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LotStockDetails>> LotsAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var products = context.BusinessProducts.AsNoTracking().Where(value => value.TenantId == tenantId);
        var page = context.InventoryLots.AsNoTracking().Where(value => value.TenantId == tenantId && value.BranchId == branchId && (!productId.HasValue || value.BusinessProductId == productId))
            .OrderBy(value => value.ExpirationDate).ThenBy(value => value.Id).Skip(offset).Take(limit);
        return await (from lot in page
                      join product in products on lot.BusinessProductId equals product.Id into matches
                      from product in matches.DefaultIfEmpty()
                      orderby lot.ExpirationDate, lot.Id
                      select new LotStockDetails(lot.Id, lot.BusinessProductId, lot.BatchNumber, lot.ExpirationDate, lot.QuantityAvailableBase, product == null ? null : product.Name))
            .ToListAsync(token).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ExpiringLotSource>> ExpiringAsync(Guid tenantId, Guid branchId, Guid? productId, DateOnly today, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await (from lot in InventoryExpirationQueries.InRange(context.InventoryLots.AsNoTracking(), context.BusinessProducts.AsNoTracking(), tenantId, branchId, today, InventoryCalendar.ExpirationHorizon(today))
                      where !productId.HasValue || lot.BusinessProductId == productId
                      join original in context.PurchaseLines.AsNoTracking() on new { lot.TenantId, Id = lot.SourcePurchaseLineId } equals new { original.TenantId, Id = (Guid?)original.Id } into originals
                      from original in originals.DefaultIfEmpty()
                      join opening in context.InventoryOpeningLines.AsNoTracking() on new { lot.TenantId, Id = lot.SourceOpeningLineId } equals new { opening.TenantId, Id = (Guid?)opening.Id } into openings
                      from opening in openings.DefaultIfEmpty()
                      orderby lot.ExpirationDate, lot.CreatedAt, lot.InventoryLotId
                      select new ExpiringLotSource(lot.TenantId, lot.InventoryLotId, lot.BranchId, lot.BusinessProductId, lot.ProductName, lot.QuantityAvailableBase, lot.ExpirationDate,
                          original != null ? original.UnitCost : opening == null ? null : opening.UnitCostBase,
                          original != null ? original.ConversionToBaseSnapshot : opening == null ? null : 1m, lot.RetailPrice))
            .Skip(offset).Take(limit).ToListAsync(token).ConfigureAwait(false);
    }
}
