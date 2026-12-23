using ClosedXML.Excel;
using MediPOS.Application.Modules.Branches.CreateBranch;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    [Fact]
    public async Task B06IntakeKeepsControlsReachableWithLargeWorkbookAndTouch()
    {
        var (build, _, _) = BrowserHost.ReadInputs();
        await using var database = new PostgreSqlFixture();
        await database.StartForBrowserAsync();
        await using var host = new BrowserHost();
        await host.StartAsync(database, build, Token, access: true);
        var (owner, _, _) = await SeedAsync(database);
        await using var context = await host.NewBrowserContextAsync(touch: true);
        var page = await context.NewPageAsync();
        await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var address = host.Origin + Workspace(owner) + "/abastecimiento";
        var csrf = await host.CsrfAsync(context);
        var category = await FoundationRequestAsync(page, tenant + "/categories", "POST",
            new { name = "Venta general UX" }, csrfToken: csrf);
        Assert.Equal(201, category.GetProperty("status").GetInt32());
        var longName = string.Join(" ", Enumerable.Repeat("Producto con una descripción comercial extensa", 4));
        var product = await FoundationRequestAsync(page, tenant + "/products/local", "POST", new
        {
            name = longName, productType = "retail", brandOrLaboratory = "", internalCode = (string?)null,
            categoryId = category.GetProperty("body").GetProperty("id").GetGuid(), retailPrice = 3m,
            initialUnits = new[] { new { name = "Unidad", conversionToBase = 1, isBaseUnit = true } }
        }, Guid.NewGuid().ToString("D"), csrfToken: csrf);
        Assert.Equal(201, product.GetProperty("status").GetInt32());
        var productId = product.GetProperty("body").GetProperty("id").GetGuid();
        var saved = await FoundationReadAsync(page, tenant + $"/products/{productId:D}");
        var sku = saved.GetProperty("product").GetProperty("internalCode").GetString()!;
        await GoToAsync(page, address);
        await page.GetByText("Excel", new() { Exact = true }).TapAsync();
        var download = await page.RunAndWaitForDownloadAsync(() => Button(page, "Descargar plantilla").TapAsync());
        var template = await File.ReadAllBytesAsync(await download.PathAsync(), Token);
        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        foreach (var count in new[] { 50, 200 })
        {
            using var templateStream = new MemoryStream(template, writable: false);
            using var workbook = new XLWorkbook(templateStream);
            var sheet = workbook.Worksheet("Ingreso");
            for (var row = 2; row <= count + 1; row++)
            {
                sheet.Cell(row, 1).Value = sku;
                sheet.Cell(row, 3).Value = "Unidad";
                sheet.Cell(row, 4).Value = 1;
                sheet.Cell(row, 5).Value = 2m;
            }
            using var prepared = new MemoryStream();
            workbook.SaveAs(prepared);
            await GoToAsync(page, address);
            await page.GetByText("Excel", new() { Exact = true }).TapAsync();
            var workbookResponse = await page.RunAndWaitForResponseAsync(() => page.GetByLabel("Archivo Excel de compra").SetInputFilesAsync(new FilePayload
            {
                Name = "ingreso-reflow.xlsx",
                MimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                Buffer = prepared.ToArray(),
            }), response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath == tenant + "/stock-intakes/workbook/preview");
            Assert.Equal(200, workbookResponse.Status);
            var wizard = page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo ingreso", Exact = true });
            await Expect(wizard).ToBeVisibleAsync();
            await Button(page, "Siguiente").TapAsync();
            await Expect(wizard.GetByRole(AriaRole.Heading, new() { Name = "Datos", Exact = true })).ToBeVisibleAsync();
            await Button(page, "Siguiente").ClickAsync();
            await Expect(wizard.GetByRole(AriaRole.Heading, new() { Name = "Productos", Exact = true })).ToBeVisibleAsync();
            var rows = wizard.Locator(".intake-worksheet tbody tr");
            await Expect(rows).ToHaveCountAsync(count);
            await page.SetViewportSizeAsync(390, 440);
            await rows.Last.GetByRole(AriaRole.Button, new() { NameRegex = new("^Editar partida") }).FocusAsync();
            await Expect(Button(page, "Guardar ingreso")).ToBeInViewportAsync();
            await Expect(wizard.GetByRole(AriaRole.Button, new() { Name = "Cerrar Nuevo ingreso" })).ToBeInViewportAsync();
            if (!string.IsNullOrWhiteSpace(evidence))
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, $"b06-tactil-{count}.png") });
            var metrics = await context.NewCDPSessionAsync(page);
            foreach (var zoom in new[] { 125, 200 })
            {
                await metrics.SendAsync("Emulation.setDeviceMetricsOverride", new Dictionary<string, object>
                {
                    ["width"] = 1366 * 100 / zoom,
                    ["height"] = 768 * 100 / zoom,
                    ["deviceScaleFactor"] = zoom / 100d,
                    ["mobile"] = false
                });
                await Expect(Button(page, "Guardar ingreso")).ToBeInViewportAsync();
                Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
                if (!string.IsNullOrWhiteSpace(evidence))
                    await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, $"b06-zoom-{count}-{zoom}.png") });
            }
            await metrics.SendAsync("Emulation.clearDeviceMetricsOverride");
            await metrics.DetachAsync();
            await page.SetViewportSizeAsync(390, 440);
            await Button(page, "Cerrar Nuevo ingreso").TapAsync();
            await Expect(wizard).ToBeHiddenAsync();
            await page.SetViewportSizeAsync(390, 844);
        }
        await using var verify = database.CreateContext(owner.TenantId);
        Assert.False(await verify.StockIntakes.AnyAsync(Token));
        Assert.False(await verify.InventoryLots.AnyAsync(lot => lot.BusinessProductId == productId, Token));
    }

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
        var syrup = GlobalProduct.Create(ProductType.Medicine, "Jarabe B06", medicines.Id, "Laboratorio de prueba", null,
            MedicineData.Create([MedicineComponent.Create("Ingrediente de prueba", "5 mg/5 mL")], "Jarabe", null, null), now);
        await using (var db = database.CreateContext(owner.TenantId))
        {
            db.Categories.Add(category);
            await db.SaveChangesAsync(Token);
        }
        await using (var db = database.CreateContext())
        {
            db.Categories.Add(medicines);
            db.GlobalProducts.AddRange(reference, syrup);
            await db.SaveChangesAsync(Token);
        }

        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        (int Width, int Height)[] viewports = [(320, 640), (390, 844), (768, 1024), (1024, 768), (1366, 768), (1920, 1080)];
        var baselineViewports = includeBaselineVisuals ? viewports : [];
        async Task CaptureAsync(string name, int width)
        {
            Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            if (!string.IsNullOrWhiteSpace(evidence))
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, $"b06-{name}-{width}.png"), Animations = ScreenshotAnimations.Disabled });
        }
        async Task GoToProductsStepAsync()
        {
            await Button(page, "Siguiente").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Datos", Exact = true })).ToBeVisibleAsync();
            await Button(page, "Siguiente").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Productos", Exact = true })).ToBeVisibleAsync();
        }
        var intake = workspace + "/abastecimiento?nueva=1";
        if (includeBaselineVisuals)
        {
            await page.SetViewportSizeAsync(390, 844);
            await GoToAsync(page, workspace + "/productos");
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Nuevo producto", Exact = true })).ToBeEnabledAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Sin productos", Exact = true })).ToBeVisibleAsync();
            await CaptureAsync("catalogo-vacio", 390);
            await Button(page, "Nuevo producto").ClickAsync();
            var catalogProduct = page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo producto", Exact = true });
            await catalogProduct.GetByLabel("Nombre del producto").FillAsync("Producto de catálogo B06");
            await catalogProduct.GetByLabel("Categoría").SelectOptionAsync(category.Id.ToString("D"));
            await catalogProduct.GetByLabel("Precio de venta (S/)").FillAsync("2.00");
            await catalogProduct.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
            await Expect(catalogProduct.GetByText("Producto guardado sin stock.", new() { Exact = true })).ToBeVisibleAsync();
            await catalogProduct.GetByRole(AriaRole.Button, new() { Name = "Listo", Exact = true }).ClickAsync();
            await Expect(Button(page, "Ver Producto de catálogo B06")).ToBeVisibleAsync();
            await using (var seeded = database.CreateContext(owner.TenantId))
            {
                var created = await seeded.BusinessProducts.SingleAsync(row => row.Name == "Producto de catálogo B06", Token);
                Assert.False(await seeded.InventoryLots.AnyAsync(row => row.BusinessProductId == created.Id, Token));
                Assert.False(await seeded.Purchases.AnyAsync(Token));
                Assert.False(await seeded.StockIntakes.AnyAsync(Token));
            }
            await GoToAsync(page, workspace + "/abastecimiento");
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Aún no hay ingresos registrados", Exact = true })).ToBeVisibleAsync();
            await CaptureAsync("historial-vacio", 390);
        }
        await GoToAsync(page, intake);
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo ingreso", Exact = true })).ToBeVisibleAsync();
        if (includeBaselineVisuals) await CaptureAsync("ingreso-proveedor", 390);
        await GoToProductsStepAsync();
        if (includeBaselineVisuals) await CaptureAsync("ingreso-vacio", 390);
        await Button(page, "Nuevo producto").ClickAsync();
        var manual = page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo producto", Exact = true });
        await manual.GetByLabel("Nombre del producto").FillAsync("Producto B06");
        await manual.GetByLabel("Categoría").SelectOptionAsync(category.Id.ToString("D"));
        await manual.GetByLabel("Precio de venta (S/)").FillAsync("4.25");
        await manual.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
        await Expect(manual).Not.ToBeVisibleAsync();
        var lineEditor = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar partida", Exact = true });
        await page.GetByLabel("Cantidad", new() { Exact = true }).FillAsync("6");
        await page.GetByLabel("Costo por presentación (S/)", new() { Exact = true }).FillAsync("2.50");
        if (includeBaselineVisuals) await CaptureAsync("editar-partida", 390);
        await lineEditor.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
        if (includeBaselineVisuals) await CaptureAsync("ingreso-una-partida", 390);
        await page.RouteAsync("**/stock-intakes/v2", async route =>
        {
            await using var committed = await route.FetchAsync();
            Assert.Equal(201, committed.Status);
            await route.AbortAsync();
        }, new() { Times = 1 });
        await Button(page, "Guardar ingreso").ClickAsync();
        await Expect(page.GetByText("Ingreso por conciliar", new() { Exact = true })).ToBeVisibleAsync();
        await Button(page, "Consultar constancia original").ClickAsync();
        await Expect(page.GetByText("Ingreso registrado.", new() { Exact = true })).ToBeVisibleAsync();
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
            Assert.EndsWith("-CP0001", row.Identifier);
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
            var bell = page.Locator(".notification-bell");
            await Expect(bell).ToHaveCountAsync(1);
            if (width is 390 or 1366)
            {
                await bell.GetByRole(AriaRole.Button).ClickAsync();
                await Expect(bell.GetByRole(AriaRole.Link, new() { Name = "Ver notificaciones", Exact = true })).ToBeVisibleAsync();
                await Expect(bell.GetByText("No hay avisos en esta sucursal.", new() { Exact = true })).ToBeVisibleAsync();
                await CaptureAsync("avisos", width);
                await page.Keyboard.PressAsync("Escape");
            }
            await CaptureAsync("productos-tarjetas", width);
            await Button(page, "Tabla").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Table)).ToBeVisibleAsync();
            await CaptureAsync("productos-tabla", width);
            await Button(page, "Categorías").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Categorías", Exact = true })).ToBeVisibleAsync();
            await Button(page, "Tarjetas").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Medicamentos", Exact = true })).ToBeVisibleAsync();
            await CaptureAsync("categorias-tarjetas", width);
            await Button(page, "Tabla").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Directorio de categorías" })).ToBeVisibleAsync();
            await CaptureAsync("categorias-tabla", width);
            await Button(page, "Volver a productos").ClickAsync();
            var version = await page.EvaluateAsync<double>("performance.timeOrigin");
            await Button(page, "Registrar existencias de Producto B06").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Registrar existencias", Exact = true })).ToBeVisibleAsync();
            Assert.Equal(version, await page.EvaluateAsync<double>("performance.timeOrigin"));
            await Button(page, "Siguiente").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Partidas del ingreso" }).Last).ToBeVisibleAsync();
            await CaptureAsync("ingreso", width);
            await Button(page, "Nuevo producto").ClickAsync();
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
            await Expect(manual).ToBeVisibleAsync();
            var childBounds = await manual.BoundingBoxAsync();
            Assert.NotNull(childBounds);
            await page.Mouse.DblClickAsync(2, 2);
            await page.Mouse.MoveAsync(childBounds.X + childBounds.Width / 2, childBounds.Y + 10);
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(2, 2, new() { Steps = 5 });
            await page.Mouse.UpAsync();
            await Expect(manual).ToBeVisibleAsync();
            await manual.GetByRole(AriaRole.Button, new() { Name = "Cerrar Nuevo producto", Exact = true }).ClickAsync();
            await Expect(manual).Not.ToBeVisibleAsync();
            await Expect(Button(page, "Nuevo producto")).ToBeFocusedAsync();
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
        var table = page.GetByRole(AriaRole.Region, new() { Name = "Distribución por partida" }).GetByRole(AriaRole.Table);
        await table.GetByRole(AriaRole.Textbox).Nth(0).FillAsync("4");
        await table.GetByRole(AriaRole.Textbox).Nth(1).FillAsync("3");
        await Expect(Button(page, "Confirmar distribución")).ToBeDisabledAsync();
        await table.GetByRole(AriaRole.Textbox).Nth(1).FillAsync("2");
        await page.GetByLabel("Mercadería disponible en las sucursales indicadas").CheckAsync();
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
            await Expect(adjustment).ToBeVisibleAsync();
            await adjustment.GetByRole(AriaRole.Button, new() { Name = "Cerrar Ajustar stock", Exact = true }).ClickAsync();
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
        await Button(page, "Ver vencimiento confirmado").ClickAsync();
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
        if (includeBaselineVisuals) await page.SetViewportSizeAsync(390, 844);
        await GoToAsync(page, intake);
        await GoToProductsStepAsync();
        await Button(page, "Nuevo producto").ClickAsync();
        await Button(page, "Medicamento").ClickAsync();
        await Button(page, "Desde DIGEMID").ClickAsync();
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar referencias DIGEMID no incorporadas" }).FillAsync("Referencia B06");
        await Button(page, "Elegir Referencia B06").ClickAsync();
        var adoption = manual;
        await Expect(adoption.GetByLabel("Unidad base de venta")).ToHaveValueAsync("Tableta");
        await Expect(adoption.GetByLabel("Forma farmacéutica")).ToHaveAttributeAsync("readonly", "");
        await adoption.GetByLabel("Precio de venta base (S/)").FillAsync("3.25");
        await Button(page, "Agregar presentación").ClickAsync();
        await adoption.GetByLabel("Contenido en tableta · 1").FillAsync("10");
        await Expect(adoption.GetByLabel("Precio de presentación 1")).ToHaveValueAsync("32.50");
        await adoption.GetByLabel("Precio de presentación 1").FillAsync("30");
        await adoption.GetByLabel("Precio de venta base (S/)").FillAsync("4.00");
        await Expect(adoption.GetByLabel("Precio de presentación 1")).ToHaveValueAsync("30.00");
        if (includeBaselineVisuals) await CaptureAsync("digemid-tableta", 390);
        await adoption.GetByRole(AriaRole.Button, new() { Name = "Guardar", Exact = true }).ClickAsync();
        await Expect(adoption).Not.ToBeVisibleAsync();
        await Expect(page.GetByLabel("Lote fabricante")).ToBeVisibleAsync();
        await Button(page, "Cerrar Editar partida").ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Quitar partida") }).ClickAsync();
        if (includeBaselineVisuals)
        {
            await Button(page, "Nuevo producto").ClickAsync();
            await Button(page, "Medicamento").ClickAsync();
            await Button(page, "Desde DIGEMID").ClickAsync();
            await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar referencias DIGEMID no incorporadas" }).FillAsync("Jarabe B06");
            await Button(page, "Elegir Jarabe B06").ClickAsync();
            await Expect(adoption.GetByLabel("Forma farmacéutica")).ToHaveValueAsync("Jarabe");
            await Expect(adoption.GetByLabel("Concentración", new() { Exact = true })).ToHaveValueAsync(
                new System.Text.RegularExpressions.Regex(@"5\s*mg\s*/\s*5\s*ml", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            await Expect(adoption.GetByLabel("Unidad base de venta")).ToHaveValueAsync("Frasco");
            await CaptureAsync("digemid-jarabe", 390);
            await Button(page, "Cerrar Nuevo producto").ClickAsync();
        }

        Guid medicineId;
        string medicineSku;
        await using (var db = database.CreateContext(owner.TenantId))
        {
            var product = await db.BusinessProducts.SingleAsync(row => row.GlobalProductId == reference.Id, Token);
            medicineId = product.Id;
            medicineSku = product.InternalCode;
        }
        var wizard = page.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo ingreso", Exact = true });
        var download = await page.RunAndWaitForDownloadAsync(() =>
            wizard.GetByRole(AriaRole.Button, new() { Name = "Descargar plantilla", Exact = true }).ClickAsync());
        await using var template = File.OpenRead(await download.PathAsync());
        using var workbook = new XLWorkbook(template);
        var sheet = workbook.Worksheet("Ingreso");
        Assert.True(workbook.Worksheet("Metadatos").IsProtected);
        Assert.True(sheet.AutoFilter.IsEnabled);
        foreach (var row in new[] { 2, 3, 4 })
        {
            sheet.Cell(row, 1).Value = row == 4 ? "SKU-NO-EXISTE-B06" : medicineSku;
            sheet.Cell(row, 3).Value = "Tableta";
            sheet.Cell(row, 4).Value = 2;
            if (row != 3) sheet.Cell(row, 5).Value = 1.25;
            sheet.Cell(row, 6).Value = "FAB-B06";
            sheet.Cell(row, 7).Value = now.AddMonths(row).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (row == 3) sheet.Cell(row, 8).Value = "Mercadería existente";
        }
        using var workbookBytes = new MemoryStream();
        workbook.SaveAs(workbookBytes);
        var preview = await page.RunAndWaitForResponseAsync(() => wizard.GetByLabel("Archivo Excel de compra").SetInputFilesAsync(new FilePayload
        {
            Name = "ingreso-b06.xlsx",
            MimeType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            Buffer = workbookBytes.ToArray(),
        }), response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath == tenant + "/stock-intakes/workbook/preview");
        Assert.Equal(200, preview.Status);
        await Expect(page.GetByText("2 partidas importadas · 1 por corregir", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Button(page, "Guardar ingreso").ClickAsync();
        var rowCorrection = page.Locator("summary").Filter(new() { HasText = "Corregir fila 4" });
        await Expect(rowCorrection).ToBeFocusedAsync();
        await rowCorrection.ClickAsync();
        await Button(page, "Retirar fila").ClickAsync();
        await Expect(page.GetByText("1 con costo desconocido", new() { Exact = true })).ToBeVisibleAsync();
        await Button(page, "Guardar ingreso").ClickAsync();
        await Expect(page.GetByText("Ingreso registrado.", new() { Exact = true })).ToBeVisibleAsync();
        Guid mixedIntake;
        await using (var db = database.CreateContext(owner.TenantId))
        {
            var lines = await db.StockIntakeLines.Where(row => row.BusinessProductId == medicineId).ToArrayAsync(Token);
            mixedIntake = lines.First().IntakeId;
            Assert.Equal(2, lines.Length);
            Assert.Equal(2, lines.Select(row => row.Expiration).Distinct().Count());
            Assert.Equal(2, lines.Select(row => row.LotCode).Distinct().Count());
            Assert.All(lines, row => Assert.Equal("FAB-B06", row.ManufacturerBatch));
            Assert.Null(lines.Single(row => row.Kind == StockIntakeKind.ExistingMerchandise).Cost);
            Assert.Equal(1.25m, lines.Single(row => row.Kind == StockIntakeKind.Purchase).Cost);
            Assert.False(await db.InventoryLots.AnyAsync(row => row.BusinessProductId == medicineId, Token));
        }
        await Expect(Button(page, "Distribuir")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        if (includeBaselineVisuals)
        {
            await Expect(page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar ingreso", Exact = true })).ToBeVisibleAsync();
            await CaptureAsync("historial-guardado", 390);
            await using var services = IdentityAccessTestSetup.CreateServices(database, TimeProvider.System);
            await using var scope = services.CreateAsyncScope();
            await using var db = database.CreateContext(owner.TenantId);
            var legal = await db.Branches.Where(row => row.Id == owner.BranchId).Select(row => row.LegalEntityId).SingleAsync(Token);
            var branches = scope.ServiceProvider.GetRequiredService<CreateBranchHandler>();
            for (var index = 1; index <= 3; index++)
                await branches.HandleAsync(new(owner.TenantId, legal, $"Sucursal adicional {index}", owner.UserId), Token);
            await GoToAsync(page, workspace + $"/abastecimiento?ingreso={mixedIntake:D}&distribuir=1");
            var jump = page.GetByLabel("Ir a sucursal");
            await Expect(jump).ToBeVisibleAsync();
            await jump.SelectOptionAsync(new SelectOptionValue { Label = "Sucursal adicional 3" });
            await Expect(page.GetByRole(AriaRole.Columnheader, new() { Name = "Sucursal adicional 3" })).ToBeInViewportAsync();
            Assert.True(await page.Locator(".intake-distribution-frame .data-table")
                .EvaluateAsync<bool>("table => table.scrollLeft > 0 && table.closest('dialog').scrollLeft === 0 && table.closest('.task-dialog-body').scrollLeft === 0"));
            await CaptureAsync("distribucion-muchas", 390);
        }

        await using (var db = database.CreateContext(owner.TenantId))
        {
            var created = new DateTimeOffset(2025, 5, 10, 3, 0, 0, TimeSpan.Zero);
            for (var index = 0; index < 12; index++)
                db.Purchases.Add(Purchase.Create(owner.TenantId, owner.BranchId, null, $"LEGADO-UX-{index:00}", owner.UserId, created.AddSeconds(index)));
            await db.SaveChangesAsync(Token);
        }
        var projection = tenant + "/stock-intakes/history";
        var first = await FoundationReadAsync(page, projection + "?date=2025-05-09&q=LEGADO-UX");
        var last = await FoundationReadAsync(page, projection + "?date=2025-05-08&until=2025-05-09&q=LEGADO-UX&offset=10");
        Assert.Equal(12, first.GetProperty("total").GetInt32());
        Assert.Equal(10, first.GetProperty("rows").GetArrayLength());
        Assert.Equal(12, last.GetProperty("total").GetInt32());
        Assert.Equal(2, last.GetProperty("rows").GetArrayLength());
        Assert.Equal(12, first.GetProperty("rows").EnumerateArray().Concat(last.GetProperty("rows").EnumerateArray())
            .Select(row => row.GetProperty("id").GetGuid()).Distinct().Count());
        var wrongDay = await FoundationReadAsync(page, projection + "?date=2025-05-10&q=LEGADO-UX");
        Assert.Equal(0, wrongDay.GetProperty("total").GetInt32());

        var current = await FoundationReadAsync(page, tenant + $"/products/{productId:D}");
        var dateForSequence = "2025-05-11";
        var competition = new
        {
            date = dateForSequence, identifier = (string?)null, supplierId = (Guid?)null,
            lines = new[] { new { productId, unitId = transferUnitId,
                expectedProductVersion = uint.Parse(current.GetProperty("revision").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                quantity = 1m, cost = 1m, manufacturerBatch = (string?)null, expiration = (string?)null, nature = "purchase" } },
        };
        var posts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            FoundationRequestAsync(page, tenant + "/stock-intakes/v2", "POST", competition, Guid.NewGuid().ToString("D"), csrfToken: csrf)));
        Assert.All(posts, post => Assert.Equal(201, post.GetProperty("status").GetInt32()));
        var numbering = await FoundationReadAsync(page, projection + $"?date={dateForSequence}");
        Assert.Collection(numbering.GetProperty("rows").EnumerateArray()
            .Select(row => row.GetProperty("identifier").GetString()).Order(StringComparer.Ordinal),
            code => Assert.Equal("11-05-2025-CP0001", code), code => Assert.Equal("11-05-2025-CP0002", code));
        var personalized = competition with { identifier = "CONTEO-UX-1" };
        var duplicates = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            FoundationRequestAsync(page, tenant + "/stock-intakes/v2", "POST", personalized, Guid.NewGuid().ToString("D"), csrfToken: csrf)));
        Assert.Single(duplicates, result => result.GetProperty("status").GetInt32() == 201);
        var collision = Assert.Single(duplicates, result => result.GetProperty("status").GetInt32() == 409);
        Assert.Equal("purchasing.intake_identifier_exists", collision.GetProperty("body").GetProperty("code").GetString());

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
        output.WriteLine("B06-UX: Chrome, intake recovery, workbook, mixed nature, custody, distribution and tenant boundary PASS.");
    }
}
