using MediPOS.Application.Modules.Inventory;
using MediPOS.Domain.Modules.Branches;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Domain.Modules.Transfers;

namespace MediPOS.Application.Modules.Reporting.Operational;

public record struct OperationalStockAggregate
{
    public Guid BranchId { get; init; }
    public Guid BusinessProductId { get; init; }
    public decimal PhysicalStockBase { get; init; }
    public decimal SellableStockBase { get; init; }
    public decimal ExpiredStockBase { get; init; }
}
public record struct OperationalProductStock
{
    public Guid BusinessProductId { get; init; }
    public decimal Sellable { get; init; }
}
public sealed record OperationalCapitalLot
{
    public Guid BranchId { get; init; }
    public decimal Value { get; init; }
    public decimal ReservedValue { get; init; }
    public decimal SellableValue { get; init; }
    public bool IsExpired { get; init; }
    public bool IsExpiring { get; init; }
}

public static class OperationalInventoryQueries
{
    public static OwnerExpirationState Classify(DateOnly expiry, DateOnly today) => expiry < today ? OwnerExpirationState.Expired
        : expiry <= InventoryCalendar.ExpirationHorizon(today) ? OwnerExpirationState.Expiring : OwnerExpirationState.Later;

    public static IQueryable<OperationalStockAggregate> Stock(IQueryable<InventoryLot> lots, IQueryable<BusinessProduct> products, OperationalReadScope scope) =>
        (from lot in lots
         where lot.TenantId == scope.TenantId && (!scope.BranchId.HasValue || lot.BranchId == scope.BranchId) && lot.QuantityAvailableBase > 0
         join product in products.Where(product => product.TenantId == scope.TenantId)
             on new { lot.TenantId, Id = lot.BusinessProductId } equals new { product.TenantId, product.Id }
         select new
         {
             lot.BranchId,
             lot.BusinessProductId,
             lot.QuantityAvailableBase,
             Expired = lot.ExpirationDate < scope.TodayLocal ? lot.QuantityAvailableBase : 0m,
             Sellable = product.IsActive && (lot.ExpirationDate >= scope.TodayLocal ||
                 product.ProductType == ProductType.Retail && lot.ExpirationDate == null)
                 ? lot.QuantityAvailableBase - lot.ReservedQuantityBase : 0m,
         }).GroupBy(lot => new { lot.BranchId, lot.BusinessProductId }).Select(group => new OperationalStockAggregate
         {
             BranchId = group.Key.BranchId,
             BusinessProductId = group.Key.BusinessProductId,
             PhysicalStockBase = group.Sum(lot => lot.QuantityAvailableBase),
             SellableStockBase = group.Sum(lot => lot.Sellable),
             ExpiredStockBase = group.Sum(lot => lot.Expired),
         });

    public static IQueryable<OwnerStockRiskRow> Risk(IQueryable<Branch> branches, IQueryable<BusinessProduct> products, IQueryable<InventoryLot> lots,
        IQueryable<BranchProductStockThreshold> thresholds, StockRiskReadRequest request)
    {
        var scope = request.Scope; var stock = Stock(lots, products, scope);
        var rows = from branch in branches
                   where branch.TenantId == scope.TenantId && (!scope.BranchId.HasValue || branch.Id == scope.BranchId)
                   from product in products.Where(product => product.TenantId == scope.TenantId && (!request.BusinessProductId.HasValue || product.Id == request.BusinessProductId))
                   join balance in stock on new { BranchId = branch.Id, BusinessProductId = product.Id } equals new { balance.BranchId, balance.BusinessProductId } into balances
                   from balance in balances.DefaultIfEmpty()
                   join threshold in thresholds.Where(value => value.TenantId == scope.TenantId)
                       on new { BranchId = branch.Id, BusinessProductId = product.Id } equals new { threshold.BranchId, threshold.BusinessProductId } into settings
                   from threshold in settings.DefaultIfEmpty()
                   where balance.BusinessProductId != Guid.Empty || threshold != null
                   select new OwnerStockRiskRow
                   {
                       BranchId = branch.Id,
                       BranchName = branch.Name,
                       BusinessProductId = product.Id,
                       ProductName = product.Name,
                       IsProductActive = product.IsActive,
                       PhysicalStockBase = (decimal?)balance.PhysicalStockBase ?? 0m,
                       SellableStockBase = (decimal?)balance.SellableStockBase ?? 0m,
                       MinimumStockBase = threshold == null ? null : threshold.MinimumStockBase,
                       IsCritical = threshold != null && ((decimal?)balance.SellableStockBase ?? 0m) <= threshold.MinimumStockBase,
                   };
        return rows.Where(row => !request.CriticalOnly || row.IsCritical);
    }

