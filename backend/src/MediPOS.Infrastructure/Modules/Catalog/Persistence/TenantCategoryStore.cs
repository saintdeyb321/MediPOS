using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MediPOS.Infrastructure.Modules.Catalog.Persistence;

internal sealed class TenantCategoryStore(MediPosDbContext context) : ITenantCategoryStore
{
    public Task<Category?> FindOwnedAsync(Guid tenantId, Guid id, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return context.Categories.SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == id, token);
    }

    public async Task SaveAsync(Category category, bool creating, AuditLog audit, CancellationToken token)
    {
        if (category.TenantId is not { } tenant || context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Category maintenance requires its tenant provisioning scope.");
        // Category maintenance holds the tenant license row lock until commit.
        if (creating || context.Entry(category).Property(row => row.Name).OriginalValue != category.Name)
        {
            var nameKey = Category.NameKey(category.Name);
            var names = await context.Categories.AsNoTracking()
                .Where(row => row.TenantId == tenant && row.Id != category.Id)
                .Select(row => row.Name).ToListAsync(token);
            if (names.Any(name => Category.NameKey(name) == nameKey))
                throw Duplicate();
        }
        if (creating) context.Categories.Add(category);
        context.AddAudit(audit, tenant, AuditAction.CategoryMaintained, category.Id);
        try { await context.SaveAuditedChangesAsync(token); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_private_categories_name" })
        {
            throw Duplicate();
        }
    }

    private static ApplicationErrorException Duplicate() =>
        new(new("catalog.category_duplicate", ErrorCategory.Conflict, "This botica already has a category with that name."));
}
