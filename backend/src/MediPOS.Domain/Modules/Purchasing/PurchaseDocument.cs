namespace MediPOS.Domain.Modules.Purchasing;

public sealed record PurchaseDocument(string Type, string Series, string Number)
{
    public static PurchaseDocument Normalize(string? type, string? series, string? number)
    {
        var documentType = PurchasingFields.Required(type, 2);
        var documentSeries = PurchasingFields.Required(series, 8).ToUpperInvariant();
        var documentNumber = PurchasingFields.Required(number, 20);
        if (documentType.Length != 2 || !documentType.All(char.IsAsciiDigit) ||
            !documentSeries.All(char.IsAsciiLetterOrDigit) || !documentNumber.All(char.IsAsciiDigit))
            throw new ArgumentException("Invalid purchase document identity.");
        documentNumber = documentNumber.TrimStart('0');
        if (documentNumber.Length == 0) throw new ArgumentException("Document number must be positive.");
        return new(documentType, documentSeries, documentNumber);
    }

    public string Reference => $"{Series}-{Number}";
}
