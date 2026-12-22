using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.Catalog.CreateCategory;
using MediPOS.Application.Modules.Catalog.CreateLocalBusinessProduct;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.SalesPos;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunBlueSecondaryAsync(PostgreSqlFixture database, string build, bool includeMaintenance)
    {
        var (owner, destination, _) = await SeedAsync(database);
        var (cashier, product, pack, _) = await SeedPosAsync(database, owner);
        const string medicineName = "Medicamento de prueba Blue";
        const string noStockName = "Producto sin existencias Blue";
        const string noUnitName = "Producto sin presentación Blue";
        const string lowStockName = "Producto con stock fraccionario Blue";
        const string legacyName = "Producto con precio histórico Blue";
        if (includeMaintenance)
        {
            await using var seed = IdentityAccessTestSetup.CreateServices(database, TimeProvider.System);
            await using var scope = seed.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var category = await services.GetRequiredService<CreateCategoryHandler>().HandleAsync(new("Productos Blue"), Token);
            var create = services.GetRequiredService<CreateLocalBusinessProductHandler>();
            var units = services.GetRequiredService<VersionedProductUnitsFixture>();
            var medicine = await create.HandleAsync(new(owner.TenantId, "BLUE-M", ProductType.Medicine, medicineName,
                category.Id, "Laboratorio Blue", null, new MedicineInput([new("Ingrediente sintético", "1 mg")], "Tableta", "Oral", "RS-BLUE"),
                2m, null, owner.ActorId), Token);
            var tablet = Assert.Single(await units.HandleAsync(new(owner.TenantId, medicine.Id, [new("Tableta", 1m, true)], owner.ActorId), Token));
            await SaleCheckoutTestData.ReceiveAsync(services, owner, medicine.Id, tablet.Id,
                [(7m, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(90))]);
            await SaleCheckoutTestData.ReceiveAsync(services, destination, medicine.Id, tablet.Id,
                [(19m, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(90))]);
            var noStock = await create.HandleAsync(new(owner.TenantId, "BLUE-Z", ProductType.Retail, noStockName,
                category.Id, "Marca Blue", null, null, 1m, null, owner.ActorId), Token);
            await units.HandleAsync(new(owner.TenantId, noStock.Id, [new("Unidad", 1m, true)], owner.ActorId), Token);
            await create.HandleAsync(new(owner.TenantId, "BLUE-N", ProductType.Retail, noUnitName,
                category.Id, "Marca Blue", null, null, 1m, null, owner.ActorId), Token);
            var lowStock = await create.HandleAsync(new(owner.TenantId, "BLUE-L", ProductType.Retail, lowStockName,
                category.Id, "Marca Blue", null, null, 1m, null, owner.ActorId), Token);
            var baseUnit = Assert.Single(await units.HandleAsync(new(owner.TenantId, lowStock.Id, [new("Unidad", 1m, true)], owner.ActorId), Token));
            await SaleCheckoutTestData.ReceiveAsync(services, owner, lowStock.Id, baseUnit.Id, [(0.5m, null)]);
            await using var historic = database.CreateContext(owner.TenantId);
            var legacy = BusinessProduct.CreateLocal(owner.TenantId, "BLUE-H", ProductType.Retail, legacyName, category.Id,
                "Marca Blue", null, null, 1.2345m, null, DateTimeOffset.UtcNow, true);
            historic.BusinessProducts.Add(legacy);
            historic.ProductUnits.Add(ProductUnit.Create(owner.TenantId, legacy.Id, owner.TenantId, "Unidad", 1m, true));
            await historic.SaveChangesAsync(Token);
        }
        var admin = User.Create("blue-secondary", "blue-secondary@example.test", "Administración de prueba", DateTimeOffset.UtcNow, true);
        string workerName;
        await using (var seed = database.CreateConstraintContext())
        {
            workerName = await seed.Users.Where(row => row.Id == cashier.UserId).Select(row => row.DisplayName).SingleAsync(Token);
            seed.Users.Add(admin);
            await seed.SaveChangesAsync(Token);
        }
        await using var host = new BrowserHost();
        await host.StartAsync(database, build, Token, access: true, platformAdministrator: admin.Id);
        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");

        async Task CaptureAsync(IPage page, string name)
        {
            if (!string.IsNullOrWhiteSpace(evidence))
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, name + ".png"), Animations = ScreenshotAnimations.Disabled });
        }
        async Task<ILocator> VerifyAsync(IPage page, string title, string action, string? capture = null)
        {
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = title, Exact = true });
            await Expect(dialog).ToBeVisibleAsync();
            var footer = dialog.Locator(":scope > footer");
            var primary = footer.GetByRole(AriaRole.Button, new() { Name = action, Exact = true });
            await Expect(primary).ToBeInViewportAsync();
            var cancel = footer.GetByRole(AriaRole.Button, new() { Name = "Cancelar", Exact = true });
            if (await cancel.CountAsync() > 0)
            {
                await Expect(cancel).ToHaveCountAsync(1);
                Assert.True(await footer.EvaluateAsync<bool>("(el, action) => { const buttons = [...el.querySelectorAll('button')]; const p = buttons.find(b => (b.getAttribute('aria-label') ?? b.textContent.trim()) === action); const c = buttons.find(b => b.textContent.trim() === 'Cancelar'); return p && c && buttons.indexOf(p) < buttons.indexOf(c); }", action));
            }
            var metrics = await dialog.Locator(".task-dialog-body")
                .EvaluateAsync<int[]>("el => [el.scrollHeight - el.clientHeight, el.scrollWidth - el.clientWidth]");
            Assert.True(metrics[1] <= 1);
            Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            output.WriteLine($"BLUE_SECONDARY {page.ViewportSize!.Width}x{page.ViewportSize.Height} {title} desplazamiento={metrics[0]}");
            if (capture is not null) await CaptureAsync(page, capture);
            return dialog;
        }
        async Task DismissAsync(IPage page, ILocator dialog)
        {
            await page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeVisibleAsync();
            await dialog.GetByRole(AriaRole.Button, new() { NameRegex = new("^Cerrar ") }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
        }

        var workspace = host.Origin + Workspace(owner);
        if (includeMaintenance)
        {
            await using var ownerContext = await host.NewBrowserContextAsync();
            var commercial = await ownerContext.NewPageAsync();
            commercial.SetDefaultTimeout(10000);
            await commercial.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
            await commercial.SetViewportSizeAsync(1366, 768);
            await SignInPersonalOwnerAsync(host, database, commercial, owner.UserId);
            await GoToAsync(commercial, workspace + "/empleados");
            await Button(commercial, "Lista").ClickAsync();
            foreach (var (tab, trigger, title, action, capture) in new[]
            {
                ("Perfil", "Editar perfil", "Editar perfil", "Guardar perfil", "blue-perfil-escritorio"),
                ("Sucursales", "Editar sucursales", "Asignar sucursales", "Guardar sucursales", null),
                ("Horarios", "Editar horario", "Configurar horario", "Guardar horario", "blue-horario-tablet"),
                ("Estado", "Revisar estado y desactivación", "Estado del integrante", "Desactivar empleado una vez", null),
            })
            {
                await commercial.SetViewportSizeAsync(tab == "Horarios" ? 768 : 1366, tab == "Horarios" ? 1024 : 768);
                var cashierRow = commercial.GetByRole(AriaRole.Row, new() { NameRegex = new("Cajero") });
                await cashierRow.GetByRole(AriaRole.Button, new() { Name = "Ver " + workerName, Exact = true }).ClickAsync();
                await Button(commercial, tab).ClickAsync();
                await Button(commercial, trigger).ClickAsync();
                await DismissAsync(commercial, await VerifyAsync(commercial, title, action, capture));
            }

            await GoToAsync(commercial, workspace + "/ventas");
            await Button(commercial, "Agregar " + legacyName).PressAsync("Space");
            var legacySelector = await VerifyAsync(commercial, "Agregar al ticket", "Agregar al ticket: " + legacyName);
            await Expect(Button(commercial, "Agregar al ticket: " + legacyName)).ToBeDisabledAsync();
            await legacySelector.GetByRole(AriaRole.Link, new() { Name = "Revisar el precio en Productos" }).ClickAsync();
            await Button(commercial, "Ver " + legacyName).ClickAsync();
            var legacyDetails = commercial.GetByRole(AriaRole.Dialog, new() { Name = "Detalle del producto" });
            await legacyDetails.GetByRole(AriaRole.Button, new() { Name = "Precios", Exact = true }).ClickAsync();
            await legacyDetails.GetByRole(AriaRole.Button, new() { Name = "Editar precios", Exact = true }).ClickAsync();
            var priceEditor = await VerifyAsync(commercial, "Editar precios", "Guardar precios");
            var legacyInput = priceEditor.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true });
            await Expect(legacyInput).ToHaveValueAsync("1.2345");
            await Expect(Button(commercial, "Guardar precios")).ToBeDisabledAsync();
            await legacyInput.FillAsync("1,23");
            var transition = await commercial.RunAndWaitForResponseAsync(() => Button(commercial, "Guardar precios").ClickAsync(),
                response => response.Request.Method == "PUT" && new Uri(response.Url).AbsolutePath.EndsWith("/prices", StringComparison.Ordinal));
            Assert.Equal(200, transition.Status);
            Assert.Equal(1.23m, (await transition.JsonAsync())!.Value.GetProperty("retailPrice").GetDecimal());

            await GoToAsync(commercial, workspace + "/productos");
            await Button(commercial, "Nuevo producto").ClickAsync();
            await DismissAsync(commercial, await VerifyAsync(commercial, "Nuevo producto", "Guardar producto"));
            foreach (var (tab, trigger, title, action, capture) in new[]
            {
                ("Datos", "Corregir datos del producto local", "Corregir datos locales", "Guardar corrección documentada", null),
                ("Precios", "Editar precios", "Editar precios", "Guardar precios", null),
                ("Presentaciones", "Configurar presentaciones", "Configurar presentaciones", "Guardar presentaciones", "blue-presentaciones-escritorio"),
                ("Datos", "Desactivar producto", "Cambiar estado del producto", "Desactivar producto", null),
            })
            {
                await Button(commercial, "Ver " + PosProduct).ClickAsync();
                var details = commercial.GetByRole(AriaRole.Dialog, new() { Name = "Detalle del producto", Exact = true });
                await details.GetByRole(AriaRole.Button, new() { Name = tab, Exact = true }).ClickAsync();
                await details.GetByRole(AriaRole.Button, new() { Name = trigger, Exact = true }).ClickAsync();
                await DismissAsync(commercial, await VerifyAsync(commercial, title, action, capture));
            }

            await GoToAsync(commercial, workspace + "/inventario");
            await Button(commercial, "Filtrar por " + PosProduct).ClickAsync();
            await Button(commercial, "Configurar mínimo").ClickAsync();
            await DismissAsync(commercial, await VerifyAsync(commercial, "Configurar mínimo de stock", "Guardar mínimo"));
            await Button(commercial, "Lotes").ClickAsync();
            await commercial.GetByRole(AriaRole.Button, new() { NameRegex = new("^Ajustar lote ") }).ClickAsync();
            await DismissAsync(commercial, await VerifyAsync(commercial, "Ajustar lote", "Registrar ajuste una vez"));
            await Button(commercial, "Registrar existencias iniciales").ClickAsync();
            var inventory = commercial.GetByRole(AriaRole.Dialog, new() { Name = "Apertura de existencias" });
            await inventory.GetByText("Agregar filas manualmente", new() { Exact = true }).ClickAsync();
            await inventory.GetByLabel("Código del producto").FillAsync("POS-B02");
            await inventory.GetByLabel("Cantidad inicial en unidades base").FillAsync("2");
            await inventory.GetByLabel("Costo por unidad base").FillAsync("1");
            await Button(commercial, "Agregar al conteo").ClickAsync();
            await DismissAsync(commercial, await VerifyAsync(commercial, "Apertura de existencias", "Confirmar ingreso de existencias iniciales"));

            await GoToAsync(commercial, workspace + "/transferencias/sencillo");
            await Button(commercial, "Nuevo envío de sencillo").ClickAsync();
            await commercial.GetByLabel("Sucursal destino de sencillo").SelectOptionAsync(destination.BranchId.ToString("D"));
            await commercial.GetByLabel("Importe de sencillo PEN").FillAsync("20.00");
            await Expect(Button(commercial, "Confirmar despacho de sencillo")).ToBeInViewportAsync();
            await CaptureAsync(commercial, "blue-sencillo-escritorio");

            var goodsApi = $"/api/tenants/{owner.TenantId:D}/transfers";
            var requested = await FoundationRequestAsync(commercial, goodsApi, "POST", new
            {
                sourceBranchId = owner.BranchId, destinationBranchId = destination.BranchId,
                lines = new[] { new { businessProductId = product, productUnitId = pack, quantity = 1 } },
            }, Guid.NewGuid().ToString("D"), destination.BranchId);
            Assert.Equal(201, requested.GetProperty("status").GetInt32());
            var goodsId = requested.GetProperty("body").GetProperty("id").GetGuid();
            var approved = await FoundationRequestAsync(commercial, goodsApi + $"/{goodsId:D}/approve", "POST", new { });
            Assert.Equal(200, approved.GetProperty("status").GetInt32());
            await GoToAsync(commercial, workspace + $"/transferencias?goodsId={goodsId:D}");
            await Button(commercial, "Preparar despacho por lotes").ClickAsync();
            await commercial.GetByRole(AriaRole.Button, new() { NameRegex = new("^Elegir lote ") }).ClickAsync();
            await commercial.GetByLabel("Cantidad base del lote").FillAsync("10");
            await Button(commercial, "Agregar asignación de lote").ClickAsync();
            await Expect(Button(commercial, "Confirmar despacho de mercadería")).ToBeEnabledAsync();
            await CaptureAsync(commercial, "blue-despacho-escritorio");
            var dispatched = await ResponseAsync(commercial, goodsApi + $"/{goodsId:D}/dispatch", Button(commercial, "Confirmar despacho de mercadería").ClickAsync);
            Assert.Equal(200, dispatched.Status);
            await commercial.SetViewportSizeAsync(768, 1024);
            await GoToAsync(commercial, host.Origin + Workspace(destination) + $"/transferencias?goodsId={goodsId:D}");
            await Button(commercial, "Revisar recepción por lotes").ClickAsync();
            await commercial.GetByLabel("Recibido base de asignación 1").FillAsync("10");
            await Expect(Button(commercial, "Confirmar recepción de mercadería")).ToBeEnabledAsync();
            Assert.True(await commercial.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            await CaptureAsync(commercial, "blue-recepcion-transferencia-tablet");
        }

        await using var cashierContext = await host.NewBrowserContextAsync();
        var pointOfSale = await cashierContext.NewPageAsync();
        pointOfSale.SetDefaultTimeout(10000);
        await pointOfSale.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await pointOfSale.SetViewportSizeAsync(390, 844);
        await SignInPersonalOwnerAsync(host, database, pointOfSale, cashier.UserId);
        await GoToAsync(pointOfSale, workspace + "/caja");
        var cash = await OpenFromUiAsync(pointOfSale, cashier, "100");
        var browseRequests = 0;
        var selectionRequests = 0;
        var searchRequests = 0;
        pointOfSale.Request += (_, request) =>
        {
            if (request.Url.Contains("/pos-products?", StringComparison.Ordinal))
            {
                if (request.Url.Contains("productId=", StringComparison.Ordinal)) Interlocked.Increment(ref selectionRequests);
                else Interlocked.Increment(ref browseRequests);
            }
            if (request.Url.Contains("/products/search?", StringComparison.Ordinal)) Interlocked.Increment(ref searchRequests);
        };
        if (includeMaintenance) await pointOfSale.SetViewportSizeAsync(1366, 768);
        await GoToAsync(pointOfSale, workspace + "/ventas");
        if (includeMaintenance)
        {
            var cards = pointOfSale.Locator(".pos-product-card");
            await Expect(cards).ToHaveCountAsync(6);
            var medicine = cards.Filter(new() { HasText = medicineName });
            await Expect(medicine).ToContainTextAsync("INGREDIENTE SINTETICO • 1 MG • Tableta");
            await Expect(medicine).ToContainTextAsync("Laboratorio Blue");
            await Expect(medicine).ToContainTextAsync("Stock vendible: 7 base");
            await Expect(cards.Filter(new() { HasText = noStockName })).ToContainTextAsync("Sin stock");
            await Expect(cards.Filter(new() { HasText = noUnitName })).ToContainTextAsync("Sin presentación activa");
            await Expect(cards.Filter(new() { HasText = lowStockName })).ToContainTextAsync("Stock insuficiente para la presentación");
            Assert.Equal(1, Volatile.Read(ref browseRequests));
            var bell = pointOfSale.GetByRole(AriaRole.Button, new() { NameRegex = new("^Notificaciones recientes") });
            await Expect(bell).ToHaveCountAsync(1);
            var content = pointOfSale.Locator(".workspace-main");
            var beforeBell = await content.EvaluateAsync<int>("node => node.clientWidth");
            Assert.True(await pointOfSale.Locator(".workspace-main").EvaluateAsync<bool>(
                "node => getComputedStyle(node).paddingInlineStart === getComputedStyle(node).paddingInlineEnd"));
            await Expect(pointOfSale.Locator(".notification-bell")).ToHaveCSSAsync("position", "fixed");
            await bell.ClickAsync();
            Assert.Equal(beforeBell, await content.EvaluateAsync<int>("node => node.clientWidth"));
            await Expect(pointOfSale.GetByRole(AriaRole.Link, new() { Name = "Ver notificaciones" })).ToBeFocusedAsync();
            await pointOfSale.Keyboard.PressAsync("Escape");
            await Expect(bell).ToBeFocusedAsync();
            await Button(pointOfSale, "Contraer navegación").ClickAsync();
            await Expect(pointOfSale.Locator(".rail-location")).ToBeVisibleAsync();
            await Button(pointOfSale, "Expandir navegación").ClickAsync();
            await CaptureAsync(pointOfSale, "refine-pos-catalogo-escritorio");
            var cardAction = Button(pointOfSale, "Agregar " + medicineName);
            await cardAction.ClickAsync();
            var selection = await VerifyAsync(pointOfSale, "Agregar al ticket", "Agregar al ticket: " + medicineName);
            Assert.Equal(1, Volatile.Read(ref selectionRequests));
            Assert.Equal(0, Volatile.Read(ref searchRequests));
            Assert.True(await selection.EvaluateAsync<bool>("el => { const body = el.querySelector('.task-dialog-body'); const section = body.querySelector('.form-section'); const heading = section.querySelector('.form-section-heading'); const color = x => getComputedStyle(x).backgroundColor; return color(body) !== color(section) && color(heading) !== color(section); }"));
            var footer = selection.Locator(":scope > footer");
            var submit = footer.GetByRole(AriaRole.Button, new() { Name = "Agregar al ticket: " + medicineName, Exact = true });
            var cancel = footer.GetByRole(AriaRole.Button, new() { Name = "Cancelar", Exact = true });
            var left = (await submit.BoundingBoxAsync())!;
            var right = (await cancel.BoundingBoxAsync())!;
            var frame = (await footer.BoundingBoxAsync())!;
            Assert.True(left.X + left.Width < right.X && Math.Abs((left.X + right.X + right.Width) / 2 - (frame.X + frame.Width / 2)) <= 2);
            await selection.GetByRole(AriaRole.Button, new() { Name = "Aumentar cantidad" }).ClickAsync();
            await Expect(selection.GetByText("S/ 4.00", new() { Exact = true })).ToBeVisibleAsync();
            await selection.GetByRole(AriaRole.Button, new() { Name = "Reducir cantidad" }).ClickAsync();
            await Expect(selection.GetByRole(AriaRole.Textbox, new() { NameRegex = new("^Cantidad a agregar") })).ToHaveValueAsync("1");
            await submit.FocusAsync();
            await pointOfSale.Keyboard.PressAsync("Tab");
            await Expect(cancel).ToBeFocusedAsync();
            await CaptureAsync(pointOfSale, "refine-pos-modal-escritorio");
            await DismissAsync(pointOfSale, selection);
            await Expect(cardAction).ToBeFocusedAsync();
            await Button(pointOfSale, "Agregar " + lowStockName).ClickAsync();
            var fractional = await VerifyAsync(pointOfSale, "Agregar al ticket", "Agregar al ticket: " + lowStockName);
            var addFraction = Button(pointOfSale, "Agregar al ticket: " + lowStockName);
            await Expect(addFraction).ToBeDisabledAsync();
            await fractional.GetByRole(AriaRole.Textbox, new() { NameRegex = new("^Cantidad a agregar") }).FillAsync("0,5");
            await Expect(fractional.GetByText("Disponible", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(fractional.GetByText("S/ 0.50", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(addFraction).ToBeEnabledAsync();
            await DismissAsync(pointOfSale, fractional);
            await pointOfSale.SetViewportSizeAsync(768, 1024);
            await Expect(Button(pointOfSale, "Abrir navegación")).ToBeVisibleAsync();
            Assert.True(await pointOfSale.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            await CaptureAsync(pointOfSale, "refine-pos-catalogo-tablet");
            await pointOfSale.SetViewportSizeAsync(390, 844);
            await pointOfSale.GetByRole(AriaRole.Searchbox).FillAsync(medicineName);
            await Expect(pointOfSale.Locator(".product-results .pos-product-card").Filter(new() { HasText = medicineName })).ToContainTextAsync("Stock vendible: 7 base");
            await CaptureAsync(pointOfSale, "refine-pos-busqueda-movil");
        }
        await pointOfSale.GetByRole(AriaRole.Searchbox).FillAsync("POS-B02");
        await Button(pointOfSale, "Agregar " + PosProduct).ClickAsync();
        var chooser = await VerifyAsync(pointOfSale, "Agregar al ticket", "Agregar al ticket: " + PosProduct, "blue-pos-presentacion-movil");
        await chooser.GetByRole(AriaRole.Combobox, new() { NameRegex = new("Presentación de") }).SelectOptionAsync(pack.ToString("D"));
        await chooser.GetByRole(AriaRole.Textbox, new() { NameRegex = new("^Cantidad a agregar") }).FillAsync("0,0125");
        await Expect(chooser.GetByText("S/ 0.26", new() { Exact = true })).ToBeVisibleAsync();
        await Button(pointOfSale, "Agregar al ticket: " + PosProduct).ClickAsync();
        await Button(pointOfSale, "Cobrar").ClickAsync();
        await VerifyAsync(pointOfSale, "Revisar y cobrar venta", "Confirmar venta y registrar pagos", "blue-pos-pagos-movil");
        var pay = Button(pointOfSale, "Confirmar venta y registrar pagos");
        await pointOfSale.GetByLabel("Efectivo (S/)").FillAsync("0.1001");
        await Expect(pay).ToBeDisabledAsync();
        await pointOfSale.GetByLabel("Efectivo (S/)").FillAsync("0,10");
        await pointOfSale.GetByLabel("Yape (S/)").FillAsync("0.16");
        await pointOfSale.GetByLabel("Efectivo recibido (S/, opcional)").FillAsync("1");
        await Expect(pointOfSale.GetByText("Vuelto: S/ 0.90", new() { Exact = true })).ToBeVisibleAsync();
        var confirmed = await pointOfSale.RunAndWaitForResponseAsync(() => pay.ClickAsync(),
            response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath.EndsWith("/confirm", StringComparison.Ordinal));
        Assert.Equal(200, confirmed.Status);
        var receipt = (await confirmed.JsonAsync())!.Value;
        Assert.Equal(0.26m, receipt.GetProperty("totalAmount").GetDecimal());
        var ticket = pointOfSale.GetByRole(AriaRole.Article, new() { Name = "Ticket interno" });
        await Expect(ticket).ToContainTextAsync("CONFIRMADA");
        await Expect(ticket).ToContainTextAsync("Total registrado: S/ 0.26");
        await Expect(ticket).ToContainTextAsync("Efectivo: S/ 0.10");
        await Expect(ticket).ToContainTextAsync("Yape: S/ 0.16");
        await using (var persisted = database.CreateContext(owner.TenantId))
        {
            var sale = receipt.GetProperty("saleId").GetGuid();
            var line = await persisted.SaleLines.SingleAsync(value => value.SaleId == sale, Token);
            Assert.Equal((0.125m, 0.26m), (line.BaseQuantity, line.LineTotal));
            Assert.Equal(0.26m, await persisted.SalePayments.Where(value => value.SaleId == sale).SumAsync(value => value.Amount, Token));
            Assert.Equal(-0.125m, await persisted.StockMovements.Where(value => value.SourceSaleLineId == line.Id).SumAsync(value => value.QuantityDeltaBase, Token));
        }
        await Button(pointOfSale, "Anular esta venta").ClickAsync();
        await DismissAsync(pointOfSale, await VerifyAsync(pointOfSale, "Anular venta confirmada", "Confirmar anulación"));
        await GoToAsync(pointOfSale, workspace + "/caja");
        await Button(pointOfSale, "Preparar cierre de mi caja").ClickAsync();
        await VerifyAsync(pointOfSale, "Cerrar y cuadrar caja", "Confirmar cierre de caja");
        await pointOfSale.GetByLabel("Efectivo físico contado (S/)").FillAsync("100.10");
        var closed = await ResponseAsync(pointOfSale, BranchApi(cashier) + $"/cash-sessions/{cash:D}/close",
            Button(pointOfSale, "Confirmar cierre de caja").ClickAsync);
        Assert.Equal(200, closed.Status);
        var settlement = (await closed.JsonAsync())!.Value;
        Assert.Equal(100.10m, settlement.GetProperty("expectedCashAmount").GetDecimal());
        Assert.Equal(0m, settlement.GetProperty("cashDifference").GetDecimal());
        await VerifyAsync(pointOfSale, "Resultado del arqueo", "Cerrar");
        await Expect(pointOfSale.GetByRole(AriaRole.Region, new() { Name = "Arqueo registrado" })).ToBeVisibleAsync();
        await CaptureAsync(pointOfSale, "blue-arqueo-movil");

        if (includeMaintenance)
        {
            await using var reporting = await host.NewBrowserContextAsync();
            var reportPage = await reporting.NewPageAsync();
            await GoToAsync(reportPage, host.Origin + "/");
            await host.SignInPageAsync(reportPage, owner.UserId);
            await GoToAsync(reportPage, workspace + "/reportes");
            var salesReport = await reportPage.RunAndWaitForResponseAsync(async () =>
                await reportPage.GetByLabel("Reporte", new() { Exact = true }).SelectOptionAsync("sales"),
                response => response.Request.Method == "GET" && new Uri(response.Url).AbsolutePath.EndsWith("/reports/sales", StringComparison.Ordinal));
            Assert.Equal(200, salesReport.Status);
            Assert.Equal(0.26m, (await salesReport.JsonAsync())!.Value.GetProperty("totals").GetProperty("salesAmount").GetDecimal());
            await Expect(reportPage.GetByRole(AriaRole.Table, new() { Name = "Ventas · filas del servidor" })).ToContainTextAsync("S/ 0.26");
        }

        await using var platform = await host.NewBrowserContextAsync();
        var administration = await platform.NewPageAsync();
        administration.SetDefaultTimeout(10000);
        await administration.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await administration.SetViewportSizeAsync(1366, 768);
        await GoToAsync(administration, host.Origin + "/");
        await host.SignInPageAsync(administration, admin.Id);
        await GoToAsync(administration, host.Origin + "/plataforma?area=businesses");
        await administration.GetByRole(AriaRole.Button, new() { NameRegex = new("^Gestionar ") }).First.ClickAsync();
        await Button(administration, "Gestionar licencia").ClickAsync();
        await DismissAsync(administration, await VerifyAsync(administration, "Gestionar licencia", "Renovar licencia"));

        // This isolated backend has no approved DIGEMID source. Replace only its read responses for the visual upload check.
        await administration.RouteAsync("**/platform/official-catalog/sources", route => route.FulfillAsync(new()
        {
            Json = new
            {
                canImport = true, canReview = false, canPublish = false,
                inputs = new[] { new { source = new { code = "fixture", institution = "Fuente sintética", officialReference = "Prueba",
                    reuseAuthorization = "Prueba", coverage = "Prueba", recordIdentifierDescription = "Código" }, version = "v2",
                    sha256 = new string('0', 64), originalWorkbookSha256 = new string('1', 64) } },
            },
        }));
        await administration.RouteAsync("**/platform/official-catalog/publications", route => route.FulfillAsync(new() { Json = Array.Empty<object>() }));
        await GoToAsync(administration, host.Origin + "/plataforma?area=catalog");
        await Button(administration, "Importar catálogo").ClickAsync();
        var import = await VerifyAsync(administration, "Importar catálogo", "Validar archivo", "blue-importacion-oficial-escritorio");
        Assert.True(await import.EvaluateAsync<bool>("el => Math.abs(el.getBoundingClientRect().height - innerHeight) <= 1"));
        await Expect(import.GetByRole(AriaRole.Complementary)).ToContainTextAsync("Fuente sintética");
        Assert.True(await import.GetByLabel("Archivo XLSX original aprobado").EvaluateAsync<bool>("el => el.getBoundingClientRect().width < innerWidth * .85"));
        await DismissAsync(administration, import);
    }
}
