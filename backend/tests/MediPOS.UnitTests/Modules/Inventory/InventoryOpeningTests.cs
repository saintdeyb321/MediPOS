using MediPOS.Domain.Modules.Inventory;

namespace MediPOS.UnitTests.Modules.Inventory;

public sealed class InventoryOpeningTests
{
    [Fact]
    public void OpeningProvidesAnExactCostAndTraceableLotAndMovement()
    {
        var document = InventoryOpening.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Conteo inicial",
            DateTimeOffset.UnixEpoch);
        var line = document.AddLine(Guid.NewGuid(), 2.000000000001m, .4321m, "LOTE", new(2027, 1, 1), true);
        var lot = InventoryLot.ReceiveOpening(line, document.CreatedAt);
        var movement = StockMovement.Open(lot, document.ActorId, document.CreatedAt);
        Assert.Null(lot.SourcePurchaseLineId);
        Assert.Equal(line.Id, lot.SourceOpeningLineId);
        Assert.Equal(lot.Id, movement.InventoryLotId);
        Assert.Equal(line.QuantityBase, movement.QuantityDeltaBase);
        Assert.Equal(.4321m, line.UnitCostBase);
    }

    [Fact]
    public void RejectsUnrepresentableQuantityAndIncompleteMedicine()
    {
        var document = InventoryOpening.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Conteo inicial", DateTimeOffset.UnixEpoch);
        var product = Guid.NewGuid();
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddLine(product, .0000000000001m, 1m, "LOTE", null, false));
        Assert.Throws<ArgumentException>(() => document.AddLine(product, 1m, 1m, null, null, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => document.AddLine(product, 1m, 1m, "LOTE", DateOnly.MaxValue, true));
    }
}
