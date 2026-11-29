using MediPOS.Domain.Modules.Catalog;
using MediPOS.SharedKernel;

namespace MediPOS.Domain.Modules.SalesPos;

public readonly record struct SalePrice
{
    public decimal Amount { get; }
    public bool PerPresentation { get; }

    private SalePrice(decimal amount, bool perPresentation)
    {
        Amount = amount;
        PerPresentation = perPresentation;
    }

    public decimal Total(decimal quantity, decimal baseQuantity) =>
        ExactMoney.MultiplyAndRoundToEven4(PerPresentation ? quantity : baseQuantity, Amount);

    public static SalePrice? Resolve(BusinessProduct product, PriceKind kind, PresentationSalePrices? configuration = null)
    {
        ArgumentNullException.ThrowIfNull(product);
        return kind switch
        {
            PriceKind.Retail => configuration?.Retail is { } retail ? new(retail, true) : new(product.RetailPrice, false),
            PriceKind.Wholesale when configuration?.WholesaleMode == WholesalePresentationPrice.Unavailable => null,
            PriceKind.Wholesale when configuration?.Wholesale is { } wholesale => new(wholesale, true),
            PriceKind.Wholesale => product.WholesalePrice is { } legacy ? new(legacy, false) : null,
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }
}
