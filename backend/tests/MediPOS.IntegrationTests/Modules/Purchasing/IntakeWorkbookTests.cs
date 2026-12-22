using ClosedXML.Excel;
using MediPOS.Application.Errors;
using MediPOS.Infrastructure.Modules.Catalog.ProductImport;
using MediPOS.Infrastructure.Modules.Purchasing.Persistence;

namespace MediPOS.IntegrationTests.Modules.Purchasing;

public sealed class IntakeWorkbookTests
{
    [Fact]
    public void ValidatesAnEditedV2WorkbookAndPreservesTextCodesAndNature()
    {
        var tenant = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var adapter = new PurchaseWorkbook();
        using var template = new MemoryStream(adapter.Create(tenant, [], [], stockIntake: true));
        using var workbook = new XLWorkbook(template);
        var sheet = workbook.Worksheet("Ingreso");
        sheet.Cell("A2").Value = "0007";
        sheet.Cell("C2").Value = "Unidad";
        sheet.Cell("D2").Value = 2m;
        sheet.Cell("F2").Value = "0001";
        sheet.Cell("G2").Value = new DateTime(2027, 5, 2);
        sheet.Cell("H2").Value = "Mercadería existente";
        using var edited = new MemoryStream();
        workbook.SaveAs(edited);
        edited.Position = 0;
        ProductImportPackageValidation.Validate(edited, token, "Ingreso", ["Catálogo", "Instrucciones", "Ejemplo", "Metadatos"],
            allowIntakeValidation: true);
        var row = Assert.Single(adapter.Read(edited, tenant, token, stockIntake: true));
        Assert.Equal("0007", row.Sku);
        Assert.Equal("2", row.Quantity);
        Assert.Equal("0001", row.Batch);
        Assert.Equal("2027-05-02", row.Expiration);
        Assert.Equal("Mercadería existente", row.Nature);
        Assert.Empty(row.Cost);
        edited.Position = 0;
        Assert.Throws<ApplicationErrorException>(() => adapter.Read(edited, Guid.NewGuid(), token, stockIntake: true));
        template.Position = 0;
        Assert.Throws<ApplicationErrorException>(() => adapter.Read(template, tenant, token, stockIntake: true));
    }

    [Fact]
    public void RejectsCalculatedDataCellsInV2()
    {
        var tenant = Guid.NewGuid();
        var adapter = new PurchaseWorkbook();
        using var template = new MemoryStream(adapter.Create(tenant, [], [], stockIntake: true));
        using var workbook = new XLWorkbook(template);
        workbook.Worksheet("Ingreso").Cell("D2").FormulaA1 = "1+2";
        using var edited = new MemoryStream();
        workbook.SaveAs(edited);
        edited.Position = 0;
        Assert.Throws<ApplicationErrorException>(() => adapter.Read(edited, tenant, TestContext.Current.CancellationToken, stockIntake: true));
    }
}
