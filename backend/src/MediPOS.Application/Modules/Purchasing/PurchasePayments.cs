using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Purchasing;

namespace MediPOS.Application.Modules.Purchasing;

public interface IPurchasePaymentStore
{
    Task<Purchase?> FindPurchaseAsync(Guid tenantId, Guid purchaseId, CancellationToken token);
    Task<IReadOnlyList<PurchasePayment>> ReadAsync(Guid tenantId, Guid purchaseId, CancellationToken token);
    Task<IReadOnlyList<OutstandingPurchase>> OutstandingAsync(Guid tenantId, int offset, int limit, Guid? supplierId, CancellationToken token);
    Task SaveAsync(PurchasePayment payment, AuditLog audit, CancellationToken token);
}

public sealed record PurchasePaymentInput(decimal? Amount, string Reference, Guid? ReversesPaymentId = null);
public sealed record PurchasePaymentDetails(Guid Id, Guid RequestId, decimal Amount, string Reference, Guid? ReversesPaymentId, DateTimeOffset RegisteredAt)
{
    public static PurchasePaymentDetails From(PurchasePayment row) => new(row.Id, row.RequestId, row.Amount, row.Reference, row.ReversesPaymentId, row.RegisteredAt);
}

public sealed record PurchasePaymentBalance(decimal Principal, decimal Paid, decimal Balance, DateOnly DueDate, string Status,
    IReadOnlyList<PurchasePaymentDetails> Entries);
public sealed record OutstandingPurchase(Guid PurchaseId, Guid BranchId, string? Reference, string? Supplier, DateOnly DueDate,
    decimal Principal, decimal Paid);

public sealed class PurchasePayments(IPurchasingStore purchases, IPurchasePaymentStore payments, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    private static readonly ApplicationError InvalidPayment = new("purchasing.invalid_payment", ErrorCategory.Conflict, "The payment does not match the outstanding obligation.");

    public async Task<IReadOnlyList<OutstandingPurchase>> OutstandingAsync(Guid tenantId, Guid actorId, int offset, int limit, CancellationToken token, Guid? supplierId = null)
    {
        if (supplierId == Guid.Empty || offset is < 0 or > 10000 || limit is < 1 or > 50) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await AuthorizeAsync(tenantId, actorId, token).ConfigureAwait(false);
        var rows = await payments.OutstandingAsync(tenantId, offset, limit, supplierId, token).ConfigureAwait(false);
        await AuthorizeAsync(tenantId, actorId, token).ConfigureAwait(false);
        return rows;
    }

    public async Task<PurchasePaymentBalance> ReadAsync(Guid tenantId, Guid purchaseId, Guid actorId, CancellationToken token)
    {
        await AuthorizeAsync(tenantId, actorId, token).ConfigureAwait(false);
        var purchase = await payments.FindPurchaseAsync(tenantId, purchaseId, token).ConfigureAwait(false);
        var principal = Principal(purchase);
        var ledger = await payments.ReadAsync(tenantId, purchaseId, token).ConfigureAwait(false);
        await AuthorizeAsync(tenantId, actorId, token).ConfigureAwait(false);
        var paid = ledger.Sum(row => row.Amount);
        return new(principal, paid, principal - paid, purchase!.DueDate!.Value, paid == 0 ? "pending" : paid == principal ? "paid" : "partial",
            ledger.Select(PurchasePaymentDetails.From).ToArray());
    }

    public async Task<PurchasePaymentDetails> WriteAsync(Guid tenantId, Guid purchaseId, Guid actorId, Guid requestId,
        PurchasePaymentInput input, CancellationToken token)
    {
        await AuthorizeAsync(tenantId, actorId, token).ConfigureAwait(false);
        if (purchaseId == Guid.Empty || requestId == Guid.Empty || string.IsNullOrWhiteSpace(input.Reference) || input.Reference.Trim().Length > 256)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await using var scope = await PurchasingValidation.BeginAsync(tenantId, provisioning, clock, token).ConfigureAwait(false);
        await AuthorizeAsync(tenantId, actorId, token).ConfigureAwait(false);
        var purchase = await purchases.LockPurchaseAsync(tenantId, purchaseId, token).ConfigureAwait(false);
        _ = Principal(purchase);
        var ledger = await payments.ReadAsync(tenantId, purchaseId, token).ConfigureAwait(false);
        var original = ledger.SingleOrDefault(row => row.RequestId == requestId && row.ActorId == actorId);
        if (original is not null)
        {
            if (original.Reference != input.Reference.Trim() || original.ReversesPaymentId != input.ReversesPaymentId ||
                (original.ReversesPaymentId is null ? original.Amount != input.Amount : input.Amount is not null))
                throw new ApplicationErrorException(new("operation.intention_conflict", ErrorCategory.Conflict, "The original intention is bound to another request."));
            await scope.CompleteAsync(token).ConfigureAwait(false);
            return PurchasePaymentDetails.From(original);
        }
        var now = clock.GetUtcNow();
        if (!scope.AllowsOperation(now)) throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        PurchasePayment payment;
        try { payment = PurchasePayment.Record(purchase!, actorId, requestId, input.Amount, input.Reference, input.ReversesPaymentId, ledger, now); }
        catch (InvalidOperationException) { throw new ApplicationErrorException(InvalidPayment); }
        var audit = AuditTrail.Record(tenantId, actorId, payment.ReversesPaymentId is null ? AuditAction.PurchasePaymentRecorded : AuditAction.PurchasePaymentReversed,
            purchaseId, now, null, JsonSerializer.Serialize(new { payment.Id, payment.Amount, payment.ReversesPaymentId }));
        await payments.SaveAsync(payment, audit, token).ConfigureAwait(false);
        await AuthorizeAsync(tenantId, actorId, token).ConfigureAwait(false);
        await scope.CompleteAsync(token).ConfigureAwait(false);
        return PurchasePaymentDetails.From(payment);
    }

    private static decimal Principal(Purchase? purchase) => purchase switch
    {
        null => throw new ApplicationErrorException(PurchasingErrors.PurchaseNotFound),
        { Status: PurchaseStatus.Confirmed, PaymentCondition: "credit", DocumentaryTotal: { } total, DueDate: not null } => total,
        _ => throw new ApplicationErrorException(InvalidPayment)
    };

    private Task<AccessContext> AuthorizeAsync(Guid tenantId, Guid actorId, CancellationToken token) =>
        authorization.RequireAsync(tenantId, null, actorId, TenantOperation.Administration, token);
}