    public static IQueryable<OwnerExpirationRow> Expirations(IQueryable<InventoryLot> lots, IQueryable<BusinessProduct> products, ExpirationReadRequest request)
    {
        var scope = request.Scope; var horizon = InventoryCalendar.ExpirationHorizon(scope.TodayLocal);
        return from lot in InventoryExpirationQueries.InRange(lots, products, scope.TenantId, scope.BranchId,
                   request.FromExpirationDate, request.ToExpirationDate)
               select new OwnerExpirationRow
               {
                   InventoryLotId = lot.InventoryLotId,
                   BusinessProductId = lot.BusinessProductId,
                   ProductName = lot.ProductName,
                   BranchId = lot.BranchId,
                   BatchNumber = lot.BatchNumber,
                   ExpirationDate = lot.ExpirationDate,
                   QuantityAvailableBase = lot.QuantityAvailableBase,
                   State = lot.ExpirationDate < scope.TodayLocal ? OwnerExpirationState.Expired : lot.ExpirationDate <= horizon ? OwnerExpirationState.Expiring : OwnerExpirationState.Later,
               };
    }

    public static IQueryable<OperationalCapitalLot> CapitalLots(IQueryable<InventoryLot> lots, IQueryable<PurchaseLine> lines,
        IQueryable<BusinessProduct> products, OperationalReadScope scope, IQueryable<InventoryOpeningLine>? openings = null,
        IQueryable<StockIntakeLine>? intakes = null)
    {
        var horizon = InventoryCalendar.ExpirationHorizon(scope.TodayLocal);
        var purchasing = from lot in lots
                         where lot.TenantId == scope.TenantId && (!scope.BranchId.HasValue || lot.BranchId == scope.BranchId) && lot.QuantityAvailableBase > 0
                         join line in lines.Where(line => line.TenantId == scope.TenantId)
                             on new { lot.TenantId, Id = lot.SourcePurchaseLineId, lot.BusinessProductId } equals new { line.TenantId, Id = (Guid?)line.Id, line.BusinessProductId }
                         join product in products.Where(product => product.TenantId == scope.TenantId)
                             on new { lot.TenantId, Id = lot.BusinessProductId } equals new { product.TenantId, product.Id }
                         select new OperationalCapitalLot
                         {
                             BranchId = lot.BranchId,
                             Value = OperationalReportMoney.LotCapital(lot.QuantityAvailableBase, line.UnitCost, line.ConversionToBaseSnapshot),
                             ReservedValue = OperationalReportMoney.LotCapital(lot.ReservedQuantityBase, line.UnitCost, line.ConversionToBaseSnapshot),
                             SellableValue = product.IsActive && (lot.ExpirationDate >= scope.TodayLocal ||
                                 product.ProductType == ProductType.Retail && lot.ExpirationDate == null)
                                 ? OperationalReportMoney.LotCapital(lot.QuantityAvailableBase - lot.ReservedQuantityBase, line.UnitCost, line.ConversionToBaseSnapshot) : 0m,
                             IsExpired = lot.ExpirationDate < scope.TodayLocal,
                             IsExpiring = lot.ExpirationDate >= scope.TodayLocal && lot.ExpirationDate <= horizon,
                         };
        if (intakes is not null)
        {
            var incoming = from lot in lots
                           where lot.TenantId == scope.TenantId && (!scope.BranchId.HasValue || lot.BranchId == scope.BranchId) && lot.QuantityAvailableBase > 0
                           join line in intakes on new { lot.TenantId, Id = lot.SourceIntakeLineId, lot.BusinessProductId }
                               equals new { line.TenantId, Id = (Guid?)line.Id, line.BusinessProductId }
                           join product in products on new { lot.TenantId, Id = lot.BusinessProductId } equals new { product.TenantId, Id = product.Id }
                           where line.Cost.HasValue
                           select new OperationalCapitalLot
                           {
                               BranchId = lot.BranchId,
                               Value = OperationalReportMoney.LotCapital(lot.QuantityAvailableBase, line.Cost!.Value, line.ConversionToBase),
                               ReservedValue = OperationalReportMoney.LotCapital(lot.ReservedQuantityBase, line.Cost!.Value, line.ConversionToBase),
                               SellableValue = product.IsActive && (lot.ExpirationDate >= scope.TodayLocal ||
                                   product.ProductType == ProductType.Retail && lot.ExpirationDate == null)
                                   ? OperationalReportMoney.LotCapital(lot.QuantityAvailableBase - lot.ReservedQuantityBase, line.Cost!.Value, line.ConversionToBase) : 0m,
                               IsExpired = lot.ExpirationDate < scope.TodayLocal,
                               IsExpiring = lot.ExpirationDate >= scope.TodayLocal && lot.ExpirationDate <= horizon,
                           };
            purchasing = purchasing.Concat(incoming);
        }
        if (openings is null) return purchasing;
        var initial = from lot in lots
                      where lot.TenantId == scope.TenantId && (!scope.BranchId.HasValue || lot.BranchId == scope.BranchId) && lot.QuantityAvailableBase > 0
                      join line in openings on new { lot.TenantId, Id = lot.SourceOpeningLineId, lot.BusinessProductId }
                          equals new { line.TenantId, Id = (Guid?)line.Id, line.BusinessProductId }
                      join product in products on new { lot.TenantId, Id = lot.BusinessProductId } equals new { product.TenantId, Id = product.Id }
                      select new OperationalCapitalLot
                      {
                          BranchId = lot.BranchId,
                          Value = OperationalReportMoney.LotCapital(lot.QuantityAvailableBase, line.UnitCostBase, 1m),
                          ReservedValue = OperationalReportMoney.LotCapital(lot.ReservedQuantityBase, line.UnitCostBase, 1m),
                          SellableValue = product.IsActive && (lot.ExpirationDate >= scope.TodayLocal ||
                              product.ProductType == ProductType.Retail && lot.ExpirationDate == null)
                              ? OperationalReportMoney.LotCapital(lot.QuantityAvailableBase - lot.ReservedQuantityBase, line.UnitCostBase, 1m) : 0m,
                          IsExpired = lot.ExpirationDate < scope.TodayLocal,
                          IsExpiring = lot.ExpirationDate >= scope.TodayLocal && lot.ExpirationDate <= horizon,
                      };
        return purchasing.Concat(initial);
    }

