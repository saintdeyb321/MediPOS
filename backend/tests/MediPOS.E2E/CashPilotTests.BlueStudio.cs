using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.SetMembershipBranches;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task MeasureAdoptionLayoutAsync(PostgreSqlFixture database, string build, bool baseline)
    {
        var (owner, _, _) = await SeedAsync(database);
        var now = DateTimeOffset.UtcNow;
        var category = Category.Create("Medicamentos RFA", now);
        var data = MedicineData.Create([MedicineComponent.Create("Ingrediente sintético RFA", "1 mg")], "Tableta", "Oral", "RS-PRUEBA");
        await using (var seed = database.CreateContext(owner.TenantId))
        {
            seed.Categories.Add(category);
            seed.GlobalProducts.Add(GlobalProduct.Create(ProductType.Medicine, "Referencia RFA", category.Id, "Laboratorio sintético RFA", null, data, now));
            await seed.SaveChangesAsync(Token);
        }
        await using var host = new BrowserHost();
        await host.StartAsync(database, build, Token, access: true);
        await using var context = await host.NewBrowserContextAsync();
        var page = await context.NewPageAsync();
        await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        await page.SetViewportSizeAsync(1366, 768);
        await GoToAsync(page, host.Origin + Workspace(owner) + "/productos?catalogo=global");
        var form = await AdoptionFormAsync(page);
        var dialog = page.GetByRole(AriaRole.Dialog);
        var body = dialog.Locator(".task-dialog-body");
        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        async Task CaptureAsync(string name)
        {
            if (!string.IsNullOrWhiteSpace(evidence))
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, name + ".png"), Animations = ScreenshotAnimations.Disabled });
        }
        async Task MeasureAsync(int interactions)
        {
            var dimensions = await body.EvaluateAsync<int[]>("el => [el.scrollHeight, el.clientHeight, el.scrollWidth, el.clientWidth]");
            Assert.True(dimensions[2] <= dimensions[3]);
            Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
            output.WriteLine($"ADOPCION {page.ViewportSize!.Width}x{page.ViewportSize.Height} cuerpo={dimensions[0]} ventana={dimensions[1]} desplazamiento={dimensions[0] - dimensions[1]} acciones={interactions}");
            if (!baseline && page.ViewportSize!.Width == 1366)
                output.WriteLine(await body.EvaluateAsync<string>("""
                    el => JSON.stringify([...el.querySelectorAll('.task-form, .task-identity, .form-section, .form-grid, .form-support')]
                      .map(e => [e.className, Math.round(e.getBoundingClientRect().width), Math.round(e.getBoundingClientRect().height),
                        getComputedStyle(e).gridTemplateColumns]))
                    """));
            if (!baseline && page.ViewportSize!.Width >= 1366) Assert.InRange(dimensions[0] - dimensions[1], 0, 1);
        }
        await form.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true }).FillAsync(baseline ? "1.2345" : "6,5");
        if (baseline)
        {
            await MeasureAsync(2);
            await CaptureAsync("adopcion-antes");
            await Button(page, "Continuar").ClickAsync();
            await Expect(Button(page, "Asociar al negocio")).ToBeEnabledAsync();
            await MeasureAsync(2);
            await CaptureAsync("adopcion-antes-revision");
            return;
        }
        var submit = Button(page, "Añadir producto");
        await Expect(dialog.GetByText("Medicamentos RFA", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(dialog.GetByText("RS-PRUEBA", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(submit).ToBeEnabledAsync();
        await Expect(dialog.Locator("footer").GetByRole(AriaRole.Button, new() { Name = "Añadir producto" })).ToBeInViewportAsync();
        var contrast = await dialog.Locator(".task-dialog-heading").EvaluateAsync<double>("""
            el => {
              const lum = color => color.match(/\d+/g).slice(0, 3).map(Number).map(c => c / 255)
                .map(c => c <= .04045 ? c / 12.92 : ((c + .055) / 1.055) ** 2.4)
                .reduce((sum, c, i) => sum + c * [.2126, .7152, .0722][i], 0);
              const style = getComputedStyle(el);
              const bg = lum(style.backgroundColor);
              const fg = lum(getComputedStyle(el.querySelector('button')).color);
              return (Math.max(bg, fg) + .05) / (Math.min(bg, fg) + .05);
            }
            """);
        Assert.True(contrast >= 4.5);
        output.WriteLine($"ADOPCION contraste_cierre={contrast:F2}");
        foreach (var (width, height) in new[] { (1366, 768), (1920, 1080), (768, 1024), (390, 844), (320, 768) })
        {
            await page.SetViewportSizeAsync(width, height);
            if (width is 1366 or 390) await CaptureAsync("adopcion-despues-" + width);
            await MeasureAsync(1);
            await Expect(submit).ToBeInViewportAsync();
            foreach (var label in new[] { "Precio minorista por unidad base (S/)", "Precio mayorista por unidad base (S/, opcional)", "Código de barras (opcional)" })
                await Expect(form.GetByLabel(label, new() { Exact = true })).ToBeVisibleAsync();
        }
        await submit.FocusAsync();
        await page.Keyboard.PressAsync("Tab");
        await Expect(dialog.GetByRole(AriaRole.Button, new() { Name = "Cancelar", Exact = true })).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Tab");
        await Expect(dialog.GetByRole(AriaRole.Button, new() { Name = "Cerrar Añadir producto a mi botica", Exact = true })).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Cerrar Añadir producto a mi botica", Exact = true }).ClickAsync();
        await Expect(Button(page, "Añadir Referencia RFA a mi botica")).ToBeFocusedAsync();
        await AdoptionFormAsync(page);
        var retail = form.GetByLabel("Precio minorista por unidad base (S/)", new() { Exact = true });
        await retail.FillAsync("1.2345");
        await Expect(submit).ToBeDisabledAsync();
        await Expect(form.GetByText("Usa un importe no negativo con hasta dos decimales.")).ToBeVisibleAsync();
        await retail.FillAsync("6,5");
        var endpoint = $"/api/tenants/{owner.TenantId:D}/products/from-global";
        var response = await ResponseAsync(page, endpoint, submit.ClickAsync);
        Assert.Equal(201, response.Status);
        Assert.True(Guid.TryParse(response.Request.Headers["idempotency-key"], out _));
        var receipt = (await response.JsonAsync())!.Value;
        Assert.Equal(6.50m, receipt.GetProperty("retailPrice").GetDecimal());
        Assert.Matches("^MP-[a-f0-9]{32}$", receipt.GetProperty("internalCode").GetString()!);
        await Expect(Button(page, "Producto guardado")).ToBeDisabledAsync();
    }

    private async Task RunBlueStudioAsync(PostgreSqlFixture database, string build)
    {
        var (owner, _, secondTenant) = await SeedAsync(database);
        await using var services = IdentityAccessTestSetup.CreateServices(database, TimeProvider.System);
        await using (var membershipScope = services.CreateAsyncScope())
            await membershipScope.ServiceProvider.GetRequiredService<CreateMembershipHandler>()
                .HandleAsync(new(secondTenant.TenantId, owner.UserId, TenantRole.Owner, secondTenant.ActorId), Token);
        var admin = User.Create("blue-admin", "blue-admin@example.test", "Administración de prueba", DateTimeOffset.UtcNow, true);
        await using (var seed = database.CreateContext())
        {
            seed.Users.Add(admin);
            await seed.SaveChangesAsync(Token);
        }
        await using var host = new BrowserHost();
        await host.StartAsync(database, build, Token, access: true, platformAdministrator: admin.Id);
        var writes = 0;
        async Task<IPage> NewScreenAsync(IBrowserContext browser)
        {
            var page = await browser.NewPageAsync();
            await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
            page.Request += (_, request) =>
            {
                var path = new Uri(request.Url).AbsolutePath;
                if (request.Method != "GET" && (path.StartsWith("/api/", StringComparison.Ordinal) || path.StartsWith("/platform/", StringComparison.Ordinal)))
                    Interlocked.Increment(ref writes);
            };
            return page;
        }
        var evidence = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        async Task CaptureAsync(IPage page, string name)
        {
            if (!string.IsNullOrWhiteSpace(evidence))
                await page.ScreenshotAsync(new() { Path = Path.Combine(evidence, name + ".png"), Animations = ScreenshotAnimations.Disabled });
        }
        async Task OpenAsync(IPage page, string path, string? origin = null)
        {
            await GoToAsync(page, (origin ?? host.Origin) + path);
            var heading = page.GetByRole(AriaRole.Heading, new() { Level = 1 });
            await Expect(heading.First).ToBeVisibleAsync();
            Assert.Equal(path.Split('?')[0], new Uri(page.Url).AbsolutePath);
            await Expect(heading).ToHaveCountAsync(1);
            Assert.NotEqual("Ingresa a MediPOS", (await heading.InnerTextAsync()).Trim());
            Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
            output.WriteLine("BLUE_SCREEN " + path + " " + (await heading.InnerTextAsync()).Trim());
        }
        async Task CheckTaskAsync(IPage page, string trigger, string title, string action, string? capture = null)
        {
            await Button(page, trigger).ClickAsync();
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = title, Exact = true });
            await Expect(dialog.Locator("footer").GetByRole(AriaRole.Button, new() { Name = action, Exact = true })).ToBeInViewportAsync();
            var metrics = await dialog.Locator(".task-dialog-body").EvaluateAsync<int[]>("el => [el.scrollHeight - el.clientHeight, el.scrollWidth - el.clientWidth]");
            Assert.True(metrics[1] <= 1);
            output.WriteLine($"BLUE_DIALOG {page.ViewportSize!.Width} {title} desplazamiento={metrics[0]}");
            if (capture is not null) await CaptureAsync(page, capture);
            await page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeVisibleAsync();
            await dialog.GetByRole(AriaRole.Button, new() { Name = $"Cerrar {title}", Exact = true }).ClickAsync();
            await Expect(Button(page, trigger)).ToBeFocusedAsync();
        }

        await using var platform = await host.NewBrowserContextAsync();
        var administration = await NewScreenAsync(platform);
        await GoToAsync(administration, host.Origin + "/");
        await host.SignInPageAsync(administration, admin.Id);
        foreach (var path in new[] { "?area=home", "?area=owners", "?area=licenses", "?area=catalog" })
            await OpenAsync(administration, "/plataforma" + path);
        await administration.SetViewportSizeAsync(1920, 1080);
        await OpenAsync(administration, "/plataforma?area=businesses");
        await Button(administration, "Nueva botica").ClickAsync();
        var newTenant = administration.GetByRole(AriaRole.Dialog, new() { Name = "Nueva botica" });
        await Expect(newTenant.GetByRole(AriaRole.Combobox, new() { Name = "Máximo de sucursales" })).ToBeVisibleAsync();
        var createTenant = Button(administration, "Crear botica y asignación pendiente");
        await Expect(createTenant).ToBeInViewportAsync();
        await createTenant.ClickAsync();
        await Expect(newTenant.GetByText("Escribe el nombre de la botica.")).ToBeVisibleAsync();
        await Expect(newTenant.GetByLabel("Nombre comercial")).ToBeFocusedAsync();
        await CaptureAsync(administration, "blue-plataforma-escritorio");
        await newTenant.GetByRole(AriaRole.Button, new() { NameRegex = new("^Cerrar ") }).ClickAsync();
        await OpenAsync(administration, "/plataforma?area=catalog&tab=categories");
        await CheckTaskAsync(administration, "Nueva categoría", "Crear categoría global", "Crear categoría");

        await using var ownerContext = await host.NewBrowserContextAsync();
        var commercial = await NewScreenAsync(ownerContext);
        await SignInPersonalOwnerAsync(host, database, commercial, owner.UserId);
        var workspace = Workspace(owner);
        await OpenAsync(commercial, "/seleccionar-botica");
        await OpenAsync(commercial, $"/boticas/{owner.TenantId:D}/sucursales");
        foreach (var path in new[] { "", "/configuracion", "/empleados", "/productos", "/categorias", "/compras", "/inventario",
            "/ventas", "/caja", "/transferencias", "/transferencias/sencillo", "/comisiones", "/reportes", "/notificaciones", "/auditoria",
            "/importacion", "/sincronizacion" })
            await OpenAsync(commercial, workspace + path);
        await commercial.SetViewportSizeAsync(1366, 768);
        await OpenAsync(commercial, workspace + "/comisiones");
        await CheckTaskAsync(commercial, "Nueva regla", "Nueva regla de comisión", "Confirmar nueva regla de comisión", "blue-comision-escritorio");
        await OpenAsync(commercial, workspace + "/caja");
        await CheckTaskAsync(commercial, "Abrir caja", "Abrir caja en esta sucursal", "Confirmar apertura");
        await OpenAsync(commercial, workspace + "/configuracion");
        await CheckTaskAsync(commercial, "Añadir RUC", "Registrar datos del negocio", "Guardar datos fiscales");
        await OpenAsync(commercial, workspace + "/transferencias");
        await Button(commercial, "Nueva transferencia").ClickAsync();
        await Expect(Button(commercial, "Enviar solicitud de mercadería")).ToBeVisibleAsync();
        await CaptureAsync(commercial, "blue-transferencia-escritorio");
        await commercial.SetViewportSizeAsync(768, 1024);
        await OpenAsync(commercial, workspace + "/inventario");
        await CaptureAsync(commercial, "blue-inventario-tablet");
        await OpenAsync(commercial, workspace + "/compras");
        await Button(commercial, "Nueva recepción").ClickAsync();
        await Button(commercial, "Nuevo proveedor").ClickAsync();
        var supplier = commercial.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo proveedor" });
        await Expect(supplier).ToBeVisibleAsync();
        await supplier.GetByLabel("RUC del proveedor (opcional)", new() { Exact = true }).FillAsync("123");
        await Expect(supplier.GetByText("Ingresa los 11 dígitos del RUC.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(supplier.Locator("footer").GetByRole(AriaRole.Button, new() { Name = "Crear proveedor una vez" })).ToBeInViewportAsync();
        await CaptureAsync(commercial, "blue-proveedor-tablet");
        await commercial.SetViewportSizeAsync(390, 844);
        await OpenAsync(commercial, workspace + "/empleados");
        await Button(commercial, "Añadir empleado").ClickAsync();
        var employee = commercial.GetByRole(AriaRole.Dialog, new() { Name = "Añadir empleado" });
        await Expect(employee.GetByLabel("Hora de inicio", new() { Exact = true })).ToHaveAttributeAsync("type", "time");
        await Expect(employee.GetByRole(AriaRole.Button, new() { Name = "Añadir empleado", Exact = true })).ToBeInViewportAsync();
        Assert.True(await employee.EvaluateAsync<bool>("el => el.scrollWidth <= el.clientWidth"));
        await employee.GetByLabel("Hora de inicio", new() { Exact = true }).ScrollIntoViewIfNeededAsync();
        await CaptureAsync(commercial, "blue-personal-movil");

        // Role checks use a separate ephemeral host so the navigation sweep does not
        // consume the workers’ shared loopback authentication quota.
        await using var rolesHost = new BrowserHost();
        await rolesHost.StartAsync(database, build, Token, access: true);
        foreach (var role in new[] { TenantRole.Cashier, TenantRole.Pharmacist })
        {
            await using var scope = services.CreateAsyncScope();
            var worker = await IdentityAccessTestSetup.CreateAsync(scope.ServiceProvider, role, DateTimeOffset.UtcNow);
            await scope.ServiceProvider.GetRequiredService<SetMembershipBranchesHandler>()
                .HandleAsync(new(worker.TenantId, worker.MembershipId, [worker.BranchId], worker.ActorId), Token);
            var hours = Enum.GetValues<DayOfWeek>().Select(day => new WorkWindow(day, TimeOnly.MinValue, new(23, 59, 59))).ToArray();
            await scope.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(new(worker.TenantId, worker.MembershipId, hours, worker.ActorId), Token);
            await using var workerContext = await rolesHost.NewBrowserContextAsync();
            var operational = await NewScreenAsync(workerContext);
            await SignInPersonalOwnerAsync(rolesHost, database, operational, worker.UserId);
            await OpenAsync(operational, Workspace(worker) + (role == TenantRole.Cashier ? "/ventas" : "/inventario"), rolesHost.Origin);
        }
        Assert.Equal(0, writes);
    }
}
