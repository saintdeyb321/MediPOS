using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.SetMembershipBranches;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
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
        async Task OpenAsync(IPage page, string path)
        {
            await GoToAsync(page, host.Origin + path);
            var heading = page.GetByRole(AriaRole.Heading, new() { Level = 1 });
            await Expect(heading.First).ToBeVisibleAsync();
            Assert.Equal(path.Split('?')[0], new Uri(page.Url).AbsolutePath);
            await Expect(heading).ToHaveCountAsync(1);
            Assert.NotEqual("Ingresa a MediPOS", (await heading.InnerTextAsync()).Trim());
            Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth"));
            output.WriteLine("BLUE_SCREEN " + path + " " + (await heading.InnerTextAsync()).Trim());
        }

        await using var platform = await host.NewBrowserContextAsync();
        var administration = await NewScreenAsync(platform);
        await GoToAsync(administration, host.Origin + "/");
        await host.SignInPageAsync(administration, admin.Id);
        foreach (var path in new[] { "?area=home", "?area=businesses", "?area=owners", "?area=licenses", "?area=catalog", "?area=catalog&tab=categories", "?area=account" })
            await OpenAsync(administration, "/plataforma" + path);
        await administration.SetViewportSizeAsync(1440, 960);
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
        await commercial.SetViewportSizeAsync(768, 900);
        await OpenAsync(commercial, workspace + "/inventario");
        await CaptureAsync(commercial, "blue-inventario-tablet");
        await OpenAsync(commercial, workspace + "/compras");
        await Button(commercial, "Nueva recepción").ClickAsync();
        await Button(commercial, "Nuevo proveedor").ClickAsync();
        var supplier = commercial.GetByRole(AriaRole.Dialog, new() { Name = "Nuevo proveedor" });
        await Expect(supplier).ToBeVisibleAsync();
        await supplier.GetByLabel("RUC del proveedor (opcional)", new() { Exact = true }).FillAsync("123");
        await Expect(supplier.GetByText("Ingresa los 11 dígitos del RUC.", new() { Exact = true })).ToBeVisibleAsync();
        await commercial.SetViewportSizeAsync(320, 700);
        await OpenAsync(commercial, workspace + "/empleados");
        await Button(commercial, "Añadir empleado").ClickAsync();
        var employee = commercial.GetByRole(AriaRole.Dialog, new() { Name = "Añadir empleado" });
        await Expect(employee.GetByLabel("Hora de inicio", new() { Exact = true })).ToHaveAttributeAsync("type", "time");
        await Expect(employee.GetByRole(AriaRole.Button, new() { Name = "Añadir empleado", Exact = true })).ToBeInViewportAsync();
        Assert.True(await employee.EvaluateAsync<bool>("el => el.scrollWidth <= el.clientWidth"));
        await employee.GetByLabel("Hora de inicio", new() { Exact = true }).ScrollIntoViewIfNeededAsync();
        await CaptureAsync(commercial, "blue-personal-movil");

        foreach (var role in new[] { TenantRole.Cashier, TenantRole.Pharmacist })
        {
            await using var scope = services.CreateAsyncScope();
            var worker = await IdentityAccessTestSetup.CreateAsync(scope.ServiceProvider, role, DateTimeOffset.UtcNow);
            await scope.ServiceProvider.GetRequiredService<SetMembershipBranchesHandler>()
                .HandleAsync(new(worker.TenantId, worker.MembershipId, [worker.BranchId], worker.ActorId), Token);
            var hours = Enum.GetValues<DayOfWeek>().Select(day => new WorkWindow(day, TimeOnly.MinValue, new(23, 59, 59))).ToArray();
            await scope.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(new(worker.TenantId, worker.MembershipId, hours, worker.ActorId), Token);
            await using var workerContext = await host.NewBrowserContextAsync();
            var operational = await NewScreenAsync(workerContext);
            await SignInPersonalOwnerAsync(host, database, operational, worker.UserId);
            await OpenAsync(operational, Workspace(worker) + (role == TenantRole.Cashier ? "/ventas" : "/inventario"));
        }
        Assert.Equal(0, writes);
    }
}
