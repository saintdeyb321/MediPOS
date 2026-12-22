using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.SalesPos;
using MediPOS.SharedKernel;

namespace MediPOS.Application.Modules.SalesPos;

public static class PresentationSaleReview
{
    public static SaleLine Create(Sale sale, BusinessProduct product, ProductUnit unit, decimal quantity, PriceKind kind,
        bool enabled, uint currentVersion, PresentationPriceReview? review, bool commercialCents = true)
    {
        if (product.ProductType == ProductType.Medicine && !unit.IsBaseUnit)
            throw new ApplicationErrorException(SalesPosErrors.UnverifiedPackage);
        if (!enabled && review is not null) throw Changed();
        var price = SalePrice.Resolve(product, kind, enabled ? unit.SalePrices() : null)
            ?? throw new ApplicationErrorException(SalesPosErrors.WholesaleUnavailable);
        if (commercialCents && !ExactMoney.IsCentAmount(price.Amount))
            throw new ApplicationErrorException(SalesPosErrors.LegacyPricePrecision);
        if (!price.PerPresentation)
        {
            if (review is not null) throw Changed();
            return SaleLine.Create(sale, product, unit, quantity, kind, commercialCents);
        }
        if (review is null || currentVersion == 0 || review.Version != currentVersion ||
            review.Amount != price.Amount || review.Conversion != unit.ConversionToBase) throw Changed();
        return SaleLine.CreateWithPresentationPrice(sale, product, unit, quantity, kind, currentVersion, commercialCents);
    }

    public static void Revalidate(SaleLine line, BusinessProduct product, ProductUnit unit, bool enabled, uint version)
    {
        if (product.ProductType == ProductType.Medicine && !unit.IsBaseUnit)
            throw new ApplicationErrorException(SalesPosErrors.UnverifiedPackage);
        var price = SalePrice.Resolve(product, line.PriceKind, enabled ? unit.SalePrices() : null);
        if (!product.IsActive || !unit.IsActive || line.ConversionToBaseSnapshot != unit.ConversionToBase ||
            price is null || price.Value.PerPresentation != line.PresentationPriceVersion.HasValue ||
            line.UnitPriceSnapshot != price.Value.Amount || (line.PresentationPriceVersion is { } observed && observed != version))
            throw Changed();
    }

    private static ApplicationErrorException Changed() => new(CatalogErrors.ConcurrentChange);
}
