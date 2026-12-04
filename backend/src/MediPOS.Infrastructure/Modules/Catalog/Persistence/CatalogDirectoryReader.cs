using System.Globalization;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Catalog.Persistence;

public sealed class CatalogDirectoryReader(MediPosDbContext context, PresentationPricingOptions? pricing = null) : ICatalogDirectoryReader
{
    public async Task<IReadOnlyList<CategoryDetails>> CategoriesAsync(int offset, int limit, CancellationToken token) =>
        (await context.Categories.AsNoTracking().Where(value => value.IsActive).OrderBy(value => value.Id).Skip(offset).Take(limit).ToListAsync(token).ConfigureAwait(false))
        .Select(CategoryDetails.From).ToArray();
    public async Task<IReadOnlyList<GlobalProductDetails>> GlobalProductsAsync(int offset, int limit, CancellationToken token, string search = "") =>
        (await GlobalPage(context.GlobalProducts.AsNoTracking(), offset, limit, search).ToListAsync(token).ConfigureAwait(false))
        .Select(GlobalProductDetails.From).ToArray();

    public static IQueryable<GlobalProduct> GlobalPage(IQueryable<GlobalProduct> products, int offset, int limit, string search)
    {
        var rows = products.Include(value => value.MedicineProfile).Where(value => value.IsActive);
        if (search.Length > 0)
        {
            var pattern = LiteralPattern(search);
            rows = rows.Where(product => EF.Functions.ILike(product.Name, pattern, "\\") ||
                EF.Functions.ILike(product.BrandOrLaboratory, pattern, "\\") ||
                (product.MedicineProfile != null &&
                    (EF.Functions.ILike(product.MedicineProfile.Data.SanitaryRegistration ?? "", pattern, "\\") ||
                     EF.Functions.ILike(product.MedicineProfile.Data.NormalizedStrength, pattern, "\\") ||
                     EF.Property<string[]>(product.MedicineProfile.Data, "_activeIngredients")
                        .Any(ingredient => EF.Functions.ILike(ingredient, pattern, "\\")))));
        }
        return rows.OrderBy(product => product.Id).Skip(offset).Take(limit);
    }

    public async Task<IReadOnlyList<BusinessProductDetails>> ProductsAsync(Guid tenantId, int offset, int limit, CancellationToken token,
        CatalogProductFilters? filters = null)
    {
        context.SelectTenant(tenantId);
        return (await ProductPage(context.BusinessProducts.AsNoTracking(), tenantId, offset, limit, filters ?? new()).ToListAsync(token).ConfigureAwait(false))
            .Select(BusinessProductDetails.From).ToArray();
    }

    public static IQueryable<BusinessProduct> ProductPage(IQueryable<BusinessProduct> products, Guid tenantId,
        int offset, int limit, CatalogProductFilters filters)
    {
        var rows = products.Where(product => product.TenantId == tenantId);
        if (filters.CategoryId is { } category) rows = rows.Where(product => product.CategoryId == category);
        if (filters.Status != CatalogProductStatus.All)
        {
            var active = filters.Status == CatalogProductStatus.Active;
            rows = rows.Where(product => product.IsActive == active);
        }
        if (filters.Text.Length > 0)
        {
            var pattern = LiteralPattern(filters.Text);
            rows = rows.Where(product => EF.Functions.ILike(product.Name, pattern, "\\") ||
                EF.Functions.ILike(product.InternalCode, pattern, "\\") ||
                EF.Functions.ILike(product.BrandOrLaboratory, pattern, "\\") ||
                (product.Medicine != null && EF.Property<string[]>(product.Medicine, "_activeIngredients")
                    .Any(ingredient => EF.Functions.ILike(ingredient, pattern, "\\"))));
        }
        return rows.OrderBy(product => product.Id).Skip(offset).Take(limit);
    }
    private static string LiteralPattern(string text) => "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    public async Task<CatalogProductView?> ProductAsync(Guid tenantId, Guid productId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var snapshot = await context.BusinessProducts.AsNoTracking().Where(value => value.Id == productId).AsSingleQuery()
            .Select(value => new
            {
                Product = value,
                Version = EF.Property<uint>(value, "Version"),
                Units = context.ProductUnits.Where(unit => unit.TenantId == tenantId && unit.BusinessProductId == value.Id)
                    .OrderBy(unit => unit.Id).ToList(),
            }).SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (snapshot is null) return null;
        var units = snapshot.Units.Select(unit => pricing?.Enabled == true
            ? ProductUnitDetails.From(unit) with { PresentationPrice = PresentationPriceView.From(unit, snapshot.Version) }
            : ProductUnitDetails.From(unit)).ToArray();
        return new(BusinessProductDetails.From(snapshot.Product), units, snapshot.Version.ToString(CultureInfo.InvariantCulture));
    }
}
