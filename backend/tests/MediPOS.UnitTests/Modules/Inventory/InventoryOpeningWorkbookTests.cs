using ClosedXML.Excel;
using MediPOS.Application.Errors;
using MediPOS.Infrastructure.Modules.Catalog.ProductImport;
using MediPOS.Infrastructure.Modules.Inventory.Persistence;

namespace MediPOS.UnitTests.Modules.Inventory;

public sealed class InventoryOpeningWorkbookTests
{
    [Fact]
    public void PreservesDecimalTextAndDateOnlyWithoutExcelRounding()
    {
        using var file = Prepare(text: true);
        var row = Assert.Single(new InventoryOpeningWorkbook().Read(file, TestContext.Current.CancellationToken));
        Assert.Equal(9007199254740993.000000000001m, row.QuantityBase);
        Assert.Equal(.1251m, row.UnitCostBase);
        Assert.Equal(new DateOnly(2027, 1, 1), row.ExpirationDate);
    }

    [Fact]
    public void RejectsAQuantityStoredByExcelAsBinaryNumber()
    {
        using var file = Prepare(text: false);
        Assert.Throws<ApplicationErrorException>(() => new InventoryOpeningWorkbook().Read(file, TestContext.Current.CancellationToken));
    }

    private static MemoryStream Prepare(bool text)
    {
        using var template = new MemoryStream(new InventoryOpeningWorkbook().Template());
        using var workbook = new XLWorkbook(template, ProductImportWorkbook.CreateLoadOptions());
        var sheet = workbook.Worksheet(1);
        sheet.Cell(3, 1).Value = "0001";
        if (text) sheet.Cell(3, 2).Value = "9007199254740993.000000000001";
        else sheet.Cell(3, 2).Value = 2.5;
        sheet.Cell(3, 3).Value = "0.1251";
        sheet.Cell(3, 4).Value = "0007";
        sheet.Cell(3, 5).Value = "2027-01-01";
        var output = new MemoryStream();
        workbook.SaveAs(output, false, false);
        output.Position = 0;
        return output;
    }
}
