using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Application.Modules.Catalog;

public sealed record PresentationPricingOptions(bool Enabled);

public sealed record PresentationPriceView(uint Version, decimal? Retail, WholesalePresentationPrice WholesaleMode, decimal? Wholesale)
{
    public static PresentationPriceView From(ProductUnit unit, uint version) =>
        new(version, unit.RetailPricePerPresentation, unit.WholesalePriceMode, unit.WholesalePricePerPresentation);
}
