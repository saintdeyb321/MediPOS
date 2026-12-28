namespace MediPOS.Domain.Modules.Inventory;

public sealed record LotAllocation(Guid InventoryLotId, decimal QuantityBase);

public static class FefoAllocation
{
    public static IReadOnlyList<LotAllocation> Plan(IEnumerable<InventoryLot> lots, decimal requested, DateOnly today, bool sellableOnly = false)
    {
        ArgumentNullException.ThrowIfNull(lots);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requested);
        var remaining = requested;
        var plan = new List<LotAllocation>();
        foreach (var lot in lots.Where(value => value.QuantityAvailableBase > 0 && value.ExpirationDate >= today)
            .OrderBy(value => value.ExpirationDate).ThenBy(value => value.CreatedAt).ThenBy(value => value.Id))
        {
            var available = sellableOnly ? lot.SellableQuantityBase : lot.QuantityAvailableBase;
            if (available <= 0) continue;
            var quantity = Math.Min(available, remaining);
            plan.Add(new(lot.Id, quantity));
            remaining = StockQuantity.Add(remaining, -quantity);
            if (remaining == 0) return plan;
        }
        throw new InsufficientStockException();
    }
}
