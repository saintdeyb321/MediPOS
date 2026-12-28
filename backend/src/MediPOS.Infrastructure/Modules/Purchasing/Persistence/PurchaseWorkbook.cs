using System.Globalization;
using System.Xml;
using ClosedXML.Excel;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.Purchasing;
using MediPOS.Infrastructure.Modules.Catalog.ProductImport;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using ProductImportErrors = MediPOS.Application.Modules.Catalog.ProductImport.ProductImportErrors;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence;

internal sealed class PurchaseWorkbook : IPurchaseWorkbook
{
    private const string DataSheet = "Compra";
    private const string Version = "MEDIPOS_COMPRA_V1";
    private const string IntakeVersion = "MEDIPOS_INGRESO_V1";
    private const string IntakeVersion2 = "MEDIPOS_INGRESO_V2";
    private const string IntakeVersion3 = "MEDIPOS_INGRESO_V3";
    private const string IntakeDataSheet = "Ingreso";
    private const string MetadataSheet = "Metadatos";
    private static readonly string[] ReferenceSheets = ["Productos y unidades", "Sucursales", "Instrucciones"];
    private static readonly string[] Headers = ["SKU", "Producto (referencia)", "Presentación", "Factor (opcional)", "Cantidad", "Costo (S/)", "Lote", "Vencimiento", "Reparto sede=cantidad", "Subtotal (referencia)", "Saldo origen (referencia)"];
    private static readonly string[] IntakeHeaders = ["SKU", "Producto (referencia)", "Presentación", "Factor (opcional)", "Cantidad",
        "Costo por presentación (S/)", "Lote fabricante", "Vencimiento"];
    private static readonly string[] IntakeReferenceSheets = ["Productos y unidades", "Instrucciones"];
    private static readonly string[] IntakeSupportSheets = ["Catálogo", "Instrucciones", "Ejemplo", MetadataSheet];
    private static readonly string[] IntakeColumns = ["Código de producto", "Producto", "Presentación", "Cantidad",
        "Costo por presentación (S/)", "Lote fabricante", "Vencimiento", "Naturaleza"];

    private static readonly string[] GuidedIntakeColumns = ["Producto y presentación", "Cantidad", "Costo por presentación (S/)",
        "Lote fabricante", "Vencimiento", "Tipo de ingreso"];
    private static readonly int[] GuidedIntakeWidths = [72, 14, 29, 22, 16, 24];

    public byte[] Create(Guid tenantId, IReadOnlyList<CatalogProductView> products, IReadOnlyList<PurchaseWorkbookBranch> destinations,
        bool stockIntake = false)
    {
        if (stockIntake) return CreateIntake(tenantId, products);
        using var file = new XLWorkbook(ProductImportWorkbook.CreateLoadOptions());
        var data = file.AddWorksheet(DataSheet);
        Format(data, Headers);
        data.Cell(1, 1).Value = Version;
        data.Cell(1, 2).Value = tenantId.ToString("D");
        var directory = file.AddWorksheet(ReferenceSheets[0]);
        Format(directory, ["SKU", "Producto", "Presentación", "Factor a base"]);
        var number = 3;
        foreach (var (product, unit) in products.SelectMany(product => product.Units.Select(unit => (product.Product, Unit: unit))).Take(2000))
        {
            directory.Cell(number, 1).Value = product.InternalCode;
            directory.Cell(number, 2).Value = product.Name;
            directory.Cell(number, 3).Value = unit.Name;
            directory.Cell(number++, 4).Value = unit.ConversionToBase.ToString("G29", CultureInfo.InvariantCulture);
        }
        var branches = file.AddWorksheet(ReferenceSheets[1]);
        Format(branches, ["ID de sede", "Destino compatible"]);
        number = 3;
        foreach (var branch in destinations)
        {
            branches.Cell(number, 1).Value = branch.Id.ToString("D");
            branches.Cell(number++, 2).Value = branch.Name;
        }
        var instructions = file.AddWorksheet(ReferenceSheets[2]);
        instructions.Cell(1, 1).Value = "Una fila por lote o presentación. Usa SKU y presentación exactos. Campos de texto, decimales con punto, fecha AAAA-MM-DD. Hasta 200 líneas.";
        instructions.Cell(2, 1).Value = "Reparto opcional: ID de sede=cantidad;ID de sede=cantidad. La aplicación recalcula subtotales y saldo. La vista previa no ingresa stock.";
        instructions.Cell(3, 1).Value = "La hoja de referencias muestra hasta 2000 presentaciones. También puedes indicar códigos vigentes que no aparezcan en la hoja.";
        instructions.Column(1).Width = 90;
        instructions.Column(1).Style.Alignment.WrapText = true;
        using var output = new MemoryStream();
        file.SaveAs(output, false, false);
        return output.ToArray();
    }

