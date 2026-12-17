using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.Catalog.SearchProducts;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MediPOS.Infrastructure.Modules.Catalog.Persistence;

internal static class PosProductProjection
{
    // QuantityAvailableBase is the inventory ledger's residual balance. Medicine lots with no
    // documented expiration are ineligible, as are expired lots on the local inventory date.
    internal const string EligibleLotSql =
        "lot.quantity_available_base > lot.reserved_quantity_base AND (lot.expiration_date >= @today OR (p.product_type = 'retail' AND lot.expiration_date IS NULL))";

    internal static async Task SetReadOnlyAsync(MediPosDbContext context, IDbContextTransaction transaction, CancellationToken token)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = "SET TRANSACTION READ ONLY";
        await command.ExecuteNonQueryAsync(token);
    }

    internal static async Task<Dictionary<Guid, Attributes>> ReadAttributesAsync(
        MediPosDbContext context, Guid[] productIds, bool presentationPricing, CancellationToken token)
    {
        if (productIds.Length == 0)
            return [];

        var products = await context.BusinessProducts.AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .Select(product => new { product.Id, product.Medicine, Version = EF.Property<uint>(product, "Version") })
            .ToListAsync(token);
        var units = await context.ProductUnits.AsNoTracking()
            .Where(unit => productIds.Contains(unit.BusinessProductId) && unit.IsActive)
            .OrderByDescending(unit => unit.IsBaseUnit).ThenBy(unit => unit.Name).ThenBy(unit => unit.Id)
            .ToListAsync(token);
        var unitsByProduct = units.ToLookup(unit => unit.BusinessProductId);

        return products.ToDictionary(product => product.Id, product => new Attributes(
            PosMedicineSummary.From(product.Medicine),
            unitsByProduct[product.Id].Select(unit => presentationPricing
                ? ProductUnitDetails.From(unit) with { PresentationPrice = PresentationPriceView.From(unit, product.Version) }
                : ProductUnitDetails.From(unit)).ToArray()));
    }

    internal sealed record Attributes(PosMedicineSummary? Medicine, IReadOnlyList<ProductUnitDetails> Units);
}
