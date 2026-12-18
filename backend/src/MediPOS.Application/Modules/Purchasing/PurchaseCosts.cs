using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

namespace MediPOS.Application.Modules.Purchasing;

public sealed record PurchaseCostObservation(Guid ProductId, Guid PurchaseId, DateOnly? CommercialDate,
    DateTimeOffset ConfirmedAt, Guid? SupplierId, string? SupplierName, string UnitName, decimal UnitCost, decimal ConversionToBase);

public interface IPurchaseCostReader
{
    Task<IReadOnlyList<PurchaseCostObservation>> ReadAsync(Guid tenantId, Guid[] products, Guid? supplierId, CancellationToken token);
    Task<IReadOnlyList<PurchaseCostObservation>> HistoryAsync(Guid tenantId, Guid productId, int offset, Guid? supplierId, CancellationToken token);
}

public sealed class PurchaseCosts(IPurchaseCostReader reader, ITenantOperationAuthorizer authorization)
{
    public async Task<IReadOnlyList<PurchaseCostObservation>> ReadAsync(Guid tenantId, Guid actor, Guid[] products,
        Guid? supplierId, CancellationToken token)
    {
        if (products.Length is < 1 or > 200 || products.Contains(Guid.Empty) || supplierId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        var result = await reader.ReadAsync(tenantId, products.Distinct().ToArray(), supplierId, token).ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        return result;
    }

    public async Task<IReadOnlyList<PurchaseCostObservation>> HistoryAsync(Guid tenantId, Guid actor, Guid productId, int offset, CancellationToken token, Guid? supplierId = null)
    {
        if (productId == Guid.Empty || supplierId == Guid.Empty || offset is < 0 or > 10000)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        var result = await reader.HistoryAsync(tenantId, productId, offset, supplierId, token).ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        return result;
    }
}
