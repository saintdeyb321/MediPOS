using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunOwnerBlockAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup destination, IdentityAccessTestSetup.Setup foreign, PersonalClock clock)
    {
        await using var context = await host.NewBrowserContextAsync();
        await using var stranger = await host.NewBrowserContextAsync();
        var page = await context.NewPageAsync();
        var otherPage = await stranger.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        await SignInPersonalOwnerAsync(host, database, otherPage, foreign.UserId);
        var origin = host.Origin + Workspace(owner);
        var target = host.Origin + Workspace(destination);
        var api = $"/api/tenants/{owner.TenantId:D}";
        var outsideApi = $"/api/tenants/{foreign.TenantId:D}";
        var me = await FoundationReadAsync(page, "/auth/me");
        Assert.False(string.IsNullOrWhiteSpace(me.GetProperty("displayName").GetString()));
        Assert.Contains(await context.CookiesAsync(), cookie => cookie.Name.Contains("Session", StringComparison.OrdinalIgnoreCase) && cookie.Expires > 0);

        await GoToAsync(page, origin + "/configuracion");
        var nav = page.GetByRole(AriaRole.Navigation, new() { Name = "Navegación principal" });
        var selector = page.GetByRole(AriaRole.Combobox, new() { Name = "Cambiar sucursal" });
        await Expect(nav).ToBeVisibleAsync();
        await Expect(selector.Locator("option")).ToHaveCountAsync(2);
        var shell = await nav.ElementHandleAsync();
        Assert.NotNull(shell);
        var documents = 0;
        page.Request += (_, request) => { if (request.ResourceType == "document") Interlocked.Increment(ref documents); };
        await selector.SelectOptionAsync(destination.BranchId.ToString("D"));
        await page.WaitForURLAsync(target + "/configuracion");
        await Expect(selector).ToHaveValueAsync(destination.BranchId.ToString("D"));
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Configuración" })).ToBeVisibleAsync();
        Assert.True(await nav.EvaluateAsync<bool>("(current, original) => current === original", shell));
        await page.GoBackAsync();
        await Expect(selector).ToHaveValueAsync(owner.BranchId.ToString("D"));
        await page.GoForwardAsync();
        await Expect(selector).ToHaveValueAsync(destination.BranchId.ToString("D"));
        Assert.Equal(0, documents);
        await page.GetByRole(AriaRole.Tab, new() { Name = "Sucursales" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Tab, new() { Name = "Sucursales" })).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(page.GetByText("Destino B02", new() { Exact = true }).Last).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Tab, new() { Name = "Licencia" }).ClickAsync();
        await Expect(page.GetByText("Hasta 3 sucursales", new() { Exact = true })).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Tab, new() { Name = "Datos fiscales" }).ClickAsync();
        await Expect(page.GetByText("Botica SAC", new() { Exact = true })).ToBeVisibleAsync();
        await Button(page, "Corregir datos fiscales").ClickAsync();
        var fiscal = page.GetByRole(AriaRole.Dialog, new() { Name = "Corregir datos fiscales" });
        await fiscal.GetByLabel("Razón social", new() { Exact = true }).FillAsync("Botica corregida sintética");
        await fiscal.GetByLabel("RUC", new() { Exact = true }).FillAsync("20123456786");
        await fiscal.GetByRole(AriaRole.Button, new() { Name = "Guardar corrección" }).ClickAsync();
        await Expect(page.GetByText("Botica corregida sintética", new() { Exact = true })).ToBeVisibleAsync();
        var fiscalRows = await FoundationReadAsync(page, api + "/legal-entities");
        Assert.Equal("20123456786", Assert.Single(fiscalRows.EnumerateArray()).GetProperty("ruc").GetString());
        var badRuc = await FoundationRequestAsync(page, api + "/legal-entities", "POST", new { legalName = "RUC inválido", ruc = "20123456789" });
        Assert.Equal("legal_entity.invalid_ruc", badRuc.GetProperty("body").GetProperty("code").GetString());
        await GoToAsync(page, target + "/auditoria");
        await page.WaitForURLAsync("**/reportes?seccion=actividad");
        await Expect(page.GetByRole(AriaRole.Tab, new() { Name = "Historial de actividad" })).ToHaveAttributeAsync("aria-selected", "true");
        output.WriteLine("OWNER1 SHELL FISCAL REPORTES PASS");

        await GoToAsync(page, origin + "/categorias");
        await Button(page, "Nueva categoría").ClickAsync();
        var categoryDialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Nueva categoría" });
        await categoryDialog.GetByLabel("Nombre", new() { Exact = true }).FillAsync("Bebidas privadas");
        var created = await ResponseAsync(page, api + "/categories", Button(page, "Guardar categoría").ClickAsync);
        Assert.Equal(201, created.Status);
        var category = (await created.JsonAsync())!.Value.GetProperty("id").GetGuid();
        await Expect(categoryDialog).ToBeHiddenAsync();
        var second = await FoundationRequestAsync(page, api + "/categories", "POST", new { name = "Accesorios privados" });
        Assert.Equal(201, second.GetProperty("status").GetInt32());
        var secondCategory = second.GetProperty("body").GetProperty("id").GetGuid();
        await CreateOwnerProductAsync(page, api, category, "Bebida sintética", "O1-BEB", 201);
        await CreateOwnerProductAsync(page, api, secondCategory, "Accesorio sintético", "O1-ACC", 201);
        await CreateOwnerProductAsync(otherPage, outsideApi, category, "Referencia cruzada", "O1-X", 404);
        var outsideRows = await FoundationReadAsync(otherPage, outsideApi + "/categories");
        Assert.DoesNotContain(outsideRows.EnumerateArray(), row => row.GetProperty("id").GetGuid() == category);
        await Button(page, "Editar Bebidas privadas").ClickAsync();
        var edit = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar categoría" });
        await edit.GetByLabel("Nombre", new() { Exact = true }).FillAsync("Bebidas de la botica");
        await Button(page, "Guardar categoría").ClickAsync();
        await Expect(edit).ToBeHiddenAsync();
        var categoryLink = page.GetByRole(AriaRole.Link, new() { Name = "Bebidas de la botica", Exact = true });
        var listing = await page.RunAndWaitForResponseAsync(() => categoryLink.ClickAsync(),
            response => response.Url.Contains(api + "/products?", StringComparison.Ordinal) &&
                response.Url.Contains("categoryId=" + category.ToString("D"), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(200, listing.Status);
        Assert.Contains("offset=0", listing.Url, StringComparison.Ordinal);
        await page.WaitForURLAsync("**/productos?categoria=" + category.ToString("D"));
        await Expect(Button(page, "Ver Bebida sintética")).ToBeVisibleAsync();
        await Expect(Button(page, "Ver Accesorio sintético")).ToHaveCountAsync(0);
        var operational = await FoundationReadAsync(page, BranchApi(owner) + "/operational-categories");
        Assert.Contains(operational.EnumerateArray(), row => row.GetProperty("id").GetGuid() == category);
        output.WriteLine("OWNER1 CATEGORIAS PRODUCTOS AISLAMIENTO PASS");

        await GoToAsync(page, origin + "/empleados");
        var directory = page.GetByRole(AriaRole.Region, new() { Name = "Directorio del personal" }).GetByRole(AriaRole.Table);
        await Expect(directory).ToBeVisibleAsync();
        await Expect(directory.GetByText("Acceso administrativo").First).ToBeVisibleAsync();
        const string firstEmail = "owner-one-original@gmail.com";
        const string correctedEmail = "owner-one-corrected@gmail.com";
        var local = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5));
        var start = new DateTimeOffset(local.Date.AddHours(local.Hour).AddMinutes(local.Minute + 2), local.Offset);
        var end = start.AddHours(2);
        clock.Instant = start.AddMinutes(-1).ToUniversalTime();
        var pending = await DesignateWorkerAsync(page, api, firstEmail, "Operador", "De prueba", "cashier", "Centro", ClockTime(start), ClockTime(end), start.Date != end.Date);
        var pendingId = pending.GetProperty("id").GetGuid();
        var row = directory.GetByRole(AriaRole.Row).Filter(new() { HasText = firstEmail });
        await Expect(row.GetByText("Pendiente de primer ingreso")).ToBeVisibleAsync();
        if (Environment.GetEnvironmentVariable("MEDIPOS_E2E_OWNER1_SCREENSHOT") is { Length: > 0 } screenshot)
            await page.ScreenshotAsync(new() { Path = screenshot, Animations = ScreenshotAnimations.Disabled });
        await row.Locator("summary").ClickAsync();
        await row.GetByRole(AriaRole.Button, new() { Name = "Editar invitación" }).ClickAsync();
        var invite = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar invitación" });
        await invite.GetByRole(AriaRole.Textbox, new() { Name = "Gmail del integrante", Exact = true }).FillAsync(correctedEmail);
        var replacementPath = api + "/employee-gmail-designations/" + pendingId.ToString("D");
        var edited = await page.RunAndWaitForResponseAsync(() => Button(page, "Guardar invitación").ClickAsync(),
            response => response.Request.Method == "PUT" && new Uri(response.Url).AbsolutePath == replacementPath);
        Assert.Equal(200, edited.Status);
        var corrected = (await edited.JsonAsync())!.Value;
        Assert.Equal(pendingId, corrected.GetProperty("replacesId").GetGuid());
        await Expect(directory.GetByText(correctedEmail)).ToBeVisibleAsync();
        await Expect(directory.GetByText(firstEmail)).ToHaveCountAsync(0);
        Assert.Equal("revoked", (await FoundationReadAsync(page, api + "/employee-gmail-designations?designationId=" + pendingId)).EnumerateArray().Single().GetProperty("status").GetString());
        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar personal" }).FillAsync("De prueba");
        await Expect(directory.GetByText(correctedEmail)).ToBeVisibleAsync();
        await Expect(directory.GetByText("Acceso administrativo")).ToHaveCountAsync(0);
        var correctedRow = directory.GetByRole(AriaRole.Row).Filter(new() { HasText = correctedEmail });
        await correctedRow.Locator("summary").ClickAsync();
        await correctedRow.GetByRole(AriaRole.Button, new() { Name = "Cancelar invitación" }).ClickAsync();
        await Button(page, "Confirmar cancelación").ClickAsync();
        await Expect(page.GetByText("Designación revocada.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(directory.GetByText(correctedEmail)).ToHaveCountAsync(0);
        await FoundationReadAsync(otherPage, api + "/personnel", 403);

        await page.GetByRole(AriaRole.Searchbox, new() { Name = "Buscar personal" }).FillAsync("");
        const string employeeEmail = "owner-one-shift@gmail.com";
        await DesignateWorkerAsync(page, api, employeeEmail, "Cajero", "De turno", "cashier", "Centro", ClockTime(start), ClockTime(end), start.Date != end.Date);
        await using var worker = await host.NewBrowserContextAsync();
        var employeePage = await worker.NewPageAsync();
        await GoToAsync(employeePage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(employeePage, "owner-one-shift", employeeEmail, verified: true);
        await GoToAsync(employeePage, origin + "/ventas");
        await Expect(employeePage.GetByRole(AriaRole.Heading, new() { Name = "Estás fuera de tu horario" })).ToBeVisibleAsync();
        await Expect(employeePage.GetByText("Próximo ingreso")).ToBeVisibleAsync();
        clock.Instant = start.ToUniversalTime().AddSeconds(1);
        await worker.SetOfflineAsync(true);
        await worker.SetOfflineAsync(false);
        await Expect(employeePage.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta", Exact = true })).ToBeVisibleAsync();
        var activeWorker = await FoundationReadAsync(employeePage, api + $"/access?branchId={owner.BranchId:D}");
        var workerMembership = activeWorker.GetProperty("context").GetProperty("membershipId").GetGuid();
        await FoundationReadAsync(employeePage, api + "/personnel", 403);
        var denied = await FoundationReadAsync(employeePage, api + $"/access?branchId={destination.BranchId:D}");
        Assert.False(denied.GetProperty("isAllowed").GetBoolean());
        await page.ReloadAsync();
        await Button(page, "Ver Cajero De turno").ClickAsync();
        await Button(page, "Estado").ClickAsync();
        await Button(page, "Retirar del directorio").ClickAsync();
        var archive = page.GetByRole(AriaRole.Dialog, new() { Name = "Retirar del directorio" });
        await archive.GetByRole(AriaRole.Button, new() { Name = "Retirar del directorio", Exact = true }).ClickAsync();
        await Expect(archive).ToBeHiddenAsync();
        await Expect(directory.GetByText(employeeEmail)).ToHaveCountAsync(0);
        await FoundationReadAsync(employeePage, api + $"/access?branchId={owner.BranchId:D}", 401);
        var historicalWorker = Assert.Single((await FoundationReadAsync(page, api + $"/employees?membershipId={workerMembership:D}")).EnumerateArray());
        Assert.False(historicalWorker.GetProperty("isActive").GetBoolean());
        Assert.True(historicalWorker.TryGetProperty("archivedAt", out var archivedAt) && archivedAt.TryGetDateTimeOffset(out _));
        output.WriteLine("OWNER1 PERSONAL REVOCACION HORARIO ARCHIVO PASS");
    }

    private static async Task CreateOwnerProductAsync(IPage page, string api, Guid categoryId, string name, string internalCode, int expected)
    {
        var response = await FoundationRequestAsync(page, api + "/products/local", "POST",
            new { internalCode, productType = "retail", name, categoryId, brandOrLaboratory = "Marca sintética", retailPrice = 5m, isActive = true });
        Assert.Equal(expected, response.GetProperty("status").GetInt32());
    }
}
