using System.Text.Json.Serialization;
using MediPOS.SharedKernel;

namespace MediPOS.Domain.Modules.Catalog;

public sealed record ProductUnitDefinition(string Name, decimal ConversionToBase, bool IsBaseUnit, bool IsActive = true,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? RetailPricePerPresentation = null);
public sealed record ProductUnitChange(Guid? Id, string Name, decimal ConversionToBase, bool IsBaseUnit, bool IsActive,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? RetailPricePerPresentation = null);

public static class ProductUnitConfiguration
{
    public static IReadOnlyList<ProductUnit> Edit(Guid tenantId, Guid productId, IReadOnlyList<ProductUnit> existing,
        IReadOnlyList<ProductUnitChange> changes, ProductType? productType = null)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count is < 1 or > 100 || changes.Any(value => value is null) ||
            existing.Any(value => value.TenantId != tenantId || value.BusinessProductId != productId))
            throw new ArgumentException("A bounded complete configuration of the selected product is required.");
        var ids = changes.Where(value => value.Id.HasValue).Select(value => value.Id!.Value).ToArray();
        if (ids.Distinct().Count() != ids.Length || !ids.Order().SequenceEqual(existing.Select(value => value.Id).Order()))
            throw new ArgumentException("Every existing identifier must occur exactly once; removal and foreign identifiers are forbidden.");
        var result = new List<ProductUnit>();
        foreach (var change in changes)
        {
            var suppliedName = change.Name ?? throw new ArgumentException("A presentation name is required.");
            ProductUnit unit;
            if (change.Id is { } id)
            {
                var original = existing.Single(value => value.Id == id);
                if (original.ConversionToBase != change.ConversionToBase || original.IsBaseUnit != change.IsBaseUnit || change.RetailPricePerPresentation.HasValue)
                    throw new ArgumentException("An existing factor and base identity are immutable.");
                var name = string.Equals(original.Name, suppliedName.Trim(), StringComparison.Ordinal)
                    ? original.Name : ProductUnit.RequireDescriptiveName(suppliedName);
                unit = original.WithPresentation(name, change.IsActive);
            }
            else
            {
                if (productType == ProductType.Medicine && decimal.Truncate(change.ConversionToBase) != change.ConversionToBase)
                    throw new ArgumentException("Medicine presentations require a whole number of sale units.", nameof(changes));
                unit = ProductUnit.Create(tenantId, productId, tenantId, suppliedName, change.ConversionToBase, change.IsBaseUnit, change.IsActive);
                if (change.RetailPricePerPresentation is { } price)
                {
                    if (unit.IsBaseUnit || !unit.IsActive || !ExactMoney.IsCentAmount(price))
                        throw new ArgumentException("Only an active additional presentation may override the product price.");
                    unit = unit.WithSalePrices(new PresentationSalePrices(price, WholesalePresentationPrice.Legacy, null));
                }
            }
            if (existing.Any(value => value.Id != unit.Id && string.Equals(value.Name, unit.Name, StringComparison.Ordinal)))
                throw new ArgumentException("A name already occupied by another presentation cannot be reassigned.");
            result.Add(unit);
        }
        if (result.Count(value => value.IsBaseUnit) != 1 || result.Select(value => value.Name).Distinct(StringComparer.Ordinal).Count() != result.Count)
            throw new ArgumentException("Exactly one base and unique presentation names are required.");
        return result.AsReadOnly();
    }

    public static IReadOnlyList<ProductUnit> Create(Guid tenantId, BusinessProduct product, IEnumerable<ProductUnitDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(definitions);
        var values = definitions.ToArray();
        if (values.Any(value => value is null))
            throw new ArgumentException("Unit definitions cannot be null.", nameof(definitions));
        if (product.ProductType == ProductType.Medicine &&
            values.Any(value => decimal.Truncate(value.ConversionToBase) != value.ConversionToBase))
            throw new ArgumentException("Medicine presentations require a whole number of sale units.", nameof(definitions));
        var units = values.Select(value =>
        {
            var unit = ProductUnit.Create(tenantId, product.Id, product.TenantId, value.Name,
                value.ConversionToBase, value.IsBaseUnit, value.IsActive);
            if (value.RetailPricePerPresentation is not { } price) return unit;
            if (unit.IsBaseUnit || !ExactMoney.IsCentAmount(price))
                throw new ArgumentException("Only an additional presentation may override the product's base price.", nameof(definitions));
            return unit.WithSalePrices(new PresentationSalePrices(price, WholesalePresentationPrice.Legacy, null));
        }).ToArray();
        if (units.Count(value => value.IsBaseUnit) != 1)
            throw new ArgumentException("A complete unit configuration requires exactly one base unit.", nameof(definitions));
        if (units.Select(value => value.Name).Distinct(StringComparer.Ordinal).Count() != units.Length)
            throw new ArgumentException("Presentation names must be unique within a product.", nameof(definitions));
        return Array.AsReadOnly(units);
    }
}
