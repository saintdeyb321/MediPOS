using MediPOS.SharedKernel;

namespace MediPOS.Domain.Modules.Catalog;

public enum WholesalePresentationPrice { Legacy, Override, Unavailable }

public sealed record PresentationSalePrices
{
    public decimal? Retail { get; }
    public WholesalePresentationPrice WholesaleMode { get; }
    public decimal? Wholesale { get; }

    public PresentationSalePrices(decimal? retail, WholesalePresentationPrice wholesaleMode, decimal? wholesale)
    {
        if (!Enum.IsDefined(wholesaleMode) || (wholesaleMode == WholesalePresentationPrice.Override) != wholesale.HasValue)
            throw new ArgumentException("An explicit wholesale price is required only in override mode.", nameof(wholesale));
        Validate(retail, nameof(retail));
        Validate(wholesale, nameof(wholesale));
        Retail = retail;
        WholesaleMode = wholesaleMode;
        Wholesale = wholesale;
    }

    private static void Validate(decimal? price, string parameter)
    {
        if (price is { } amount && (amount < 0m || amount > ExactMoney.MaximumAmount || decimal.Round(amount, 4) != amount))
            throw new ArgumentOutOfRangeException(parameter, "A price must fit numeric(18,4) exactly.");
    }
}