    private static byte[] CreateIntake(Guid tenantId, IReadOnlyList<CatalogProductView> products)
    {
        using var file = new XLWorkbook(ProductImportWorkbook.CreateLoadOptions());
        var data = file.AddWorksheet(IntakeDataSheet);
        Header(data, GuidedIntakeColumns, GuidedIntakeWidths);
        data.Range("A2:F201").Style.NumberFormat.Format = "@";
        data.Range("B2:B201").Style.NumberFormat.Format = "0.###############";
        data.Range("C2:C201").Style.NumberFormat.Format = "\"S/ \"0.00#############";
        data.Range("E2:E201").Style.NumberFormat.Format = "yyyy-mm-dd";
        data.Range("A1:F201").SetAutoFilter();
        data.Range("F2:F201").CreateDataValidation().List("\"Nueva compra,Stock inicial\"", true);
        var quantity = data.Range("B2:B201").CreateDataValidation();
        quantity.Decimal.GreaterThan(0);
        quantity.ErrorMessage = "Ingresa una cantidad mayor a cero.";
        var cost = data.Range("C2:C201").CreateDataValidation();
        cost.Decimal.EqualOrGreaterThan(0);
        cost.ErrorMessage = "Ingresa un costo mayor o igual a cero.";

        var directory = file.AddWorksheet(IntakeSupportSheets[0]);
        Header(directory, ["Producto y presentación", "Código de producto", "Producto", "Presentación"], [72, 24, 56, 30]);
        var number = 2;
        foreach (var (product, unit) in products.Where(item => item.Product.IsActive)
            .SelectMany(item => item.Units.Where(unit => unit.IsActive).Select(unit => (item.Product, Unit: unit))).Take(2000))
        {
            directory.Cell(number, 1).Value = IntakeWorkbookSelection.Format(product, unit);
            directory.Cell(number, 2).Value = product.InternalCode;
            directory.Cell(number, 3).Value = product.Name;
            directory.Cell(number++, 4).Value = unit.Name;
        }
        if (number > 2)
        {
            directory.Range(1, 1, number - 1, 4).SetAutoFilter();
            file.DefinedNames.Add("IngresoOpciones", directory.Range(2, 1, number - 1, 1));
            data.Range("A2:A201").CreateDataValidation().List("IngresoOpciones", true);
        }
        else directory.Cell(2, 3).Value = "Agrega productos al catálogo y vuelve a descargar la plantilla.";

        var instructions = file.AddWorksheet(IntakeSupportSheets[1]);
        Header(instructions, ["Cómo llenar la plantilla"], [92]);
        instructions.Cell(2, 1).Value = "Elige una opción en Producto y presentación. Cada opción contiene las presentaciones activas del producto indicado.";
        instructions.Cell(3, 1).Value = "Usa una fila por presentación y lote, hasta 200 partidas. Si dejas el tipo vacío, se usa Nueva compra, o Stock inicial al importar desde ese asistente.";
        instructions.Cell(4, 1).Value = "El costo corresponde a una presentación. Para Stock inicial, si no conoces el costo original, déjalo vacío.";
        instructions.Cell(5, 1).Value = "Para medicamentos registra lote y vencimiento. Para otros productos el vencimiento es opcional.";
        instructions.Cell(6, 1).Value = "Usa AAAA-MM-DD. Si necesitas más de 15 cifras significativas, cambia la celda a Texto antes de escribir el importe o la cantidad.";
        instructions.Cell(7, 1).Value = "La lista contiene hasta 2.000 presentaciones activas. Para una presentación fuera de la lista, agrégala manualmente en MediPOS.";
        instructions.Cell(8, 1).Value = "Revisa el borrador en MediPOS. La importación solo prepara las partidas.";
        instructions.Range("A2:A8").Style.Alignment.WrapText = true;
        instructions.Rows(2, 8).Height = 32;

        var example = file.AddWorksheet(IntakeSupportSheets[2]);
        Header(example, GuidedIntakeColumns, GuidedIntakeWidths);
        example.Cell("A2").Value = "Elige la presentación de un producto de venta general";
        example.Cell("B2").Value = 6;
        example.Cell("C2").Value = 2.5;
        example.Cell("F2").Value = "Nueva compra";
        example.Cell("A3").Value = "Elige la presentación de un medicamento";
        example.Cell("B3").Value = 12;
        example.Cell("D3").Value = "0007";
        example.Cell("E3").Value = "2027-05-02";
        example.Cell("F3").Value = "Stock inicial";
        example.Cell("A5").Value = "Solo se importan las filas de la hoja Ingreso.";

        var metadata = file.AddWorksheet(MetadataSheet);
        metadata.Cell("A1").Value = IntakeVersion3;
        metadata.Cell("B1").Value = tenantId.ToString("D");
        metadata.Protect();
        metadata.Visibility = XLWorksheetVisibility.Hidden;
        using var output = new MemoryStream();
        file.SaveAs(output, false, false);
        return output.ToArray();
    }

