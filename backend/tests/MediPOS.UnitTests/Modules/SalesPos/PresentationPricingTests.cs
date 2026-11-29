using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.SalesPos;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.SalesPos;

namespace MediPOS.UnitTests.Modules.SalesPos;

public sealed class PresentationPricingTests
{
    [Fact]
    public void OptInRequiresCurrentVersionAmountAndFactorAndKeepsIndependentBaseQuantity()
    {
        var sale = SaleDomainTests.Draft();
        var product = SaleDomainTests.Product(sale.TenantId, 2m);
        var unit = SaleDomainTests.Unit(product, 10.125m).WithSalePrices(new(3.25m, WholesalePresentationPrice.Override, 2.45m));
        var accepted = new PresentationPriceReview(7, 2.45m, 10.125m);
        var line = PresentationSaleReview.Create(sale, product, unit, 2m, PriceKind.Wholesale, true, 7, accepted);
        Assert.Equal(4.9m, line.LineTotal);
        Assert.Equal(20.25m, line.BaseQuantity);
        Assert.Equal(7L, line.PresentationPriceVersion);
        foreach (var review in new[] { null, accepted with { Version = 6 }, accepted with { Amount = 2m }, accepted with { Conversion = 10m } })
        {
            var error = Assert.Throws<ApplicationErrorException>(() =>
                PresentationSaleReview.Create(sale, product, unit, 2m, PriceKind.Wholesale, true, 7, review));
            Assert.Equal(CatalogErrors.ConcurrentChange, error.Error);
        }
    }

    [Fact]
    public void DisabledWholesaleAndFeatureOffFailClosedWhileRetailCanFallBackToBase()
    {
        var sale = SaleDomainTests.Draft();
        var product = SaleDomainTests.Product(sale.TenantId, 2m, 1m);
        var unit = SaleDomainTests.Unit(product, 3m).WithSalePrices(new(null, WholesalePresentationPrice.Unavailable, null));
        Assert.Equal(6m, PresentationSaleReview.Create(sale, product, unit, 1m, PriceKind.Retail, true, 7, null).LineTotal);
        var unavailable = Assert.Throws<ApplicationErrorException>(() =>
            PresentationSaleReview.Create(sale, product, unit, 1m, PriceKind.Wholesale, true, 7, null));
        Assert.Equal(SalesPosErrors.WholesaleUnavailable, unavailable.Error);
        var gated = Assert.Throws<ApplicationErrorException>(() =>
            PresentationSaleReview.Create(sale, product, unit, 1m, PriceKind.Retail, false, 0, new(7, 2m, 3m)));
        Assert.Equal(CatalogErrors.ConcurrentChange, gated.Error);
    }
}
