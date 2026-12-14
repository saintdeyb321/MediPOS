using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog.SearchProducts;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Inventory;

namespace MediPOS.Application.Modules.Catalog;

public interface IOperationalCatalogReader
{
    Task<IReadOnlyList<BusinessProductDetails>> ReadAsync(Guid tenantId, string query, Guid? categoryId, int offset, int limit, CancellationToken token);
    Task<IReadOnlyList<PosProductMatch>> ReadPosAsync(Guid tenantId, Guid branchId, Guid? categoryId, Guid? productId,
        int offset, int limit, DateOnly today, CancellationToken token);
}
public sealed class OperationalCatalogQueries(IOperationalCatalogReader reader, ICatalogDirectoryReader directory,
    ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public async Task<IReadOnlyList<PosProductMatch>> ReadPosAsync(Guid tenantId, Guid branchId, Guid? categoryId,
        Guid? productId, int offset, int limit, CancellationToken token)
    {
        if (offset is < 0 or > 10000 || limit is < 1 or > 100 || categoryId == Guid.Empty || productId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.ProductSearch, token);
        var rows = await reader.ReadPosAsync(tenantId, branchId, categoryId, productId, offset, limit, InventoryCalendar.Today(clock), token);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.ProductSearch, token);
        return rows;
    }

    public async Task<IReadOnlyList<BusinessProductDetails>> ReadAsync(Guid tenantId, Guid branchId, string query, Guid? categoryId, int offset, int limit, CancellationToken token)
    {
        if (query.Length > 128 || offset is < 0 or > 10000 || limit is < 1 or > 100 || categoryId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.ProductSearch, token);
        var rows = await reader.ReadAsync(tenantId, query.Trim(), categoryId, offset, limit, token);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.ProductSearch, token);
        return rows;
    }
    public async Task<IReadOnlyList<CategoryDetails>> CategoriesAsync(Guid tenantId, Guid branchId, int offset, int limit, CancellationToken token)
    {
        if (offset is < 0 or > 10000 || limit is < 1 or > 100) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.ProductSearch, token);
        var rows = await directory.CommercialCategoriesAsync(tenantId, offset, limit, token);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.ProductSearch, token);
        return rows;
    }
}