    private static void Header(IXLWorksheet sheet, string[] columns, int[] widths)
    {
        for (var index = 0; index < columns.Length; index++)
        {
            sheet.Column(index + 1).Width = widths[index];
            sheet.Cell(1, index + 1).Value = columns[index];
        }
        var header = sheet.Range(1, 1, 1, columns.Length);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#175384");
        sheet.Row(1).Height = 24;
        sheet.SheetView.FreezeRows(1);
    }

    public IReadOnlyList<PurchaseWorkbookRow> Read(Stream stream, Guid tenantId, CancellationToken token, bool stockIntake = false)
    {
        try
        {
            if (stockIntake)
            {
                try
                {
                    ProductImportPackageValidation.Validate(stream, token, IntakeDataSheet, IntakeSupportSheets, allowIntakeValidation: true);
                    return ReadIntake(stream, tenantId, token);
                }
                catch (ApplicationErrorException error) when (error.Error == ProductImportErrors.TemplateVersion)
                {
                    stream.Position = 0;
                }
            }
            var headers = stockIntake ? IntakeHeaders : Headers;
            ProductImportPackageValidation.Validate(stream, token, DataSheet, stockIntake ? IntakeReferenceSheets : ReferenceSheets);
            using var workbook = new XLWorkbook(stream, ProductImportWorkbook.CreateLoadOptions());
            var sheet = workbook.Worksheet(DataSheet);
            if (Text(sheet.Cell(1, 1)) != (stockIntake ? IntakeVersion : Version) || !Guid.TryParseExact(Text(sheet.Cell(1, 2)), "D", out var scope) || scope != tenantId ||
                headers.Where((name, index) => Text(sheet.Cell(2, index + 1)) != name).Any() ||
                sheet.CellsUsed(XLCellsUsedOptions.Contents).Any(cell => cell.Address.ColumnNumber > headers.Length ||
                    cell.Address.RowNumber == 1 && cell.Address.ColumnNumber > 2)) throw Invalid();
            var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 2;
            if (last is < 3 or > 202) throw Invalid();
            var result = new List<PurchaseWorkbookRow>();
            for (var number = 3; number <= last; number++)
            {
                token.ThrowIfCancellationRequested();
                var cells = Enumerable.Range(1, stockIntake ? 8 : 9).Select(column => Text(sheet.Cell(number, column))).ToArray();
                if (cells.All(cell => cell == "")) continue;
                var invalid = cells.Select((cell, column) => cell is null ? headers[column] : null).OfType<string>().ToArray();
                string Value(int index) => cells[index] ?? "";
                result.Add(new(number, Value(0), Value(2), Value(4), Value(5), Value(6), Value(7), stockIntake ? "" : Value(8), Value(3),
                    invalid.Length == 0 ? null : "Usa celdas de texto en: " + string.Join(", ", invalid)));
            }
            return result.Count == 0 ? throw Invalid() : result;
        }
        catch (Exception error) when (error is ApplicationErrorException or InvalidDataException or ArgumentException or FormatException or XmlException or InvalidOperationException)
        { throw Invalid(); }
    }

    private static List<PurchaseWorkbookRow> ReadIntake(Stream stream, Guid tenantId, CancellationToken token)
    {
        using var workbook = new XLWorkbook(stream, ProductImportWorkbook.CreateLoadOptions());
        var metadata = workbook.Worksheet(MetadataSheet);
        var sheet = workbook.Worksheet(IntakeDataSheet);
        var version = Text(metadata.Cell("A1"));
        var guided = version == IntakeVersion3;
        var headers = guided ? GuidedIntakeColumns : IntakeColumns;
        if (version is not (IntakeVersion2 or IntakeVersion3) ||
            !Guid.TryParseExact(Text(metadata.Cell("B1")), "D", out var scope) || scope != tenantId ||
            headers.Where((name, index) => Text(sheet.Cell(1, index + 1)) != name).Any() ||
            sheet.CellsUsed(XLCellsUsedOptions.Contents).Any(cell => cell.Address.ColumnNumber > headers.Length))
            throw Invalid();
        var last = sheet.LastRowUsed(XLCellsUsedOptions.Contents)?.RowNumber() ?? 1;
        if (last is < 2 or > 201) throw Invalid();
        var result = new List<PurchaseWorkbookRow>();
        for (var number = 2; number <= last; number++)
        {
            token.ThrowIfCancellationRequested();
            var cells = Enumerable.Range(1, headers.Length).Select(column =>
            {
                var cell = sheet.Cell(number, column);
                return (guided ? column + 2 : column, cell.CachedValue.Type) switch
                {
                    (4 or 5, XLDataType.Number) => ExcelNumber(cell.CachedValue.GetNumber()),
                    (7, XLDataType.DateTime) when cell.CachedValue.GetDateTime().TimeOfDay == TimeSpan.Zero =>
                        cell.CachedValue.GetDateTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    _ => Text(cell),
                };
            }).ToArray();
            if (cells.All(cell => cell == "")) continue;
            var invalid = cells.Select((cell, index) => cell is null ? headers[index] : null).OfType<string>().ToArray();
            string Value(int index) => cells[index] ?? "";
            var error = invalid.Length == 0 ? null : "Tipo de celda inválido en: " + string.Join(", ", invalid);
            if (guided)
            {
                var selection = Value(0);
                result.Add(new(number, "", selection, Value(1), Value(2), Value(3), Value(4), "", "", error,
                    Value(5), selection, IntakeWorkbookSelection.ReadProductId(selection)));
            }
            else result.Add(new(number, Value(0), Value(2), Value(3), Value(4), Value(5), Value(6), "", "", error, Value(7)));
        }
        return result.Count == 0 ? throw Invalid() : result;
    }

