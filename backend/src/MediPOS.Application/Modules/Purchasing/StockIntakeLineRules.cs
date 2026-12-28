using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Application.Modules.Purchasing;

internal static class StockIntakeLineRules
{
    private static readonly HashSet<string> DiscreteUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        "unidad", "pieza", "tableta", "comprimido", "cápsula", "ampolla", "sobre", "frasco", "caja", "blíster", "blister"
    };

    public static bool InvalidFraction(ProductType productType, string? baseUnit, bool purchase,
        decimal quantity, decimal baseQuantity, bool needsDistribution) =>
        decimal.Truncate(baseQuantity) != baseQuantity &&
        (purchase && (productType == ProductType.Medicine || baseUnit is not null && DiscreteUnits.Contains(baseUnit.Trim())) ||
            needsDistribution && decimal.Truncate(quantity) != quantity);
}
