using MediPOS.Application.Modules.Inventory;
using MediPOS.Application.Modules.Reporting.Operational;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Infrastructure.Modules.Catalog.Persistence;
using MediPOS.Infrastructure.Persistence;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Catalog;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Inventory.Persistence;

internal sealed class InventoryDirectoryReader(MediPosDbContext context, TimeProvider clock) : IInventoryDirectoryReader
{
    private IQueryable<InventoryOpening> Openings(Guid tenantId, Guid branchId) => context.InventoryOpenings.AsNoTracking()
        .Where(opening => opening.TenantId == tenantId && opening.BranchId == branchId);

    public async Task<IReadOnlyList<OpeningSummary>> OpeningsAsync(Guid tenantId, Guid branchId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await Openings(tenantId, branchId).OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Skip(offset).Take(limit).Select(row => new OpeningSummary(row.Id, row.BranchId, row.Reference, row.CreatedAt))
            .ToArrayAsync(token).ConfigureAwait(false);
    }

    public async Task<OpeningDetails?> OpeningAsync(Guid tenantId, Guid branchId, Guid id, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var opening = await Openings(tenantId, branchId).Where(row => row.Id == id)
            .Select(row => new OpeningSummary(row.Id, row.BranchId, row.Reference, row.CreatedAt)).SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (opening is null) return null;
        var lines = await (from line in context.InventoryOpeningLines.AsNoTracking()
                           where line.TenantId == tenantId && line.BranchId == branchId && line.OpeningId == id
                           join product in context.BusinessProducts.AsNoTracking()
                             on new { line.TenantId, Id = line.BusinessProductId } equals new { product.TenantId, product.Id }
                           orderby line.Id
                           select new OpeningLineDetails(line.Id, product.Name, line.QuantityBase, line.UnitCostBase, line.BatchNumber, line.ExpirationDate))
            .ToArrayAsync(token).ConfigureAwait(false);
        return new(opening, lines);
    }

    public async Task<IReadOnlyList<InventoryMovement>> MovementsAsync(Guid tenantId, Guid? branchId, Guid? productId,
        int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var page = context.StockMovements.AsNoTracking().Where(row => row.TenantId == tenantId &&
            (!branchId.HasValue || row.BranchId == branchId) && (!productId.HasValue || row.BusinessProductId == productId))
            .OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id).Skip(offset).Take(limit);
        var rows = await (from movement in page
                          join branch in context.Branches on new { movement.TenantId, Id = movement.BranchId } equals new { branch.TenantId, branch.Id }
                          join product in context.BusinessProducts on new { movement.TenantId, Id = movement.BusinessProductId } equals new { product.TenantId, product.Id }
                          orderby movement.OccurredAt descending, movement.Id descending
                          select new { movement.Id, movement.BranchId, BranchName = branch.Name, movement.BusinessProductId,
                              ProductName = product.Name, movement.MovementType, movement.QuantityDeltaBase, movement.OccurredAt }).ToArrayAsync(token);
        return rows.Select(row => new InventoryMovement(row.Id, row.BranchId, row.BranchName, row.BusinessProductId, row.ProductName,
            StockMovementCodes.ToCode(row.MovementType), row.QuantityDeltaBase, row.OccurredAt)).ToArray();
    }
    public async Task<IReadOnlyList<ProductAvailability>> AvailabilityAsync(Guid tenantId, Guid? branchId, Guid[] productIds, string search,
        DateOnly today, int offset, int limit, bool activeOnly, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var products = context.BusinessProducts.AsNoTracking().Where(product => productIds.Length == 0 || productIds.Contains(product.Id));
        var page = CatalogDirectoryReader.ProductPage(products, tenantId, offset, limit,
            new(search, Status: activeOnly ? CatalogProductStatus.Active : CatalogProductStatus.All));
        var branches = context.Branches.AsNoTracking().Where(branch => branch.TenantId == tenantId && branch.IsActive && (!branchId.HasValue || branch.Id == branchId));
        var lots = context.InventoryLots.AsNoTracking().Where(lot => page.Select(product => product.Id).Contains(lot.BusinessProductId));
        var balances = OperationalInventoryQueries.Stock(lots, products, new(tenantId, branchId, today));
        var rows = await (from product in page
                          from branch in branches
                          join balance in balances on new { Sub = branch.Id, Item = product.Id } equals
                              new { Sub = balance.BranchId, Item = balance.BusinessProductId } into matches
                          from balance in matches.DefaultIfEmpty()
                          orderby product.Id, branch.Name, branch.Id
                          select new
                          {
                              product.Id, product.Name, product.InternalCode, product.RetailPrice, product.ProductType, Branch = branch.Id, BranchName = branch.Name,
                              Physical = (decimal?)balance.PhysicalStockBase ?? 0m,
                              Sellable = (decimal?)balance.SellableStockBase ?? 0m,
                          }).ToArrayAsync(token).ConfigureAwait(false);
        return rows.GroupBy(row => new { row.Id, row.Name, row.InternalCode, row.RetailPrice, row.ProductType }).Select(product => new ProductAvailability(product.Key.Id, product.Key.Name,
            product.Sum(row => row.Physical), product.Sum(row => row.Sellable),
            product.Select(row => new BranchAvailability(row.Branch, row.BranchName, row.Physical, row.Sellable)).ToArray(), product.Key.InternalCode,
            product.Key.RetailPrice, ProductTypeCodes.ToCode(product.Key.ProductType))).ToArray();
    }
    public async Task<IReadOnlyList<ProductStockDetails>> StockAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var products = context.BusinessProducts.AsNoTracking().Where(value => value.TenantId == tenantId);
        var lots = context.InventoryLots.AsNoTracking().Where(value => !productId.HasValue || value.BusinessProductId == productId);
        var page = OperationalInventoryQueries.Stock(lots, products, new(tenantId, branchId, InventoryCalendar.Today(clock)))
            .OrderBy(row => row.BusinessProductId).Skip(offset).Take(limit);
        return await (from stock in page
                      join product in products on stock.BusinessProductId equals product.Id into matches
                      from product in matches.DefaultIfEmpty()
                      orderby stock.BusinessProductId
                      select new ProductStockDetails(stock.BusinessProductId, stock.SellableStockBase, product == null ? null : product.Name, stock.PhysicalStockBase))
            .ToListAsync(token).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<LotStockDetails>> LotsAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var today = InventoryCalendar.Today(clock);
        var products = context.BusinessProducts.AsNoTracking().Where(value => value.TenantId == tenantId);
        var page = context.InventoryLots.AsNoTracking().Where(value => value.TenantId == tenantId && value.BranchId == branchId && (!productId.HasValue || value.BusinessProductId == productId))
            .OrderBy(value => value.ExpirationDate).ThenBy(value => value.Id).Skip(offset).Take(limit);
        return await (from lot in page
                      join product in products on lot.BusinessProductId equals product.Id into matches
                      from product in matches.DefaultIfEmpty()
                      join line in context.StockIntakeLines.AsNoTracking() on lot.SourceIntakeLineId equals (Guid?)line.Id into intakeLines
                      from intake in intakeLines.DefaultIfEmpty()
                      orderby lot.ExpirationDate, lot.Id
                      select new LotStockDetails(lot.Id, lot.BusinessProductId, lot.BatchNumber, lot.ExpirationDate, lot.QuantityAvailableBase,
                          product == null ? null : product.Name, lot.ReservedQuantityBase,
                          product != null && product.IsActive && (lot.ExpirationDate >= today || product.ProductType == ProductType.Retail && lot.ExpirationDate == null),
                          intake == null ? null : intake.LotCode, lot.ExpirationDate < today))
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
