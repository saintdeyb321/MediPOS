namespace MediPOS.Domain.Modules.Inventory;

public sealed class InventoryOpening
{
    public const int MaximumLines = 200;
    private readonly List<InventoryOpeningLine> _lines = [];
    private InventoryOpening() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ActorId { get; private set; }
    public string Reference { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public IReadOnlyList<InventoryOpeningLine> Lines => _lines.AsReadOnly();

    public static InventoryOpening Create(Guid tenantId, Guid branchId, Guid actor, string reference, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty || branchId == Guid.Empty || actor == Guid.Empty ||
            string.IsNullOrWhiteSpace(reference) || reference.Trim().Length > 256)
            throw new ArgumentException("Opening requires branch, actor and source document reference.");
        return new() { Id = Guid.CreateVersion7(), TenantId = tenantId, BranchId = branchId, ActorId = actor, Reference = reference.Trim(), CreatedAt = now.ToUniversalTime() };
    }

    public InventoryOpeningLine AddLine(Guid product, decimal quantity, decimal cost, string? batch, DateOnly? expiration, bool medicine)
    {
        if (_lines.Count >= MaximumLines) throw new InvalidOperationException("Opening line limit exceeded.");
        var line = InventoryOpeningLine.Create(this, product, quantity, cost, batch, expiration, medicine);
        if (_lines.Any(row => row.BusinessProductId == product && row.BatchNumber == line.BatchNumber && row.ExpirationDate == expiration))
            throw new ArgumentException("Opening rows cannot repeat the same product, batch and expiration.");
        _lines.Add(line);
        return line;
    }
}

public sealed class InventoryOpeningLine
{
    private InventoryOpeningLine() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid OpeningId { get; private set; }
    public Guid BusinessProductId { get; private set; }
    public decimal QuantityBase { get; private set; }
    public decimal UnitCostBase { get; private set; }
    public string? BatchNumber { get; private set; }
    public DateOnly? ExpirationDate { get; private set; }

    internal static InventoryOpeningLine Create(InventoryOpening document, Guid product, decimal quantity, decimal cost,
        string? batch, DateOnly? expiration, bool medicine)
    {
        if (product == Guid.Empty || batch?.Trim().Length > 128 || medicine && (string.IsNullOrWhiteSpace(batch) || !expiration.HasValue))
            throw new ArgumentException("The product and required lot attributes must be present.");
        if (expiration == DateOnly.MinValue || expiration == DateOnly.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(expiration));
        if (quantity <= 0 || quantity > 9999999999999999.999999999999m || decimal.Round(quantity, 12) != quantity)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        if (cost < 0 || cost > 99999999999999.9999m || decimal.Round(cost, 4) != cost)
            throw new ArgumentOutOfRangeException(nameof(cost));
        return new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = document.TenantId,
            BranchId = document.BranchId,
            OpeningId = document.Id,
            BusinessProductId = product,
            QuantityBase = quantity,
            UnitCostBase = cost,
            BatchNumber = string.IsNullOrWhiteSpace(batch) ? null : batch.Trim(),
            ExpirationDate = expiration
        };
    }
}
