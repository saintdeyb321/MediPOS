using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Application.Modules.Catalog;

public sealed record CatalogProductView(BusinessProductDetails Product, IReadOnlyList<ProductUnitDetails> Units, string Revision = "");
public enum CatalogProductStatus { All, Active, Inactive }
public sealed record CatalogProductFilters(string Text = "", Guid? CategoryId = null, CatalogProductStatus Status = CatalogProductStatus.All, ProductType? Type = null)
{
    public const int MaximumTextLength = 128;
}

public interface ICatalogDirectoryReader
{
    Task<IReadOnlyList<CategoryDetails>> CategoriesAsync(int offset, int limit, CancellationToken token);
    Task<IReadOnlyList<CategoryDetails>> CommercialCategoriesAsync(Guid tenantId, int offset, int limit, CancellationToken token,
        bool includeInactive = false, string search = "", bool includeCounts = false, bool onlyInactive = false) => CategoriesAsync(offset, limit, token);
    Task<IReadOnlyList<GlobalProductDetails>> GlobalProductsAsync(int offset, int limit, CancellationToken token, string search = "", Guid? unadoptedTenant = null, Guid? adoptionTenant = null);
    Task<IReadOnlyList<BusinessProductDetails>> ProductsAsync(Guid tenantId, int offset, int limit, CancellationToken token, CatalogProductFilters? filters = null);
    Task<CatalogProductView?> ProductAsync(Guid tenantId, Guid productId, CancellationToken token);
}
public sealed record CatalogCapabilities(bool PresentationPricingEnabled);

public sealed class CatalogDirectoryQueries(ICatalogDirectoryReader reader, ITenantOperationAuthorizer authorization, PresentationPricingOptions? pricing = null)
{
    public async Task<CatalogCapabilities> CapabilitiesAsync(Guid tenantId, CancellationToken token)
    {
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        return new(pricing?.Enabled == true);
    }
    public Task<IReadOnlyList<CategoryDetails>> CategoriesAsync(Guid tenantId, int offset, int limit, CancellationToken token,
        bool includeInactive = false, string search = "", bool onlyInactive = false) =>
        ReadAdminAsync(tenantId, offset, limit, () => reader.CommercialCategoriesAsync(tenantId, offset, limit, token,
            includeInactive, PlatformGlobalCatalogQueries.Validate(offset, limit, search), includeCounts: true, onlyInactive: onlyInactive), token);
    public async Task<IReadOnlyList<GlobalProductDetails>> GlobalProductsAsync(Guid tenantId, int offset, int limit, CancellationToken token, string search = "", bool unadopted = false, bool includeAdoption = false)
    {
        search = PlatformGlobalCatalogQueries.Validate(offset, limit, search);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        var rows = await reader.GlobalProductsAsync(offset, limit, token, search, unadopted ? tenantId : null, includeAdoption ? tenantId : null).ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        return rows;
    }
    public Task<IReadOnlyList<BusinessProductDetails>> ProductsAsync(Guid tenantId, int offset, int limit, CancellationToken token,
        CatalogProductFilters? filters = null)
    {
        filters ??= new();
        if (filters.Text.Length > CatalogProductFilters.MaximumTextLength || filters.Text.Contains('\0') ||
            filters.CategoryId == Guid.Empty || !Enum.IsDefined(filters.Status))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);

        var normalized = filters with { Text = filters.Text.Trim() };
        return ReadAdminAsync(tenantId, offset, limit, () => reader.ProductsAsync(tenantId, offset, limit, token, normalized), token);
    }
    public Task<CatalogProductView> ProductAsync(Guid tenantId, Guid branchId, Guid productId, CancellationToken token) =>
        ReadProductAsync(tenantId, branchId, productId, TenantOperation.ProductSearch, token);
    public Task<CatalogProductView> OwnerProductAsync(Guid tenantId, Guid productId, CancellationToken token) =>
        ReadProductAsync(tenantId, null, productId, TenantOperation.Administration, token);
    private async Task<CatalogProductView> ReadProductAsync(Guid tenantId, Guid? branchId, Guid productId, TenantOperation operation, CancellationToken token)
    {
        if (productId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, operation, token).ConfigureAwait(false);
        var result = await reader.ProductAsync(tenantId, productId, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(new("catalog.product_not_found", ErrorCategory.NotFound, "Product was not found."));
        await authorization.RequireAsync(tenantId, branchId, null, operation, token).ConfigureAwait(false);
        return result;
    }
    private async Task<T> ReadAdminAsync<T>(Guid tenantId, int offset, int limit, Func<Task<T>> read, CancellationToken token)
    {
        if (offset is < 0 or > 10_000 || limit is < 1 or > 100) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        var result = await read().ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        return result;
    }
}

public sealed class PlatformGlobalCatalogQueries(ICatalogDirectoryReader reader, IPlatformAdministration administration)
{
    public const int MaximumOffset = 100_000;

    public async Task<IReadOnlyList<GlobalProductDetails>> ReadAsync(int offset, int limit, string search, CancellationToken token)
    {
        var actor = await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        var products = await reader.GlobalProductsAsync(offset, limit, token, Validate(offset, limit, search)).ConfigureAwait(false);
        await PlatformAdministrationAccess.RequireAsync(administration, actor, token).ConfigureAwait(false);
        return products;
    }

    internal static string Validate(int offset, int limit, string search) =>
        offset is >= 0 and <= MaximumOffset && limit is >= 1 and <= 100 && search.Length <= CatalogProductFilters.MaximumTextLength && !search.Any(char.IsControl)
            ? search.Trim() : throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
}
