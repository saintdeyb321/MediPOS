using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Purchasing.CreateSupplier;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;

namespace MediPOS.Application.Modules.Purchasing;

public sealed record PurchaseView(PurchaseDetails Purchase, IReadOnlyList<PurchaseLineDetails> Lines, bool FromSupplierInvoice = false)
{
    public string Revision => PurchaseRevision.For(Purchase.Id, Lines);
    public IReadOnlyList<PurchaseDistributionStatus> Distribution { get; init; } = [];
}
public interface IPurchaseDirectoryReader
{
    Task<IReadOnlyList<SupplierDetails>> SuppliersAsync(Guid tenantId, int offset, int limit, CancellationToken token, string? search = null, bool includeInactive = false);
    Task<PurchaseView?> PurchaseAsync(Guid tenantId, Guid branchId, Guid purchaseId, CancellationToken token);
    Task<IReadOnlyList<PurchaseDetails>> HistoryAsync(Guid tenantId, Guid? branchId, int offset, int limit, CancellationToken token, string? search = null, Guid? supplierId = null) =>
        throw new NotSupportedException();
}
public sealed class PurchaseDirectoryQueries(IPurchaseDirectoryReader reader, ITenantOperationAuthorizer authorization)
{
    public async Task<IReadOnlyList<PurchaseDetails>> HistoryAsync(Guid tenantId, Guid? branchId, int offset, int limit, CancellationToken token, string? search = null, Guid? supplierId = null)
    {
        if (branchId == Guid.Empty || supplierId == Guid.Empty || offset is < 0 or > 10_000 || limit is < 1 or > 100 || search?.Length > 128)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var operation = branchId.HasValue ? TenantOperation.Purchasing : TenantOperation.Administration;
        await authorization.RequireAsync(tenantId, branchId, null, operation, token);
        var result = await reader.HistoryAsync(tenantId, branchId, offset, limit, token, search?.Trim(), supplierId);
        await authorization.RequireAsync(tenantId, branchId, null, operation, token);
        return result;
    }
    public Task<IReadOnlyList<SupplierDetails>> SuppliersAsync(Guid tenantId, Guid branchId, int offset, int limit, CancellationToken token, string? search = null) =>
        ReadSuppliersAsync(tenantId, branchId, TenantOperation.Purchasing, offset, limit, token, search);
    public Task<IReadOnlyList<SupplierDetails>> OwnerSuppliersAsync(Guid tenantId, int offset, int limit, CancellationToken token, string? search = null, bool includeInactive = false) =>
        ReadSuppliersAsync(tenantId, null, TenantOperation.Administration, offset, limit, token, search, includeInactive);

    private async Task<IReadOnlyList<SupplierDetails>> ReadSuppliersAsync(Guid tenantId, Guid? branchId, TenantOperation operation, int offset, int limit, CancellationToken token, string? search = null, bool includeInactive = false)
    {
        if (offset is < 0 or > 10_000 || limit is < 1 or > 100 || search?.Length > 128) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, operation, token).ConfigureAwait(false);
        var result = await reader.SuppliersAsync(tenantId, offset, limit, token, search?.Trim(), includeInactive).ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, branchId, null, operation, token).ConfigureAwait(false);
        return result;
    }
    public async Task<PurchaseView> PurchaseAsync(Guid tenantId, Guid branchId, Guid purchaseId, CancellationToken token)
    {
        if (purchaseId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Purchasing, token).ConfigureAwait(false);
        var result = await reader.PurchaseAsync(tenantId, branchId, purchaseId, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(new("purchase.not_found", ErrorCategory.NotFound, "Purchase was not found."));
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Purchasing, token).ConfigureAwait(false);
        return result;
    }
}