    public static IQueryable<OwnerBranchInventoryCapital> CapitalBranches(IQueryable<OperationalCapitalLot> lots) => lots.GroupBy(lot => lot.BranchId)
        .Select(group => new OwnerBranchInventoryCapital
        {
            BranchId = group.Key,
            TotalInventoryCapital = group.Sum(lot => lot.Value),
            ExpiredInventoryCapital = group.Sum(lot => lot.IsExpired ? lot.Value : 0m),
            ExpiringInventoryCapital = group.Sum(lot => lot.IsExpiring ? lot.Value : 0m),
            ReservedInventoryCapital = group.Sum(lot => lot.ReservedValue),
            SellableInventoryCapital = group.Sum(lot => lot.SellableValue),
        });

    public static IQueryable<OwnerBranchInventoryCapital> TransitCapital(IQueryable<Transfer> transfers,
        IQueryable<TransferLotAllocation> allocations, IQueryable<PurchaseLine> purchases,
        IQueryable<InventoryOpeningLine> openings, OperationalReadScope scope, IQueryable<StockIntakeLine>? intakes = null)
    {
        var inTransit = from allocation in allocations
                        join transfer in transfers on new { allocation.TenantId, Id = allocation.TransferId }
                            equals new { transfer.TenantId, transfer.Id }
                        where transfer.TenantId == scope.TenantId && transfer.Status == TransferStatus.InTransit
                            && allocation.ReceivedQuantityBase == null
                            && (!scope.BranchId.HasValue || allocation.DestinationBranchId == scope.BranchId)
                        select allocation;
        var purchaseValues = from allocation in inTransit
                             join line in purchases on new { allocation.TenantId, Id = allocation.SourcePurchaseLineId, allocation.BusinessProductId }
                                 equals new { line.TenantId, Id = (Guid?)line.Id, line.BusinessProductId }
                             select new CapitalInTransit
                             {
                                 BranchId = allocation.DestinationBranchId,
                                 Value = OperationalReportMoney.LotCapital(allocation.DispatchedQuantityBase, line.UnitCost, line.ConversionToBaseSnapshot),
                             };
        var openingValues = from allocation in inTransit
                            join line in openings on new { allocation.TenantId, Id = allocation.SourceOpeningLineId, allocation.BusinessProductId }
                                equals new { line.TenantId, Id = (Guid?)line.Id, line.BusinessProductId }
                            select new CapitalInTransit
                            {
                                BranchId = allocation.DestinationBranchId,
                                Value = OperationalReportMoney.LotCapital(allocation.DispatchedQuantityBase, line.UnitCostBase, 1m),
                            };
        var values = purchaseValues.Concat(openingValues);
        if (intakes is not null)
            values = values.Concat(from allocation in inTransit
                                   join line in intakes on new { allocation.TenantId, Id = allocation.SourceIntakeLineId, allocation.BusinessProductId }
                                       equals new { line.TenantId, Id = (Guid?)line.Id, line.BusinessProductId }
                                   where line.Cost.HasValue
                                   select new CapitalInTransit
                                   {
                                       BranchId = allocation.DestinationBranchId,
                                       Value = OperationalReportMoney.LotCapital(allocation.DispatchedQuantityBase, line.Cost!.Value, line.ConversionToBase)
                                   });
        return values.GroupBy(lot => lot.BranchId).Select(group => new OwnerBranchInventoryCapital
        {
            BranchId = group.Key,
            InTransitInventoryCapital = group.Sum(lot => lot.Value),
        });
    }

