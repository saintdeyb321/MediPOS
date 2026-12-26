using System.Globalization;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Catalog.Persistence;

public sealed record DigemidCodeSearchOptions(bool Enabled);

public sealed class CatalogDirectoryReader(MediPosDbContext context, PresentationPricingOptions? pricing = null,
    DigemidCodeSearchOptions? digemidCodes = null) : ICatalogDirectoryReader
{
    public async Task<IReadOnlyList<CategoryDetails>> CategoriesAsync(int offset, int limit, CancellationToken token) =>
        (await context.Categories.AsNoTracking().Where(value => value.IsActive && value.TenantId == null).OrderBy(value => value.Id).Skip(offset).Take(limit).ToListAsync(token).ConfigureAwait(false))
        .Select(CategoryDetails.From).ToArray();

    public async Task<IReadOnlyList<CategoryDetails>> CommercialCategoriesAsync(Guid tenantId, int offset, int limit,
        CancellationToken token, bool includeInactive = false, string search = "", bool includeCounts = false, bool onlyInactive = false)
    {
        context.SelectTenant(tenantId);
        var rows = context.Categories.AsNoTracking().Where(category => category.TenantId == tenantId || category.TenantId == null);
        if (onlyInactive || !includeInactive) rows = rows.Where(category => category.IsActive != onlyInactive);
        if (search.Length > 0)
        {
            var pattern = LiteralPattern(search);
            rows = rows.Where(category => EF.Functions.ILike(category.Name, pattern, "\\"));
        }
        var page = rows.OrderBy(category => category.Name).ThenBy(category => category.Id).Skip(offset).Take(limit);
        if (!includeCounts) return (await page.ToListAsync(token).ConfigureAwait(false)).Select(CategoryDetails.From).ToArray();
        return await page.Select(category => new CategoryDetails(category.Id, category.Name, category.IsActive, category.CreatedAt, category.TenantId,
            context.BusinessProducts.Count(product => product.TenantId == tenantId && product.CategoryId == category.Id)))
            .ToArrayAsync(token).ConfigureAwait(false);
    }
    public async Task<IReadOnlyList<GlobalProductDetails>> GlobalProductsAsync(int offset, int limit, CancellationToken token,
        string search = "", Guid? unadoptedTenant = null, Guid? adoptionTenant = null)
    {
        var products = context.GlobalProducts.AsNoTracking();
        if (unadoptedTenant is { } tenantId)
        {
            context.SelectTenant(tenantId);
            products = products.Where(reference => reference.ProductType == ProductType.Medicine &&
                !context.BusinessProducts.Any(local => local.TenantId == tenantId && local.GlobalProductId == reference.Id));
        }
        if (adoptionTenant is { } adoptionScope)
        {
            context.SelectTenant(adoptionScope);
            products = products.Where(reference => reference.ProductType == ProductType.Medicine);
        }
        var page = await GlobalPage(products, offset, limit, search, SearchDigemidCode(search)).ToListAsync(token).ConfigureAwait(false);
        if (adoptionTenant is not { } scope || page.Count == 0)
            return page.Select(GlobalProductDetails.From).ToArray();
        var ids = page.Select(row => (Guid?)row.Id).ToArray();
        var adopted = await context.BusinessProducts.AsNoTracking()
            .Where(row => row.TenantId == scope && row.GlobalProductId != null && ids.Contains(row.GlobalProductId))
            .GroupBy(row => row.GlobalProductId!.Value)
            .Select(group => new { Id = group.Key, Active = group.Any(row => row.IsActive) })
            .ToDictionaryAsync(row => row.Id, row => row.Active, token).ConfigureAwait(false);
        return page.Select(row => GlobalProductDetails.From(row) with
        {
            AdoptedProductActive = adopted.TryGetValue(row.Id, out var active) ? active : null,
        }).ToArray();
    }

    private IQueryable<Guid>? SearchDigemidCode(string search) =>
        digemidCodes?.Enabled == true && search.Length is >= 1 and <= 32 && search.All(char.IsAsciiDigit)
            ? context.Database.SqlQuery<Guid>($"""SELECT global_product_id AS "Value" FROM public.published_digemid_products({search})""")
            : null;

    public static IQueryable<GlobalProduct> GlobalPage(IQueryable<GlobalProduct> products, int offset, int limit, string search,
        IQueryable<Guid>? officialCodeMatches = null)
    {
        var rows = products.Include(value => value.MedicineProfile).Where(value => value.IsActive);
        if (search.Length > 0)
        {
            var pattern = LiteralPattern(search);
            System.Linq.Expressions.Expression<Func<GlobalProduct, bool>> textMatches = product =>
                EF.Functions.ILike(product.Name, pattern, "\\") ||
                EF.Functions.ILike(product.BrandOrLaboratory, pattern, "\\") ||
                (product.MedicineProfile != null &&
                    (EF.Functions.ILike(product.MedicineProfile.Data.SanitaryRegistration ?? "", pattern, "\\") ||
                     EF.Functions.ILike(product.MedicineProfile.Data.NormalizedStrength, pattern, "\\") ||
                     EF.Functions.ILike(product.MedicineProfile.Data.DosageForm, pattern, "\\") ||
                     EF.Property<string[]>(product.MedicineProfile.Data, "_activeIngredients")
                        .Any(ingredient => EF.Functions.ILike(ingredient, pattern, "\\"))));
            if (officialCodeMatches is null)
                rows = rows.Where(textMatches);
            else
            {
                var textIds = products.Where(textMatches).Select(product => product.Id);
                return rows.Where(product => textIds.Contains(product.Id) || officialCodeMatches.Contains(product.Id))
                    .OrderByDescending(product => officialCodeMatches.Contains(product.Id)).ThenBy(product => product.Id).Skip(offset).Take(limit);
            }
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
        if (filters.Type is { } type) rows = rows.Where(product => product.ProductType == type);
        if (filters.CategoryId is { } category) rows = rows.Where(product => product.CategoryId == category);
        if (filters.Status != CatalogProductStatus.All)
        {
            var active = filters.Status == CatalogProductStatus.Active;
            rows = rows.Where(product => product.IsActive == active);
        }
        if (filters.Text.Length > 0)
        {
            var exact = EscapePattern(filters.Text);
            var prefix = exact + "%";
            var pattern = LiteralPattern(filters.Text);
            rows = rows.Where(product => EF.Functions.ILike(product.Name, pattern, "\\") ||
                EF.Functions.ILike(product.InternalCode, pattern, "\\") ||
                (product.Barcode != null && EF.Functions.ILike(product.Barcode, pattern, "\\")) ||
                EF.Functions.ILike(product.BrandOrLaboratory, pattern, "\\") ||
                (product.Medicine != null && EF.Property<string[]>(product.Medicine, "_activeIngredients")
                    .Any(ingredient => EF.Functions.ILike(ingredient, pattern, "\\"))));
            return rows.OrderByDescending(product => EF.Functions.ILike(product.Name, exact, "\\"))
                .ThenByDescending(product => EF.Functions.ILike(product.Name, prefix, "\\"))
                .ThenByDescending(product => EF.Functions.ILike(product.Name, pattern, "\\"))
                .ThenByDescending(product => product.Medicine != null && EF.Property<string[]>(product.Medicine, "_activeIngredients")
                    .Any(ingredient => EF.Functions.ILike(ingredient, pattern, "\\")))
                .ThenBy(product => product.Name).ThenBy(product => product.Id).Skip(offset).Take(limit);
        }
        return rows.OrderBy(product => product.Id).Skip(offset).Take(limit);
    }
    private static string LiteralPattern(string text) => "%" + EscapePattern(text) + "%";
    private static string EscapePattern(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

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
