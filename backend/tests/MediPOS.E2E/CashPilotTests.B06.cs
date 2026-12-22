using ClosedXML.Excel;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunB06IntakeAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup other, bool includeBaselineVisuals)
    {
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var now = DateTimeOffset.UtcNow;
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var workspace = host.Origin + Workspace(owner);
        var csrf = await host.CsrfAsync(browser);
        var category = Category.CreateForTenant(owner.TenantId, "Venta general de prueba", now);
        var medicines = Category.Create("Medicamentos", now);
        var reference = GlobalProduct.Create(ProductType.Medicine, "Referencia B06", medicines.Id, "Laboratorio de prueba", null,
            MedicineData.Create([MedicineComponent.Create("Ingrediente de prueba", "10 mg")], "Tableta", null, null), now);
        await using (var db = database.CreateContext(owner.TenantId))
        {
            db.Categories.Add(category);
            await db.SaveChangesAsync(Token);
        }
        await using (var db = database.CreateContext())
        {
            db.Categories.Add(medicines);
            db.GlobalProducts.Add(reference);
            await db.SaveChangesAsync(Token);
        }

        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        (int Width, int Height)[] viewports = [(390, 844), (768, 1024), (1366, 768)];
        var baselineViewports = includeBaselineVisuals ? viewports : [];
        async Task CaptureAsync(string name, int width)
        {
            Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            if (!string.IsNullOrWhiteSpace(evidence))
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, $"b06-{name}-{width}.png"), Animations = ScreenshotAnimations.Disabled });
        }
        var intake = workspace + "/abastecimiento?nueva=1";
        await GoToAsync(page, intake);
        await Button(page, "Manual").ClickAsync();
        var manual = page.GetByRole(AriaRole.Dialog, new() { Name = "Producto manual" });
        await manual.GetByLabel("Nombre del producto").FillAsync("Producto B06");
        await manual.GetByLabel("Categoría").SelectOptionAsync(category.Id.ToString("D"));
        await manual.GetByLabel("Precio de venta (S/)").FillAsync("4.25");
        await manual.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
        await Expect(manual.GetByText("Producto guardado sin stock.")).ToBeVisibleAsync();
        await Button(page, "Agregar al ingreso").ClickAsync();
        await page.GetByLabel("Cantidad", new() { Exact = true }).FillAsync("6");
        await page.GetByLabel("Costo por presentación (S/)", new() { Exact = true }).FillAsync("2.50");
        await page.RouteAsync("**/stock-intakes", async route =>
        {
            await using var committed = await route.FetchAsync();
            Assert.Equal(201, committed.Status);
            await route.AbortAsync();
        }, new() { Times = 1 });
        await Button(page, "Guardar ingreso").ClickAsync();
        await Button(page, "Consultar constancia original").ClickAsync();
        await Button(page, "Ver ingreso confirmado").ClickAsync();
        await Expect(Button(page, "Distribuir")).ToBeVisibleAsync();
        Guid intakeId;
        Guid productId;
        Guid lineId;
        await using (var db = database.CreateContext(owner.TenantId))
        {
            var row = await db.StockIntakes.Include(value => value.Lines).SingleAsync(Token);
            intakeId = row.Id;
            productId = row.Lines.Single().BusinessProductId;
            lineId = row.Lines.Single().Id;
            Assert.Null(row.DistributedAt);
            Assert.Equal(15m, row.Total);
            Assert.False(await db.InventoryLots.AnyAsync(lot => lot.BusinessProductId == productId, Token));
        }
        var expirationRoute = $"{tenant}/stock-intakes/{intakeId:D}/lots/{lineId:D}/expiration";
        var pendingDate = now.AddYears(2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var pendingRequest = Guid.NewGuid().ToString("D");
        var pendingCorrection = new { expectedRevision = 0, expiration = pendingDate, reason = "Verificación previa al reparto" };
        var correctedPending = await FoundationRequestAsync(page, expirationRoute, "POST", pendingCorrection, pendingRequest, csrfToken: csrf);
        Assert.Equal(200, correctedPending.GetProperty("status").GetInt32());
        var pendingReplay = await FoundationRequestAsync(page, expirationRoute, "POST", pendingCorrection, pendingRequest, csrfToken: csrf);
        Assert.Equal(200, pendingReplay.GetProperty("status").GetInt32());

        foreach (var (width, height) in baselineViewports)
        {
            await page.SetViewportSizeAsync(width, height);
            await GoToAsync(page, workspace + "/productos");
            await Expect(Button(page, "Ver Producto B06")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Button(page, "Tarjetas").ClickAsync();
            await Expect(page.GetByText("Venta general de prueba", new() { Exact = true }).Last).ToBeVisibleAsync();
            await CaptureAsync("productos-tarjetas", width);
            await Button(page, "Tabla").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Table)).ToBeVisibleAsync();
            await CaptureAsync("productos-tabla", width);
            var version = await page.EvaluateAsync<double>("performance.timeOrigin");
            await Button(page, "Agregar stock de Producto B06").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Nuevo ingreso" })).ToBeVisibleAsync();
            Assert.Equal(version, await page.EvaluateAsync<double>("performance.timeOrigin"));
            await Expect(page.GetByLabel("Costo por presentación (S/)", new() { Exact = true })).ToBeVisibleAsync();
            await CaptureAsync("ingreso", width);
            await Button(page, "Manual").ClickAsync();
            await Expect(manual.GetByLabel("Nombre del producto")).ToBeVisibleAsync();
            await Expect(manual).ToHaveCSSAsync("opacity", "1");
            await Expect(manual.GetByRole(AriaRole.Button, new() { Name = "Cancelar", Exact = true })).ToHaveCountAsync(1);
            await CaptureAsync("alta-general", width);
            await Button(page, "Medicamento").ClickAsync();
            await Expect(manual.GetByLabel("Laboratorio", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(manual.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true })).ToBeInViewportAsync();
            await page.Keyboard.PressAsync("Tab");
            Assert.True(await page.EvaluateAsync<bool>("document.activeElement?.closest('dialog[open]') !== null"));
            await CaptureAsync("alta-medicamento", width);
            await page.Keyboard.PressAsync("Escape");
            await Expect(manual).Not.ToBeVisibleAsync();
            await Expect(Button(page, "Manual")).ToBeFocusedAsync();
            await GoToAsync(page, workspace + $"/abastecimiento?ingreso={intakeId:D}&distribuir=1");
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Distribuir ingreso", Exact = true })).ToBeVisibleAsync();
            await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Distribución por partida", Exact = true }))
                .ToBeVisibleAsync(new() { Timeout = 15_000 });
            await CaptureAsync("distribucion", width);
        }
        if (!includeBaselineVisuals)
        {
            await GoToAsync(page, workspace + $"/abastecimiento?ingreso={intakeId:D}&distribuir=1");
            await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Distribución por partida", Exact = true }))
                .ToBeVisibleAsync(new() { Timeout = 15_000 });
        }
        var checks = page.GetByRole(AriaRole.Group, new() { Name = "Sucursales de destino" }).GetByRole(AriaRole.Checkbox);
        await checks.Nth(0).CheckAsync();
        await checks.Nth(1).CheckAsync();
        var table = page.GetByRole(AriaRole.Table);
        await table.GetByRole(AriaRole.Textbox).Nth(0).FillAsync("4");
        await table.GetByRole(AriaRole.Textbox).Nth(1).FillAsync("3");
        await Expect(Button(page, "Confirmar distribución")).ToBeDisabledAsync();
        await table.GetByRole(AriaRole.Textbox).Nth(1).FillAsync("2");
        await page.GetByLabel("Confirmo que la mercadería está disponible en las sucursales indicadas").CheckAsync();
        await Button(page, "Confirmar distribución").ClickAsync();
        await Button(page, "Ver ingreso confirmado").ClickAsync();
        await Expect(page.GetByText("Ingresado", new() { Exact = true })).ToBeVisibleAsync();

        await using (var db = database.CreateContext(owner.TenantId))
        {
            var lots = await db.InventoryLots.Where(lot => lot.BusinessProductId == productId).ToListAsync(Token);
            Assert.Equal(2, lots.Count);
            Assert.Equal(6m, lots.Sum(lot => lot.QuantityAvailableBase));
            Assert.All(lots, lot => Assert.NotNull(lot.SourceIntakeLineId));
            Assert.Equal(2, await db.StockMovements.CountAsync(row => row.BusinessProductId == productId && row.MovementType == StockMovementType.Intake, Token));
        }
        foreach (var (width, height) in baselineViewports)
        {
            await page.SetViewportSizeAsync(width, height);
            await GoToAsync(page, workspace + "/productos");
            await Button(page, "Ver Producto B06").ClickAsync();
            var lotsTable = page.GetByRole(AriaRole.Region, new() { Name = "Lotes del producto", Exact = true });
            await Expect(lotsTable).ToBeVisibleAsync();
            await CaptureAsync("lotes", width);
            await lotsTable.GetByRole(AriaRole.Button, new() { Name = "Ajustar", Exact = true }).ClickAsync();
            var adjustment = page.GetByRole(AriaRole.Dialog, new() { Name = "Ajustar stock", Exact = true });
            await Expect(adjustment).ToHaveCSSAsync("opacity", "1");
            await Expect(adjustment.GetByRole(AriaRole.Button, new() { Name = "Registrar ajuste una vez" })).ToBeDisabledAsync();
            await CaptureAsync("ajuste", width);
            await page.Keyboard.PressAsync("Escape");
            await Expect(adjustment).Not.ToBeVisibleAsync();
            await GoToAsync(page, workspace + "/ventas");
            await Expect(Button(page, "Agregar Producto B06")).ToBeVisibleAsync();
            await CaptureAsync("pos", width);
        }

        var snapshot = await FoundationRequestAsync(page, tenant + $"/stock-intakes/{intakeId:D}", "GET", null, null, csrfToken: csrf);
        Assert.Equal(200, snapshot.GetProperty("status").GetInt32());
        Assert.Equal(1, snapshot.GetProperty("body").GetProperty("lines")[0].GetProperty("expirationRevision").GetInt32());
        async Task<System.Text.Json.JsonElement> PostTransferAsync(string path, object body, int expectedStatus)
        {
            var response = await FoundationRequestAsync(page, path, "POST", body, csrfToken: csrf);
            Assert.Equal(expectedStatus, response.GetProperty("status").GetInt32());
            return response.GetProperty("body");
        }
        Guid sourceLotId;
        Guid destinationBranchId;
        Guid transferUnitId;
        await using (var db = database.CreateContext(owner.TenantId))
        {
            sourceLotId = await db.InventoryLots.Where(row => row.SourceIntakeLineId == lineId && row.BranchId == owner.BranchId)
                .Select(row => row.Id).SingleAsync(Token);
            destinationBranchId = await db.InventoryLots.Where(row => row.SourceIntakeLineId == lineId && row.BranchId != owner.BranchId)
                .Select(row => row.BranchId).SingleAsync(Token);
            transferUnitId = await db.StockIntakeLines.Where(row => row.Id == lineId).Select(row => row.ProductUnitId).SingleAsync(Token);
        }
        var transfer = await PostTransferAsync(tenant + "/transfers", new
        {
            sourceBranchId = owner.BranchId, destinationBranchId,
            lines = new[] { new { businessProductId = productId, productUnitId = transferUnitId, quantity = 1m } },
        }, 201);
        var transferPath = tenant + $"/transfers/{transfer.GetProperty("id").GetGuid():D}";
        var transferLineId = transfer.GetProperty("lines")[0].GetProperty("id").GetGuid();
        await PostTransferAsync(transferPath + "/approve", new { }, 200);
        var dispatched = await PostTransferAsync(transferPath + "/dispatch",
            new { allocations = new[] { new { transferLineId, inventoryLotId = sourceLotId, quantityBase = 1m } } }, 200);
        var allocationId = dispatched.GetProperty("allocations")[0].GetProperty("id").GetGuid();
        await GoToAsync(page, workspace + $"/abastecimiento?ingreso={intakeId:D}");
        var revise = page.GetByRole(AriaRole.Button, new() { NameRegex = new("Corregir vencimiento de") });
        await revise.ClickAsync();
        var revisionDialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Corregir vencimiento", Exact = true });
        await Expect(revisionDialog).ToBeVisibleAsync();
        await Expect(revisionDialog.GetByRole(AriaRole.Button, new() { Name = "Guardar corrección" })).ToBeDisabledAsync();
        await revisionDialog.GetByLabel("Fecha de vencimiento").FillAsync("2020-01-02");
        await revisionDialog.GetByLabel("Motivo").FillAsync("Verificación física de la partida");
        foreach (var (width, height) in viewports)
        {
            await page.SetViewportSizeAsync(width, height);
            await CaptureAsync("correccion-vencimiento", width);
        }
        var correction = await page.RunAndWaitForResponseAsync(
            () => revisionDialog.GetByRole(AriaRole.Button, new() { Name = "Guardar corrección" }).ClickAsync(),
            response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath == expirationRoute);
        Assert.Equal(200, correction.Status);
        await Button(page, "Ver ingreso confirmado").ClickAsync();
        await using (var db = database.CreateContext(owner.TenantId))
        {
            var lots = await db.InventoryLots.Where(lot => lot.SourceIntakeLineId == lineId).ToArrayAsync(Token);
            Assert.Equal(2, lots.Length);
            Assert.Equal(5m, lots.Sum(lot => lot.QuantityAvailableBase));
            Assert.All(lots, lot => Assert.Equal(new DateOnly(2020, 1, 2), lot.ExpirationDate));
            var line = await db.StockIntakeLines.SingleAsync(row => row.Id == lineId, Token);
            Assert.Null(line.Expiration);
            Assert.Equal(2, line.ExpirationRevision);
            Assert.Equal(2.5m, line.Cost);
        }
        var inTransit = await FoundationReadAsync(page, transferPath);
        var shipment = inTransit.GetProperty("allocations")[0];
        Assert.Equal(pendingDate, shipment.GetProperty("expirationDate").GetString());
        Assert.Equal("2020-01-02", shipment.GetProperty("effectiveExpirationDate").GetString());
        await PostTransferAsync(transferPath + "/receive",
            new { quantities = new[] { new { allocationId, quantityBase = 1m } } }, 200);
        await using (var db = database.CreateContext(owner.TenantId))
        {
            var lots = await db.InventoryLots.Where(lot => lot.SourceIntakeLineId == lineId).ToArrayAsync(Token);
            Assert.Equal(3, lots.Length);
            Assert.Equal(6m, lots.Sum(lot => lot.QuantityAvailableBase));
            Assert.All(lots, lot => Assert.Equal(new DateOnly(2020, 1, 2), lot.ExpirationDate));
        }
        var staleRevision = await FoundationRequestAsync(page, expirationRoute, "POST",
            new { expectedRevision = 0, expiration = "2030-01-01", reason = "Revisión desactualizada" },
            Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.Equal(409, staleRevision.GetProperty("status").GetInt32());
        await GoToAsync(page, intake);
        await Button(page, "Desde DIGEMID").ClickAsync();
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar referencias DIGEMID no incorporadas" }).FillAsync("Referencia B06");
        await Button(page, "Elegir Referencia B06").ClickAsync();
        var adoption = page.GetByRole(AriaRole.Dialog);
        await adoption.GetByLabel("Unidad base de venta").FillAsync("Unidad");
        await adoption.GetByLabel("Precio de venta (S/)").FillAsync("3.25");
        await adoption.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
        await Button(page, "Agregar al ingreso").ClickAsync();
        await Expect(Button(page, "Guardar ingreso")).ToBeDisabledAsync();
        await Button(page, "Quitar").ClickAsync();

        Guid medicineId;
        string medicineSku;
        await using (var db = database.CreateContext(owner.TenantId))
        {
            var product = await db.BusinessProducts.SingleAsync(row => row.GlobalProductId == reference.Id, Token);
            medicineId = product.Id;
            medicineSku = product.InternalCode;
        }
        var download = await page.RunAndWaitForDownloadAsync(() => Button(page, "Descargar plantilla").ClickAsync());
        await using var template = File.OpenRead(await download.PathAsync());
        using var workbook = new XLWorkbook(template);
        var sheet = workbook.Worksheet("Compra");
        foreach (var row in new[] { 3, 4, 5 })
        {
            sheet.Cell(row, 1).Value = row == 5 ? "SKU-NO-EXISTE-B06" : medicineSku;
            sheet.Cell(row, 3).Value = "Unidad";
            sheet.Cell(row, 5).Value = "2";
            sheet.Cell(row, 6).Value = "1.25";
            sheet.Cell(row, 7).Value = "FAB-B06";
            sheet.Cell(row, 8).Value = now.AddMonths(row).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }
        using var workbookBytes = new MemoryStream();
        workbook.SaveAs(workbookBytes);
        var preview = await page.RunAndWaitForResponseAsync(() => page.GetByLabel("Archivo Excel de compra").SetInputFilesAsync(new FilePayload
        {
            Name = "ingreso-b06.xlsx",
            MimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            Buffer = workbookBytes.ToArray(),
        }), response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath == tenant + "/stock-intakes/workbook/preview");
        Assert.Equal(200, preview.Status);
        await Expect(page.GetByText("2 partidas importadas · 1 por revisar", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(Button(page, "Guardar ingreso")).ToBeDisabledAsync();
        await Button(page, "Retirar fila 5").ClickAsync();
        await Button(page, "Guardar ingreso").ClickAsync();
        await Button(page, "Ver ingreso confirmado").ClickAsync();
        await using (var db = database.CreateContext(owner.TenantId))
        {
            var lines = await db.StockIntakeLines.Where(row => row.BusinessProductId == medicineId).ToArrayAsync(Token);
            Assert.Equal(2, lines.Length);
            Assert.Equal(2, lines.Select(row => row.Expiration).Distinct().Count());
            Assert.Equal(2, lines.Select(row => row.LotCode).Distinct().Count());
            Assert.All(lines, row => Assert.Equal("FAB-B06", row.ManufacturerBatch));
            Assert.False(await db.InventoryLots.AnyAsync(row => row.BusinessProductId == medicineId, Token));
        }
        await Button(page, "Volver a ingresos").ClickAsync();
        await Expect(page.GetByText("Distribución pendiente", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await using var outside = await host.NewBrowserContextAsync();
        var outsider = await outside.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, outsider, other.UserId);
        var foreign = await FoundationRequestAsync(outsider, tenant + $"/stock-intakes/{intakeId:D}", "GET", null, null,
            csrfToken: await host.CsrfAsync(outside));
        Assert.True(foreign.GetProperty("status").GetInt32() is 403 or 404);
        var otherTenant = $"/api/tenants/{other.TenantId:D}";
        var otherCsrf = await host.CsrfAsync(outside);
        var foreignRevision = await FoundationRequestAsync(outsider, expirationRoute, "POST",
            new { expectedRevision = 1, expiration = "2030-01-01", reason = "Prueba de aislamiento" },
            Guid.NewGuid().ToString("D"), csrfToken: otherCsrf);
        Assert.True(foreignRevision.GetProperty("status").GetInt32() is 403 or 404);
        var otherCategory = await FoundationRequestAsync(outsider, otherTenant + "/categories", "POST",
            new { name = "Categoría B06" }, csrfToken: otherCsrf);
        Assert.Equal(201, otherCategory.GetProperty("status").GetInt32());
        var otherProduct = await FoundationRequestAsync(outsider, otherTenant + "/products/local", "POST", new
        {
            name = "Mercadería B06", productType = "retail", brandOrLaboratory = "", internalCode = (string?)null,
            categoryId = otherCategory.GetProperty("body").GetProperty("id").GetGuid(), retailPrice = 1m,
            initialUnits = new[] { new { name = "Unidad", conversionToBase = 1, isBaseUnit = true } }
        }, Guid.NewGuid().ToString("D"), csrfToken: otherCsrf);
        Assert.Equal(201, otherProduct.GetProperty("status").GetInt32());
        var otherId = otherProduct.GetProperty("body").GetProperty("id").GetGuid();
        var otherDetail = await FoundationRequestAsync(outsider, otherTenant + $"/products/{otherId:D}", csrfToken: otherCsrf);
        var otherItem = otherDetail.GetProperty("body");
        var request = Guid.NewGuid().ToString("D");
        var body = new
        {
            kind = "existing", date = "2026-12-18", supplierId = (Guid?)null, documentReference = (string?)null, lines = new[] { new
            {
                productId = otherId, unitId = otherItem.GetProperty("units")[0].GetProperty("id").GetGuid(),
                expectedProductVersion = uint.Parse(otherItem.GetProperty("revision").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                quantity = 4m, cost = (decimal?)null, manufacturerBatch = (string?)null, expiration = (string?)null
            } }
        };
        var otherIntake = await FoundationRequestAsync(outsider, otherTenant + "/stock-intakes", "POST", body, request, csrfToken: otherCsrf);
        var otherReplay = await FoundationRequestAsync(outsider, otherTenant + "/stock-intakes", "POST", body, request, csrfToken: otherCsrf);
        Assert.Equal(201, otherIntake.GetProperty("status").GetInt32());
        Assert.Equal(otherIntake.GetProperty("body").GetProperty("id").GetGuid(), otherReplay.GetProperty("body").GetProperty("id").GetGuid());
        await using (var db = database.CreateContext(other.TenantId))
        {
            var row = await db.StockIntakes.Include(value => value.Lines).SingleAsync(Token);
            Assert.NotNull(row.DistributedAt);
            Assert.Null(row.Total);
            Assert.Null(row.Lines.Single().Cost);
            Assert.Equal(4m, (await db.InventoryLots.SingleAsync(lot => lot.BusinessProductId == otherId, Token)).QuantityAvailableBase);
        }
        output.WriteLine("B06: CHROME 390/768/1366, ingress, non-sellable custody, allocation and tenant read boundary PASS.");
    }
}
