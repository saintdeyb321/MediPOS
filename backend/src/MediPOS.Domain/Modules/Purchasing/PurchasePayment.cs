namespace MediPOS.Domain.Modules.Purchasing;

public sealed class PurchasePayment
{
    private PurchasePayment() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid PurchaseId { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid RequestId { get; private set; }
    public decimal Amount { get; private set; }
    public Guid? ReversesPaymentId { get; private set; }
    public string Reference { get; private set; } = "";
    public DateTimeOffset RegisteredAt { get; private set; }

    public static PurchasePayment Record(Purchase purchase, Guid actorId, Guid requestId, decimal? amount,
        string reference, Guid? reversesPaymentId, IReadOnlyList<PurchasePayment> ledger, DateTimeOffset now)
    {
        if (purchase.Status != PurchaseStatus.Confirmed || purchase.PaymentCondition != "credit" || purchase.DocumentaryTotal is null ||
            actorId == Guid.Empty || requestId == Guid.Empty || ledger.Any(row => row.PurchaseId != purchase.Id || row.TenantId != purchase.TenantId))
            throw new InvalidOperationException("Payment requires a confirmed credit purchase.");
        decimal applied;
        if (reversesPaymentId is { } originalId)
        {
            var original = ledger.SingleOrDefault(row => row.Id == originalId && row.ReversesPaymentId is null);
            if (amount is not null || original is null || ledger.Any(row => row.ReversesPaymentId == originalId))
                throw new InvalidOperationException("Only an existing unreversed payment can be reversed.");
            applied = -original.Amount;
        }
        else
        {
            if (amount is null or <= 0 || decimal.Round(amount.Value, 2) != amount.Value ||
                amount.Value > purchase.DocumentaryTotal.Value - ledger.Sum(row => row.Amount))
                throw new InvalidOperationException("Payment exceeds the balance or has an invalid amount.");
            applied = amount.Value;
        }
        return new()
        {
            Id = Guid.CreateVersion7(), TenantId = purchase.TenantId, PurchaseId = purchase.Id, ActorId = actorId,
            RequestId = requestId, Amount = applied, ReversesPaymentId = reversesPaymentId,
            Reference = PurchasingFields.Required(reference, 256), RegisteredAt = now.ToUniversalTime()
        };
    }
}
