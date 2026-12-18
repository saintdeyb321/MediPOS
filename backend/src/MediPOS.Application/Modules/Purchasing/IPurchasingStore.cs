using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Purchasing;

namespace MediPOS.Application.Modules.Purchasing;

// Handlers authorize the server identity and branch before accessing documentary/financial data.
public interface IPurchasingStore
{
    Task<Supplier?> FindSupplierAsync(Guid tenantId, Guid supplierId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Supplier>> FindSuppliersByRucAsync(Guid tenantId, string ruc, CancellationToken cancellationToken);
    Task AddSupplierAsync(Supplier supplier, CancellationToken cancellationToken);
    Task<Supplier?> ReadSupplierForMaintenanceAsync(Guid tenantId, Guid supplierId, CancellationToken token) => throw new NotSupportedException();
    Task<bool> HasSupplierDocumentHistoryAsync(Supplier supplier, CancellationToken token) => throw new NotSupportedException();
    Task SaveSupplierAsync(Supplier supplier, AuditLog audit, CancellationToken token) => throw new NotSupportedException();
    Task AddPurchaseAsync(Purchase purchase, CancellationToken cancellationToken);
    Task<bool> DocumentExistsAsync(Purchase purchase, CancellationToken cancellationToken);
    Task<Purchase?> LockPurchaseAsync(Guid tenantId, Guid purchaseId, CancellationToken cancellationToken);
    Task<Guid?> FindPurchaseBranchAsync(Guid tenantId, Guid purchaseId, CancellationToken cancellationToken);
    Task<Purchase?> LockPurchaseAsync(Guid tenantId, Guid purchaseId, Guid branchId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PurchaseLine>> FindLinesAsync(Guid tenantId, Guid purchaseId, CancellationToken cancellationToken);
    Task<bool> HasSupplierInvoiceAsync(Guid tenantId, Guid purchaseId, CancellationToken token) => Task.FromResult(false);
    Task ReplaceLinesAsync(Purchase purchase, IReadOnlyList<PurchaseLine> lines, CancellationToken cancellationToken);
    Task SaveConfirmationAsync(Purchase purchase, AuditLog audit, CancellationToken cancellationToken);
    Task<IReadOnlyList<Purchase>> FindByDocumentReferenceAsync(Guid tenantId, string reference, CancellationToken cancellationToken);
    Task<IReadOnlyList<Purchase>> FindByDocumentReferenceAsync(Guid tenantId, string reference, Guid? branchId, int offset, int limit, CancellationToken cancellationToken);
}

public sealed record PurchaseDetails(Guid Id, Guid BranchId, Guid? SupplierId, string? DocumentReference,
    string Status, DateTimeOffset CreatedAt, DateTimeOffset? ConfirmedAt, Guid CreatedByActorId, Guid? ConfirmedByActorId,
    DateOnly? CommercialDate = null, string? SupplierNameSnapshot = null, string? DocumentarySource = null,
    string? CurrencyCode = null, string? PaymentCondition = null, DateOnly? DueDate = null, decimal? DocumentaryTotal = null,
    string? DocumentType = null, string? DocumentSeries = null, string? DocumentNumber = null)
{
    public static PurchaseDetails From(Purchase purchase) => new(purchase.Id, purchase.BranchId, purchase.SupplierId,
        purchase.DocumentReference, PurchaseStatusCodes.ToCode(purchase.Status), purchase.CreatedAt,
        purchase.ConfirmedAt, purchase.CreatedByActorId, purchase.ConfirmedByActorId, purchase.CommercialDate,
        purchase.SupplierNameSnapshot, purchase.DocumentarySource, purchase.CurrencyCode, purchase.PaymentCondition, purchase.DueDate,
        purchase.DocumentaryTotal, purchase.DocumentType, purchase.DocumentSeries, purchase.DocumentNumber);
}
