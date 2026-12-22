using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Application.Modules.Catalog;

public interface ITenantCategoryStore
{
    Task<Category?> FindOwnedAsync(Guid tenantId, Guid id, CancellationToken token);
    Task SaveAsync(Category category, bool creating, AuditLog audit, CancellationToken token);
}

public sealed record CategoryObservation(string Name, bool IsActive);

public sealed class TenantCategoryMaintenance(ITenantCategoryStore store, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public async Task<CategoryDetails> SaveAsync(Guid tenantId, Guid? id, string name, bool active, CategoryObservation? expected,
        Guid actor, CancellationToken token)
    {
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token);
        if (!string.IsNullOrWhiteSpace(name) && Category.IsMedicineSystemName(name))
            throw new ApplicationErrorException(CatalogErrors.CategoryProductTypeMismatch);
        await using var scope = await provisioning.BeginAsync(tenantId, token) ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token);
        var at = clock.GetUtcNow();
        var creating = !id.HasValue;
        Category category;
        string? before = null;
        try
        {
            if (creating) category = Category.CreateForTenant(tenantId, name, at);
            else
            {
                category = await store.FindOwnedAsync(tenantId, id!.Value, token) ?? throw new ApplicationErrorException(CatalogErrors.CategoryNotFound);
                if (expected is null || category.Name != expected.Name || category.IsActive != expected.IsActive)
                    throw new ApplicationErrorException(new("catalog.category_changed", ErrorCategory.Conflict, "The category has changed."));
                before = Snapshot(category);
                category.Maintain(tenantId, name, active);
            }
        }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        var audit = AuditTrail.Record(tenantId, actor, AuditAction.CategoryMaintained, category.Id, at, before, Snapshot(category));
        await store.SaveAsync(category, creating, audit, token);
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token);
        await scope.CompleteAsync(token);
        return CategoryDetails.From(category);
    }

    private static string Snapshot(Category category) => JsonSerializer.Serialize(new { name = category.Name, isActive = category.IsActive });
}
