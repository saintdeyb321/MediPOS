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

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence;

internal sealed class PurchaseWorkbook : IPurchaseWorkbook
{
    private const string DataSheet = "Compra";
    private const string Version = "MEDIPOS_COMPRA_V1";
    private const string IntakeVersion = "MEDIPOS_INGRESO_V1";
    private static readonly string[] ReferenceSheets = ["Productos y unidades", "Sucursales", "Instrucciones"];
    private static readonly string[] Headers = ["SKU", "Producto (referencia)", "Presentación", "Factor (opcional)", "Cantidad", "Costo (S/)", "Lote", "Vencimiento", "Reparto sede=cantidad", "Subtotal (referencia)", "Saldo origen (referencia)"];
    private static readonly string[] IntakeHeaders = ["SKU", "Producto (referencia)", "Presentación", "Factor (opcional)", "Cantidad",
        "Costo por presentación (S/)", "Lote fabricante", "Vencimiento"];
    private static readonly string[] IntakeReferenceSheets = ["Productos y unidades", "Instrucciones"];

    public byte[] Create(Guid tenantId, IReadOnlyList<CatalogProductView> products, IReadOnlyList<PurchaseWorkbookBranch> destinations,
        bool stockIntake = false)
    {
        using var file = new XLWorkbook(ProductImportWorkbook.CreateLoadOptions());
        var data = file.AddWorksheet(DataSheet);
        Format(data, stockIntake ? IntakeHeaders : Headers);
        data.Cell(1, 1).Value = stockIntake ? IntakeVersion : Version;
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
        if (!stockIntake)
        {
            var branches = file.AddWorksheet(ReferenceSheets[1]);
            Format(branches, ["ID de sede", "Destino compatible"]);
            number = 3;
            foreach (var branch in destinations)
            {
                branches.Cell(number, 1).Value = branch.Id.ToString("D");
                branches.Cell(number++, 2).Value = branch.Name;
            }
        }
        var instructions = file.AddWorksheet(ReferenceSheets[2]);
        instructions.Cell(1, 1).Value = "Una fila por lote o presentación. Usa SKU y presentación exactos. Campos de texto, decimales con punto, fecha AAAA-MM-DD. Hasta 200 líneas.";
        instructions.Cell(2, 1).Value = stockIntake
            ? "Medicamentos: lote fabricante y fecha de vencimiento. Costo obligatorio para compra. La vista previa no ingresa stock."
            : "Reparto opcional: ID de sede=cantidad;ID de sede=cantidad. La aplicación recalcula subtotales y saldo. La vista previa no ingresa stock.";
        instructions.Cell(3, 1).Value = "La hoja de referencias muestra hasta 2000 presentaciones. También puedes indicar códigos vigentes que no aparezcan en la hoja.";
        instructions.Column(1).Width = 90;
        instructions.Column(1).Style.Alignment.WrapText = true;
        using var output = new MemoryStream();
        file.SaveAs(output, false, false);
        return output.ToArray();
    }

    public IReadOnlyList<PurchaseWorkbookRow> Read(Stream stream, Guid tenantId, CancellationToken token, bool stockIntake = false)
    {
        try
        {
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
    public async Task<IReadOnlyList<CatalogProductView>> ProductsAsync(Guid tenantId, string[]? skus, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var catalog = context.BusinessProducts.AsNoTracking().Where(product => product.TenantId == tenantId);
        catalog = skus is null ? catalog.Where(product => product.IsActive) : catalog.Where(product => skus.Contains(product.InternalCode));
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
