using MediPOS.Domain.Modules.Catalog;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Catalog.Persistence;

internal static class CatalogIdentityConflict
{
    public static async Task<bool> ExistsAsync(MediPosDbContext context, BusinessProduct product, CancellationToken token, bool editing = false)
    {
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Catalog identity checks require the writer's transaction.");

        // One transaction lock for every catalog identity writer, including each independently committed Excel row.
        var lockKey = $"catalog-identity/{product.TenantId:D}";
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", token).ConfigureAwait(false);

        var existing = context.BusinessProducts.AsNoTracking().Where(row => row.TenantId == product.TenantId);
        if (product.GlobalProductId is { } reference)
            return await existing.AnyAsync(row => row.Id != product.Id && row.GlobalProductId == reference, token).ConfigureAwait(false);

        var candidates = await existing.Where(row => row.GlobalProductId == null && row.ProductType == product.ProductType)
            .Select(row => new { row.Id, row.Name, row.BrandOrLaboratory, row.Barcode, Key = row.Medicine == null ? null : row.Medicine.EquivalenceKey })
            .ToListAsync(token).ConfigureAwait(false);
        var name = Category.NameKey(product.Name);
        var brand = Category.NameKey(product.BrandOrLaboratory);
        var key = product.Medicine?.EquivalenceKey;
        // Keep metadata corrections possible for existing historical duplicates when their identity is unchanged.
        if (editing && candidates.Any(row => row.Id == product.Id && Category.NameKey(row.Name) == name &&
            Category.NameKey(row.BrandOrLaboratory) == brand && (product.ProductType == ProductType.Medicine ? row.Key == key : row.Barcode == product.Barcode)))
            return false;

        return candidates.Any(row => row.Id != product.Id && Category.NameKey(row.Name) == name &&
            Category.NameKey(row.BrandOrLaboratory) == brand && (product.ProductType == ProductType.Medicine
                ? key is not null && row.Key == key
                : product.Barcode == null || row.Barcode == null || row.Barcode == product.Barcode));
    }
}
