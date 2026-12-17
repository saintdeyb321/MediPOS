using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Domain.Modules.Purchasing;

public enum PurchaseStatus { Draft, Confirmed }

public static class PurchaseStatusCodes
{
    public static string ToCode(PurchaseStatus status) => status switch
    {
        PurchaseStatus.Draft => "draft",
        PurchaseStatus.Confirmed => "confirmed",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
    public static PurchaseStatus FromCode(string code) => code switch
    {
        "draft" => PurchaseStatus.Draft,
        "confirmed" => PurchaseStatus.Confirmed,
        _ => throw new InvalidOperationException("Unknown persisted purchase status."),
    };
}

public sealed class Purchase
{
    private Purchase() { }
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid? SupplierId { get; private set; }
    public string? DocumentReference { get; private set; }
    public PurchaseStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public Guid CreatedByActorId { get; private set; }
    public Guid? ConfirmedByActorId { get; private set; }
    public DateOnly? CommercialDate { get; private set; }
    public string? SupplierNameSnapshot { get; private set; }
    public string? SupplierRucSnapshot { get; private set; }
    public string? BuyerRucSnapshot { get; private set; }
    public string? DocumentType { get; private set; }
    public string? DocumentSeries { get; private set; }
    public string? DocumentNumber { get; private set; }
    public string? DocumentarySource { get; private set; }
    public string? CurrencyCode { get; private set; }
    public string? PaymentCondition { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public decimal? DocumentaryTotal { get; private set; }

    public void SetCommercialTerms(DateOnly date, Supplier? supplier, string? buyerRuc, PurchaseDocument? document,
        string source, string? condition, DateOnly? dueDate, decimal total)
    {
        EnsureDraft();
        if (CommercialDate is not null || date == default || source is not ("manual" or "ubl") ||
            (source == "manual" && condition is not ("cash" or "credit")) ||
            (source == "ubl" && (condition is not null || document is null)) ||
            (condition == "credit" ? dueDate is null || dueDate < date || supplier is null || total <= 0 : dueDate is not null) ||
            total < 0 || total > 9999999999999999.99m || decimal.Round(total, 2) != total ||
            supplier?.Id != SupplierId || (supplier is not null && (!supplier.IsActive || supplier.TenantId != TenantId)))
            throw new ArgumentException("Invalid purchase commercial terms.");
        if (document is not null)
        {
            document = PurchaseDocument.Normalize(document.Type, document.Series, document.Number);
            if (supplier?.Ruc is not { Length: 11 } ruc || !ruc.All(char.IsAsciiDigit) ||
                buyerRuc is not { Length: 11 } || !buyerRuc.All(char.IsAsciiDigit))
                throw new ArgumentException("The issuer and receiver are required for a document.");
            DocumentReference = document.Reference;
        }
        CommercialDate = date;
        SupplierNameSnapshot = supplier?.Name;
        SupplierRucSnapshot = supplier?.Ruc;
        BuyerRucSnapshot = buyerRuc;
        DocumentType = document?.Type;
        DocumentSeries = document?.Series;
        DocumentNumber = document?.Number;
        DocumentarySource = source;
        CurrencyCode = "PEN";
        PaymentCondition = condition;
        DueDate = dueDate;
        DocumentaryTotal = total;
    }

    public static Purchase Create(Guid tenantId, Guid branchId, Guid? supplierId, string? reference,
        Guid actorId, DateTimeOffset now)
    {
        if (tenantId == Guid.Empty || branchId == Guid.Empty || actorId == Guid.Empty || supplierId == Guid.Empty)
            throw new ArgumentException("Valid tenant, branch, optional supplier and actor identifiers are required.");
        return new Purchase
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            BranchId = branchId,
            SupplierId = supplierId,
            DocumentReference = PurchasingFields.Optional(reference, 256),
            Status = PurchaseStatus.Draft,
            CreatedByActorId = actorId,
            CreatedAt = now.ToUniversalTime(),
        };
    }

    public void EnsureDraft()
    {
        if (Status != PurchaseStatus.Draft) throw new InvalidOperationException("Confirmed purchases are terminal.");
    }

    public void ValidateConfirmation(IReadOnlyList<PurchaseLine> lines, IReadOnlyDictionary<Guid, BusinessProduct> products)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(products);
        if (lines.Count == 0) throw new ArgumentException("A purchase needs at least one line.");
        if (lines.Select(value => value.Id).Distinct().Count() != lines.Count)
            throw new ArgumentException("Purchase lines must be distinct.");
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.BusinessProductId, out var product))
                throw new ArgumentException("Every line requires a product.");
            line.ValidateForConfirmation(this, product);
        }
    }

    public void Confirm(IReadOnlyList<PurchaseLine> lines, IReadOnlyDictionary<Guid, BusinessProduct> products,
        Guid actorId, DateTimeOffset now)
    {
        if (actorId == Guid.Empty) throw new ArgumentException("Actor is required.", nameof(actorId));
        ValidateConfirmation(lines, products);
        Status = PurchaseStatus.Confirmed;
        ConfirmedByActorId = actorId;
        ConfirmedAt = now.ToUniversalTime();
    }
}
