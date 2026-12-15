namespace MediPOS.Application.Modules.Catalog;

internal static class BusinessSku
{
    public static string Generate() => "MP-" + Guid.CreateVersion7().ToString("N");
}