    private static string? ExcelNumber(double raw)
    {
        var literal = raw.ToString("R", CultureInfo.InvariantCulture);
        if (!decimal.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out var exact) || (double)exact != raw)
            return null;
        var text = exact.ToString("0.############################", CultureInfo.InvariantCulture);
        var digits = text.Replace(".", "", StringComparison.Ordinal).TrimStart('-', '0').TrimEnd('0');
        return digits.Length <= 15 ? text : null;
    }

    private static string? Text(IXLCell cell) => cell.CachedValue.Type switch
    {
        XLDataType.Blank => "", XLDataType.Text => cell.CachedValue.GetText().Trim(), _ => null
    };

    private static void Format(IXLWorksheet sheet, string[] headers)
    {
        sheet.Columns(1, headers.Length).Width = 26;
        sheet.Columns(1, headers.Length).Style.NumberFormat.Format = "@";
        for (var i = 0; i < headers.Length; i++) sheet.Cell(2, i + 1).Value = headers[i];
        sheet.Row(2).Style.Font.Bold = true;
        sheet.SheetView.FreezeRows(2);
    }

    private static ApplicationErrorException Invalid() => new(PurchaseWorkbookService.InvalidWorkbook);
}

internal sealed class PurchaseWorkbookDirectory(MediPosDbContext context) : IPurchaseWorkbookDirectory
{
    public async Task<IReadOnlyList<CatalogProductView>> ProductsAsync(Guid tenantId, string[]? skus, CancellationToken token, Guid[]? productIds = null)
    {
        context.SelectTenant(tenantId);
        var catalog = context.BusinessProducts.AsNoTracking().Where(product => product.TenantId == tenantId);
        catalog = skus is null ? catalog.Where(product => product.IsActive) : catalog.Where(product => skus.Contains(product.InternalCode) ||
            productIds != null && productIds.Contains(product.Id));
        var rows = await catalog.OrderBy(product => product.InternalCode).Take(2000).Select(product => new
        {
            Product = product, Version = EF.Property<uint>(product, "Version")
        }).ToArrayAsync(token).ConfigureAwait(false);
        var ids = rows.Select(row => row.Product.Id).ToArray();
        var units = (await context.ProductUnits.AsNoTracking().Where(unit => unit.TenantId == tenantId && unit.IsActive && ids.Contains(unit.BusinessProductId))
            .OrderBy(unit => unit.Name).ToArrayAsync(token).ConfigureAwait(false)).ToLookup(unit => unit.BusinessProductId);
        return rows.Select(row => new CatalogProductView(BusinessProductDetails.From(row.Product),
            units[row.Product.Id].Select(ProductUnitDetails.From).ToArray(), row.Version.ToString(CultureInfo.InvariantCulture))).ToArray();
    }

    public async Task<IReadOnlyList<PurchaseWorkbookBranch>> DestinationsAsync(Guid tenantId, Guid branchId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await (from source in context.Branches.AsNoTracking()
                      join destination in context.Branches.AsNoTracking() on source.LegalEntityId equals destination.LegalEntityId
                      where source.TenantId == tenantId && source.Id == branchId && source.IsActive && destination.TenantId == tenantId &&
                          destination.Id != branchId && destination.IsActive
                      orderby destination.Name, destination.Id
                      select new PurchaseWorkbookBranch(destination.Id, destination.Name)).Take(1000).ToArrayAsync(token).ConfigureAwait(false);
    }
}
