using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Tenancy;
using MediPOS.Infrastructure.Modules.Catalog.Persistence;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.UnitTests.Modules.Catalog;

public sealed class CatalogDirectorySqlTests
{
    [Fact]
    public void GlobalLookupsApplyClinicalFiltersBeforeProjectionPage()
    {
        using var context = new MediPosDbContext(new DbContextOptionsBuilder<MediPosDbContext>().UseNpgsql().Options, new TenantDataContext());
        var sql = CatalogDirectoryReader.GlobalPage(context.GlobalProducts, 18_400, 50, "%_").ToQueryString();
        var where = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..sql.IndexOf("ORDER BY", StringComparison.Ordinal)];
        Assert.Contains("active_ingredients", where, StringComparison.Ordinal);
        Assert.Contains("normalized_strength", where, StringComparison.Ordinal);
        Assert.Contains("dosage_form", where, StringComparison.Ordinal);
        Assert.Contains("sanitary_registration", where, StringComparison.Ordinal);
        Assert.Contains("ILIKE", where, StringComparison.Ordinal);
        Assert.Contains("ESCAPE", where, StringComparison.Ordinal);
    }

    [Fact]
    public void FilteredCatalogDirectoryTranslatesIngredientSearchAndPaginatesAfterThePredicates()
    {
        using var context = new MediPosDbContext(new DbContextOptionsBuilder<MediPosDbContext>().UseNpgsql().Options, new TenantDataContext());
        var tenant = Guid.NewGuid();
        context.SelectTenant(tenant);
        var sql = CatalogDirectoryReader.ProductPage(context.BusinessProducts, tenant, 50, 25,
            new(@"%_\", Guid.NewGuid(), CatalogProductStatus.Inactive)).ToQueryString();

        var predicate = sql[sql.IndexOf("WHERE", StringComparison.Ordinal)..sql.IndexOf("ORDER BY", StringComparison.Ordinal)];
        Assert.Contains("tenant_id", predicate, StringComparison.Ordinal);
        Assert.Contains("category_id", predicate, StringComparison.Ordinal);
        Assert.Contains("is_active", predicate, StringComparison.Ordinal);
        Assert.Contains("medicine_active_ingredients", predicate, StringComparison.Ordinal);
        Assert.Contains("ILIKE", predicate, StringComparison.Ordinal);
        Assert.Contains("ESCAPE", predicate, StringComparison.Ordinal);
        Assert.Contains(@"\%\_\\", sql, StringComparison.Ordinal);
        var ordering = sql[sql.IndexOf("ORDER BY", StringComparison.Ordinal)..];
        Assert.Matches(@"ORDER BY \w+\.name ILIKE .+ DESC", ordering);
        Assert.Matches(@", \w+\.name, \w+\.id\s+LIMIT \S+ OFFSET \S+", ordering);
    }
}
