using ClosedXML.Excel;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Infrastructure.Modules.Purchasing.Persistence;

namespace MediPOS.IntegrationTests.Modules.Purchasing;

public sealed class IntakeWorkbookTests
{
    [Fact]
    public async Task GuidedTemplateRoundTripsThroughTheTenantPreview()
    {
        var tenant = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var retail = Product(tenant, "0007", ProductType.Retail);
        var medicine = Product(tenant, "0008", ProductType.Medicine);
        var foreign = Product(Guid.NewGuid(), "0007", ProductType.Retail);
        var inactive = Product(tenant, "0009", ProductType.Retail, false);
        var adapter = new PurchaseWorkbook();
        var service = new PurchaseWorkbookService(adapter, new Directory(retail, medicine, foreign, inactive), new Owner(tenant, actor), new Branches(tenant));

        using var template = new MemoryStream(await service.IntakeTemplateAsync(tenant, actor, token));
        using var workbook = new XLWorkbook(template);
        Assert.Equal("MEDIPOS_INGRESO_V3", workbook.Worksheet("Metadatos").Cell("A1").GetString());
        Assert.Equal("IngresoOpciones", workbook.Worksheet("Ingreso").Cell("A2").GetDataValidation().Value);
        Assert.Equal("\"Nueva compra,Stock inicial\"", workbook.Worksheet("Ingreso").Cell("F2").GetDataValidation().Value);
        var catalog = workbook.Worksheet("Catálogo");
        Assert.Equal(5, catalog.LastRowUsed()!.RowNumber());
        Assert.Equal("0007", catalog.Cell("B2").GetString());
        var retailUnit = catalog.Cell("A2").GetString();
        var retailBox = catalog.Cell("A3").GetString();
        var medicineUnit = catalog.Cell("A4").GetString();
        var sheet = workbook.Worksheet("Ingreso");

        sheet.Cell("A2").Value = retailUnit;
        sheet.Cell("B2").Value = 6;
        sheet.Cell("C2").Value = 0;
        sheet.Cell("A3").Value = retailBox;
        sheet.Cell("B3").Value = "0,5";
        sheet.Cell("F3").Value = "Stock inicial";
        sheet.Cell("A4").Value = medicineUnit;
        sheet.Cell("B4").Value = 2;
        sheet.Cell("C4").Value = "0.12500000000000000001";
        sheet.Cell("D4").Value = "0001";
        sheet.Cell("E4").Value = new DateTime(2027, 5, 2);
        sheet.Cell("F4").Value = "Nueva compra";
        sheet.Cell("A5").Value = medicineUnit;
        sheet.Cell("B5").Value = "0.5";
        sheet.Cell("E5").Value = "2027-02-30";
        sheet.Cell("A6").Value = retailUnit.Replace(retail.Units[0].Id.ToString("D"), medicine.Units[0].Id.ToString("D"), StringComparison.Ordinal);
        sheet.Cell("B6").Value = 1;
        sheet.Cell("C6").Value = 1;
        sheet.Cell("A7").Value = IntakeWorkbookSelection.Format(foreign.Product, foreign.Units[0]);
        sheet.Cell("B7").Value = 1;
        sheet.Cell("C7").Value = 1;
        using var edited = Save(workbook);

        var preview = await service.IntakePreviewAsync(tenant, actor, edited, false, token);
        Assert.Equal(new[] { retail.Product.Id, medicine.Product.Id }, preview.Products.Select(product => product.Product.Id));
        Assert.Collection(preview.Lines,
            row => { Assert.Empty(row.Errors); Assert.Equal(retail.Units[0].Id, row.UnitId); Assert.Equal("purchase", row.Nature); Assert.Equal("0", row.Cost); },
            row => { Assert.Empty(row.Errors); Assert.Equal(retail.Units[1].Id, row.UnitId); Assert.Equal("existing", row.Nature); Assert.Empty(row.Cost); Assert.Equal("0.5", row.Quantity); },
            row => { Assert.Empty(row.Errors); Assert.Equal(medicine.Units[0].Id, row.UnitId); Assert.Equal("0001", row.Batch); Assert.Equal("2027-05-02", row.Expiration); Assert.Equal("0.12500000000000000001", row.Cost); },
            row => { Assert.Contains(row.Errors, error => error.StartsWith("Cantidad:", StringComparison.Ordinal)); Assert.Contains(row.Errors, error => error.StartsWith("Vencimiento:", StringComparison.Ordinal)); Assert.Contains(row.Errors, error => error.StartsWith("Lote:", StringComparison.Ordinal)); Assert.Contains(row.Errors, error => error.StartsWith("Costo:", StringComparison.Ordinal)); },
            row => { Assert.Null(row.UnitId); Assert.Contains(row.Errors, error => error.StartsWith("Presentación:", StringComparison.Ordinal)); },
            row => { Assert.Null(row.ProductId); Assert.Null(row.UnitId); });

        edited.Position = 0;
        var opening = await service.IntakePreviewAsync(tenant, actor, edited, true, token);
        Assert.Equal("existing", opening.Lines[0].Nature);
        Assert.Empty(opening.Lines[0].Errors);
        Assert.Empty(opening.Lines[1].Errors);
        Assert.Contains(opening.Lines[2].Errors, error => error.StartsWith("Tipo de ingreso:", StringComparison.Ordinal));
        edited.Position = 0;
        Assert.Throws<ApplicationErrorException>(() => adapter.Read(edited, foreign.Product.TenantId, token, stockIntake: true));
        template.Position = 0;
        Assert.Throws<ApplicationErrorException>(() => adapter.Read(template, tenant, token, stockIntake: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetainsEarlierStockIntakeLayouts(bool version2)
    {
        var tenant = Guid.NewGuid();
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(version2 ? "Ingreso" : "Compra");
        if (version2)
        {
            workbook.AddWorksheet("Catálogo").Range("A1:C2").SetAutoFilter();
            workbook.AddWorksheet("Instrucciones");
            workbook.AddWorksheet("Ejemplo");
            var metadata = workbook.AddWorksheet("Metadatos");
            metadata.Cell("A1").Value = "MEDIPOS_INGRESO_V2";
            metadata.Cell("B1").Value = tenant.ToString("D");
            Headers(sheet, 1, ["Código de producto", "Producto", "Presentación", "Cantidad", "Costo por presentación (S/)", "Lote fabricante", "Vencimiento", "Naturaleza"]);
            sheet.Range("A1:H201").SetAutoFilter();
            sheet.Range("H2:H201").CreateDataValidation().List("\"Adquisición,Mercadería existente\"", true);
            sheet.Cell("H2").Value = "Mercadería existente";
            sheet.Cell("D2").Value = 2;
            sheet.Cell("G2").Value = new DateTime(2027, 5, 2);
        }
        else
        {
            workbook.AddWorksheet("Productos y unidades");
            workbook.AddWorksheet("Instrucciones");
            sheet.Cell("A1").Value = "MEDIPOS_INGRESO_V1";
            sheet.Cell("B1").Value = tenant.ToString("D");
            Headers(sheet, 2, ["SKU", "Producto (referencia)", "Presentación", "Factor (opcional)", "Cantidad", "Costo por presentación (S/)", "Lote fabricante", "Vencimiento"]);
            sheet.Cell("E3").Value = "2";
            sheet.Cell("H3").Value = "2027-05-02";
        }
        var number = version2 ? 2 : 3;
        sheet.Cell(number, 1).Value = "0007";
        sheet.Cell(number, 3).Value = "Unidad";
        sheet.Cell(number, version2 ? 6 : 7).Value = "0001";
        using var edited = Save(workbook);
        var row = Assert.Single(new PurchaseWorkbook().Read(edited, tenant, TestContext.Current.CancellationToken, stockIntake: true));
        Assert.Equal("0007", row.Sku);
        Assert.Equal("2", row.Quantity);
        Assert.Equal("0001", row.Batch);
        Assert.Equal("2027-05-02", row.Expiration);
        Assert.Equal(version2 ? "Mercadería existente" : null, row.Nature);
        Assert.Empty(row.Cost);
    }

    [Theory]
    [InlineData("cell")]
    [InlineData("external")]
    [InlineData("name")]
    public void RejectsActiveContentInGuidedWorkbook(string kind)
    {
        var tenant = Guid.NewGuid();
        var adapter = new PurchaseWorkbook();
        using var template = new MemoryStream(adapter.Create(tenant, [Product(tenant, "0007", ProductType.Retail)], [], stockIntake: true));
        using var workbook = new XLWorkbook(template);
        var sheet = workbook.Worksheet("Ingreso");
        if (kind == "cell") sheet.Cell("B2").FormulaA1 = "1+2";
        else if (kind == "external") sheet.Cell("A2").SetHyperlink(new XLHyperlink("https://example.test/"));
        else workbook.DefinedNames.Add("OtroNombre", "'Ingreso'!$B$2");
        using var edited = Save(workbook);
        Assert.Throws<ApplicationErrorException>(() => adapter.Read(edited, tenant, TestContext.Current.CancellationToken, stockIntake: true));
    }

    private static CatalogProductView Product(Guid tenant, string code, ProductType type, bool active = true) =>
        new(new BusinessProductDetails(Guid.NewGuid(), tenant, null, code, "Producto " + code, type, Guid.NewGuid(),
            "Marca", null, 5m, null, active, DateTimeOffset.UnixEpoch, null),
            [new(Guid.NewGuid(), "Unidad", 1m, true, true), new(Guid.NewGuid(), "Caja", 10m, false, true)], "1");

    private static void Headers(IXLWorksheet sheet, int row, string[] headers)
    {
        for (var index = 0; index < headers.Length; index++) sheet.Cell(row, index + 1).Value = headers[index];
    }

    private static MemoryStream Save(XLWorkbook workbook)
    {
        var output = new MemoryStream();
        workbook.SaveAs(output);
        output.Position = 0;
        return output;
    }

    private sealed class Directory(params CatalogProductView[] products) : IPurchaseWorkbookDirectory
    {
        public Task<IReadOnlyList<CatalogProductView>> ProductsAsync(Guid tenantId, string[]? skus, CancellationToken token, Guid[]? productIds = null) =>
            Task.FromResult<IReadOnlyList<CatalogProductView>>(products.Where(row => row.Product.TenantId == tenantId &&
                (skus is null ? row.Product.IsActive : skus.Contains(row.Product.InternalCode) || productIds?.Contains(row.Product.Id) == true)).ToArray());

        public Task<IReadOnlyList<PurchaseWorkbookBranch>> DestinationsAsync(Guid tenantId, Guid branchId, CancellationToken token) =>
            throw new NotSupportedException();
    }

    private sealed class Branches(Guid tenant) : IBranchDirectoryReader
    {
        public Task<IReadOnlyList<BranchDetails>> BranchesAsync(Guid tenantId, Guid? assignedMembershipId, int offset, int limit,
            CancellationToken token, bool includeInactive = false)
        {
            Assert.Equal(tenant, tenantId);
            return Task.FromResult<IReadOnlyList<BranchDetails>>([
                new(Guid.NewGuid(), tenant, Guid.NewGuid(), "Principal", true, DateTimeOffset.UnixEpoch),
                new(Guid.NewGuid(), tenant, Guid.NewGuid(), "Secundaria", false, DateTimeOffset.UnixEpoch)
            ]);
        }

        public Task<IReadOnlyList<LegalEntityDetails>> LegalEntitiesAsync(Guid tenantId, int offset, int limit, CancellationToken token) =>
            throw new NotSupportedException();

        public Task<LicenseDetails> LicenseAsync(Guid tenantId, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class Owner(Guid tenant, Guid actor) : ITenantOperationAuthorizer
    {
        public Task<AccessContext> RequireAsync(Guid tenantId, Guid? branchId, Guid? actorId, TenantOperation operation, CancellationToken token)
        {
            Assert.Equal(tenant, tenantId);
            Assert.Null(branchId);
            Assert.Equal(actor, actorId);
            Assert.Equal(TenantOperation.Administration, operation);
            return Task.FromResult(new AccessContext(actor, tenant, Guid.NewGuid(), TenantRole.Owner, null, true, false, null, null, null,
                true, DateTimeOffset.UnixEpoch));
        }

        public Task<AccessContext> IdentifyForBranchLookupAsync(Guid tenantId, Guid? actorId, TenantOperation operation, CancellationToken token) =>
            throw new NotSupportedException();
    }
}
