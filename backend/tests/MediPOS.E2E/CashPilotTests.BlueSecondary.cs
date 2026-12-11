using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunBlueSecondaryAsync(PostgreSqlFixture database, string build, bool includeMaintenance)
    {
        var (owner, destination, _) = await SeedAsync(database);
        var (cashier, product, pack, _) = await SeedPosAsync(database, owner);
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
            await Expect(dialog.Locator("footer").GetByRole(AriaRole.Button, new() { Name = action, Exact = true })).ToBeInViewportAsync();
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
        await GoToAsync(pointOfSale, workspace + "/ventas");
        await pointOfSale.GetByRole(AriaRole.Searchbox).FillAsync("POS-B02");
        await Button(pointOfSale, "Elegir presentación").ClickAsync();
        var chooser = await VerifyAsync(pointOfSale, "Agregar al ticket", "Seleccionar " + PosProduct, "blue-pos-presentacion-movil");
        await chooser.GetByRole(AriaRole.Combobox, new() { NameRegex = new("Presentación de") }).SelectOptionAsync(pack.ToString("D"));
        await Button(pointOfSale, "Seleccionar " + PosProduct).ClickAsync();
        await Button(pointOfSale, "Cobrar").ClickAsync();
        await VerifyAsync(pointOfSale, "Revisar y cobrar venta", "Confirmar venta y registrar pagos", "blue-pos-pagos-movil");
        await pointOfSale.GetByLabel("Efectivo (S/)").FillAsync("21.25");
        await Button(pointOfSale, "Confirmar venta y registrar pagos").ClickAsync();
        var ticket = pointOfSale.GetByRole(AriaRole.Article, new() { Name = "Ticket interno" });
        await Expect(ticket).ToContainTextAsync("CONFIRMADA");
        await Button(pointOfSale, "Anular esta venta").ClickAsync();
        await DismissAsync(pointOfSale, await VerifyAsync(pointOfSale, "Anular venta confirmada", "Confirmar anulación"));
        await GoToAsync(pointOfSale, workspace + "/caja");
        await Button(pointOfSale, "Preparar cierre de mi caja").ClickAsync();
        await VerifyAsync(pointOfSale, "Cerrar y cuadrar caja", "Confirmar cierre de caja");
        await pointOfSale.GetByLabel("Efectivo físico contado (S/)").FillAsync("121.25");
        var closed = await ResponseAsync(pointOfSale, BranchApi(cashier) + $"/cash-sessions/{cash:D}/close",
            Button(pointOfSale, "Confirmar cierre de caja").ClickAsync);
        Assert.Equal(200, closed.Status);
        await VerifyAsync(pointOfSale, "Resultado del arqueo", "Cerrar");
        await Expect(pointOfSale.GetByRole(AriaRole.Region, new() { Name = "Arqueo registrado" })).ToBeVisibleAsync();
        await CaptureAsync(pointOfSale, "blue-arqueo-movil");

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
