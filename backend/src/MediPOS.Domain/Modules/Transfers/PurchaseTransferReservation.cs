using MediPOS.Domain.Modules.Inventory;

namespace MediPOS.Domain.Modules.Transfers;

public sealed class PurchaseTransferReservation
{
    private PurchaseTransferReservation() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid? PurchaseId { get; private set; }
    public Guid? OpeningId { get; private set; }
    public Guid TransferId { get; private set; }
    public Guid TransferLineId { get; private set; }
    public Guid BusinessProductId { get; private set; }
    public Guid InventoryLotId { get; private set; }
    public decimal QuantityBase { get; private set; }

    public static PurchaseTransferReservation Create(Guid purchaseId, Guid transferId, Guid lineId, InventoryLot lot, decimal quantity)
    {
        return Create(purchaseId, null, transferId, lineId, lot, quantity);
    }

    public static PurchaseTransferReservation CreateForOpening(Guid openingId, Guid transferId, Guid lineId, InventoryLot lot, decimal quantity) =>
        Create(null, openingId, transferId, lineId, lot, quantity);

    private static PurchaseTransferReservation Create(Guid? purchaseId, Guid? openingId, Guid transferId, Guid lineId, InventoryLot lot, decimal quantity)
    {
        if (purchaseId == Guid.Empty || openingId == Guid.Empty || transferId == Guid.Empty || lineId == Guid.Empty ||
            (purchaseId.HasValue ? lot.SourcePurchaseLineId is null : lot.SourceOpeningLineId is null) ||
            lot.SourceTransferLotAllocationId is not null) throw new ArgumentException("A reservation requires an original intake lot.");
        TransferQuantity.Require(quantity);
        lot.Reserve(quantity);
        return new() { Id = Guid.CreateVersion7(), TenantId = lot.TenantId, PurchaseId = purchaseId, OpeningId = openingId, TransferId = transferId,
            TransferLineId = lineId, BusinessProductId = lot.BusinessProductId, InventoryLotId = lot.Id, QuantityBase = quantity };
    }
}
