using System.Globalization;
using System.Xml;
using ClosedXML.Excel;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Inventory;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Infrastructure.Modules.Catalog.ProductImport;

namespace MediPOS.Infrastructure.Modules.Inventory.Persistence;

public sealed class InventoryOpeningWorkbook : IInventoryOpeningWorkbook
{
    private const string Sheet = "Existencias iniciales";
    private const string Version = "MEDIPOS_EXISTENCIAS_V1";
    private static readonly string[] Headers = ["Código interno", "Cantidad base", "Costo por unidad base", "Lote", "Vencimiento (AAAA-MM-DD)"];

    public byte[] Template()
    {
        using var workbook = new XLWorkbook(ProductImportWorkbook.CreateLoadOptions());
        var sheet = workbook.AddWorksheet(Sheet);
        sheet.Columns(1, Headers.Length).Style.NumberFormat.Format = "@";
        sheet.Columns(1, Headers.Length).Width = 25;
        sheet.Cell(1, 1).Value = Version;
        for (var i = 0; i < Headers.Length; i++) sheet.Cell(2, i + 1).Value = Headers[i];
        sheet.Row(2).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(2);
        using var result = new MemoryStream();
        workbook.SaveAs(result, false, false);
        return result.ToArray();
    }

    public IReadOnlyList<InventoryOpeningRow> Read(Stream file, CancellationToken token)
    {
        try
        {
            var numeric = ProductImportPackageValidation.Validate(file, token, Sheet);
            if (numeric.Count != 0) throw Invalid();
            file.Position = 0;
            using var workbook = new XLWorkbook(file, ProductImportWorkbook.CreateLoadOptions());
            if (workbook.Worksheets.Count != 1 || !workbook.Worksheets.TryGetWorksheet(Sheet, out var sheet) ||
                Text(sheet.Cell(1, 1)) != Version ||
                sheet.CellsUsed(XLCellsUsedOptions.Contents).Any(cell => cell.Address.ColumnNumber > Headers.Length ||
                    cell.Address.RowNumber == 1 && cell.Address.ColumnNumber != 1))
                throw Invalid();
            for (var i = 0; i < Headers.Length; i++)
                if (Text(sheet.Cell(2, i + 1)) != Headers[i]) throw Invalid();
            var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 2;
            if (last is < 3 or > InventoryOpening.MaximumLines + 2) throw Invalid();
            var rows = new List<InventoryOpeningRow>();
            for (var number = 3; number <= last; number++)
            {
                token.ThrowIfCancellationRequested();
                var values = Enumerable.Range(1, Headers.Length).Select(i => Text(sheet.Cell(number, i))).ToArray();
                if (values.All(string.IsNullOrEmpty)) continue;
                DateOnly? expiration = null;
                if (values[4].Length != 0)
                {
                    if (!DateOnly.TryParseExact(values[4], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                        throw Invalid();
                    expiration = day;
                }
                if (!TryExact(values[1], out var quantity) || !TryExact(values[2], out var cost)) throw Invalid();
                rows.Add(new(values[0], quantity, cost, values[3], expiration));
            }
            return rows.Count > 0 ? rows : throw Invalid();
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException or FormatException or XmlException)
        { throw Invalid(); }
    }

    private static string Text(IXLCell cell) => cell.DataType switch
    {
        XLDataType.Blank => "",
        XLDataType.Text => cell.GetString().Trim(),
        _ => throw Invalid(),
    };

    private static bool TryExact(string value, out decimal result)
    {
        result = 0;
        if (value.Length is < 1 or > 60 || value.Count(c => c == '.') > 1 ||
            value.Any(c => !char.IsAsciiDigit(c) && c != '.'))
            return false;
        var parts = value.Split('.');
        var integer = parts[0].TrimStart('0');
        var fraction = parts.Length == 2 ? parts[1].TrimEnd('0') : "";
        if (parts[0].Length == 0 || parts.Length == 2 && parts[1].Length == 0 ||
            fraction.Length > 28 || integer.Length + fraction.Length > 28)
            return false;
        return decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result);
    }

    private static ApplicationErrorException Invalid() => new(InventoryOpeningHandler.InvalidRows);
}