    private sealed record CapitalInTransit
    {
        public Guid BranchId { get; init; }
        public decimal Value { get; init; }
    }

    public static IQueryable<OwnerProductRotationRow> Rotation(IQueryable<BusinessProduct> products, IQueryable<OperationalSalesLine> lines,
        IQueryable<InventoryLot> lots, ProductRotationReadRequest request)
    {
        var scope = request.Scope;
        var sales = OperationalSalesQueries.ProductSales(lines);
        var stocks = Stock(lots, products, scope).GroupBy(stock => stock.BusinessProductId).Select(group => new OperationalProductStock
        { BusinessProductId = group.Key, Sellable = group.Sum(stock => stock.SellableStockBase) });
        var rows = from product in products
                   where product.TenantId == scope.TenantId
                   join sale in sales on product.Id equals sale.BusinessProductId into saleRows
                   from sale in saleRows.DefaultIfEmpty()
                   join stock in stocks on product.Id equals stock.BusinessProductId into stockRows
                   from stock in stockRows.DefaultIfEmpty()
                   where request.Mode == OwnerProductRotationMode.LowActivity ? product.IsActive && ((decimal?)stock.Sellable ?? 0m) > 0 : ((long?)sale.SalesCount ?? 0) > 0
                   select new OwnerProductRotationRow
                   {
                       BusinessProductId = product.Id,
                       ProductName = product.Name,
                       CategoryId = product.CategoryId,
                       SalesCount = (long?)sale.SalesCount ?? 0,
                       BaseQuantitySold = (decimal?)sale.BaseQuantitySold ?? 0m,
                       SalesAmount = (decimal?)sale.SalesAmount ?? 0m,
                       CurrentSellableStockBase = (decimal?)stock.Sellable ?? 0m,
                   };
        return rows;
    }
    public static IOrderedQueryable<OwnerProductRotationRow> OrderRotation(IQueryable<OwnerProductRotationRow> rows, OwnerProductRotationMode mode) =>
        (mode == OwnerProductRotationMode.LowActivity ? rows.OrderBy(row => row.SalesCount).ThenBy(row => row.SalesAmount)
            : rows.OrderByDescending(row => row.SalesAmount).ThenByDescending(row => row.SalesCount)).ThenBy(row => row.BusinessProductId);
}
