using System.Globalization;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;

namespace MediPOS.Domain.Modules.Purchasing;

public enum StockIntakeKind { Purchase, ExistingMerchandise, Mixed }

public sealed record StockIntakeShare(Guid LineId, Guid BranchId, decimal QuantityBase);

public sealed class StockIntake
{
    public const int MaximumLines = 200;
    private readonly List<StockIntakeLine> _lines = [];

    private StockIntake() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public StockIntakeKind Kind { get; private set; }
    public DateOnly IntakeDate { get; private set; }
    public Guid? SupplierId { get; private set; }
    public string? SupplierName { get; private set; }
    public string? DocumentReference { get; private set; }
    public string? Identifier { get; private set; }
    public long? IdentifierSequence { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DistributedAt { get; private set; }
    public Guid? DistributedBy { get; private set; }
    public int Version { get; private set; }
    public IReadOnlyList<StockIntakeLine> Lines => _lines.AsReadOnly();
    public decimal? Total => _lines.All(line => line.Cost.HasValue)
        ? _lines.Sum(line => line.Subtotal)
        : null;

    public static StockIntake Create(Guid tenantId, StockIntakeKind kind, DateOnly intakeDate, Supplier? supplier,
        string? documentReference, Guid actor, DateTimeOffset now, string? identifier = null, long? identifierSequence = null)
    {
        if (tenantId == Guid.Empty || actor == Guid.Empty || !Enum.IsDefined(kind) ||
            intakeDate == DateOnly.MinValue || intakeDate == DateOnly.MaxValue || identifierSequence is <= 0 ||
            identifierSequence.HasValue && identifier is null || kind == StockIntakeKind.Mixed && identifier is null ||
            supplier is not null && (supplier.TenantId != tenantId || !supplier.IsActive))
            throw new ArgumentException("The intake must have a valid kind, date and owner.");
        return new StockIntake
        {
            Id = Guid.CreateVersion7(), TenantId = tenantId, Kind = kind, IntakeDate = intakeDate, SupplierId = supplier?.Id,
            SupplierName = supplier?.Name, DocumentReference = PurchasingFields.Optional(documentReference, 256),
            Identifier = PurchasingFields.Optional(identifier, 64), IdentifierSequence = identifierSequence,
            CreatedBy = actor, CreatedAt = now.ToUniversalTime(), Version = 1
        };
    }

    public void AddLine(BusinessProduct product, ProductUnit unit, decimal quantity, decimal? cost, string? manufacturerBatch,
        DateOnly? expiration, long sequence, StockIntakeKind? kind = null)
    {
        if (DistributedAt.HasValue || _lines.Count >= MaximumLines || _lines.Any(line => line.Sequence == sequence))
            throw new InvalidOperationException("The intake cannot accept another lot.");
        var nature = kind ?? Kind;
        if (nature is not (StockIntakeKind.Purchase or StockIntakeKind.ExistingMerchandise) ||
            Kind != StockIntakeKind.Mixed && nature != Kind) throw new ArgumentException("The lot nature must match the intake.");
        _lines.Add(StockIntakeLine.Create(this, product, unit, quantity, cost, manufacturerBatch, expiration, sequence, nature));
    }

    public IReadOnlyList<InventoryLot> Distribute(IReadOnlyList<StockIntakeShare> shares, Guid actor, DateTimeOffset now)
    {
        if (DistributedAt.HasValue || _lines.Count == 0 || actor == Guid.Empty || now < CreatedAt || shares.Count == 0)
            throw new InvalidOperationException("The pending intake cannot be distributed.");
        var byLine = shares.ToLookup(share => share.LineId);
        if (byLine.Count != _lines.Count)
            throw new ArgumentException("Each intake lot must be assigned exactly once in full.");
        var lots = new List<InventoryLot>(shares.Count);
        foreach (var line in _lines)
        {
            var allocations = byLine[line.Id].ToArray();
            if (allocations.Length == 0 || allocations.Any(share => share.BranchId == Guid.Empty || share.QuantityBase <= 0) ||
                allocations.Select(share => share.BranchId).Distinct().Count() != allocations.Length ||
                allocations.Aggregate(0m, (sum, share) => StockQuantity.Add(sum, share.QuantityBase)) != line.QuantityBase)
                throw new ArgumentException("Each intake lot must be assigned exactly once in full.");
            lots.AddRange(allocations.Select(share => InventoryLot.ReceiveIntake(line, share.BranchId, share.QuantityBase, now)));
        }
        DistributedAt = now.ToUniversalTime();
        DistributedBy = actor;
        Version++;
        return lots;
    }
}

public sealed class StockIntakeLine
{
    private StockIntakeLine() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid IntakeId { get; private set; }
    public Guid BusinessProductId { get; private set; }
    public Guid ProductUnitId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public string UnitName { get; private set; } = string.Empty;
    public decimal ConversionToBase { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal QuantityBase { get; private set; }
    public decimal? Cost { get; private set; }
    public StockIntakeKind Kind { get; private set; }
    public decimal? Subtotal => Cost is > 0 ? ProductUnit.ConvertExactly(Quantity, Cost.Value) : Cost;
    public string? ManufacturerBatch { get; private set; }
    public DateOnly? Expiration { get; private set; }
    public DateOnly? RevisedExpiration { get; private set; }
    public int ExpirationRevision { get; private set; }
    public DateOnly? EffectiveExpiration => ExpirationRevision == 0 ? Expiration : RevisedExpiration;
    public long Sequence { get; private set; }
    public string LotCode { get; private set; } = string.Empty;

    public void ReviseExpiration(DateOnly? expiration)
    {
        if (expiration == DateOnly.MinValue || expiration == DateOnly.MaxValue ||
            expiration == EffectiveExpiration || (ManufacturerBatch is not null && expiration is null))
            throw new ArgumentException("A revised expiration must differ and preserve medicine traceability.", nameof(expiration));
        RevisedExpiration = expiration;
        ExpirationRevision = checked(ExpirationRevision + 1);
    }

    internal static StockIntakeLine Create(StockIntake intake, BusinessProduct product, ProductUnit unit, decimal quantity, decimal? cost,
        string? manufacturerBatch, DateOnly? expiration, long sequence, StockIntakeKind kind)
    {
        if (product.TenantId != intake.TenantId || !product.IsActive || unit.TenantId != intake.TenantId ||
            unit.BusinessProductId != product.Id || !unit.IsActive || quantity <= 0 || cost < 0 ||
            kind == StockIntakeKind.Purchase && !cost.HasValue || sequence <= 0 ||
            expiration == DateOnly.MinValue || expiration == DateOnly.MaxValue)
            throw new ArgumentException("Invalid intake lot.");
        var batch = PurchasingFields.Optional(manufacturerBatch, 128);
        if (product.ProductType == ProductType.Medicine && (batch is null || expiration is null) ||
            product.ProductType == ProductType.Retail && batch is not null)
            throw new ArgumentException("The lot and expiration must match the product type.");
        var baseQuantity = unit.ToBaseQuantity(quantity);
        if (cost is > 0) _ = ProductUnit.ConvertExactly(quantity, cost.Value);
        return new StockIntakeLine
        {
            Id = Guid.CreateVersion7(), TenantId = intake.TenantId, IntakeId = intake.Id, BusinessProductId = product.Id,
            ProductUnitId = unit.Id, ProductName = product.Name, UnitName = unit.Name, ConversionToBase = unit.ConversionToBase,
            Quantity = quantity, QuantityBase = baseQuantity, Cost = cost, Kind = kind, ManufacturerBatch = batch, Expiration = expiration,
            Sequence = sequence, LotCode = intake.IntakeDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture) +
                "-LOT-" + sequence.ToString("D3", CultureInfo.InvariantCulture)
        };
    }
}
