using System.Globalization;
using System.Text.Json;
using MediPOS.Application.Modules.Branches.CreateBranch;
using MediPOS.Application.Modules.Branches.CreateLegalEntity;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.TenancyLicensing.CreateTenant;
using MediPOS.Application.Modules.TenancyLicensing.RenewLicense;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.TenancyLicensing;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private static readonly string[] DirectoryLicenseStates = ["current", "expired", "expiring", "scheduled", "suspended"];

    private async Task RunLicenseAccessAsync(BrowserHost host, PostgreSqlFixture database, PersonalClock clock)
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var boundary = now.AddSeconds(50);
        clock.Instant = now;
        await using var seed = IdentityAccessTestSetup.CreateServices(database, clock);
        await using var identities = seed.CreateAsyncScope();
        var admin = await IdentityAccessTestSetup.CreateUserAsync(identities.ServiceProvider);
        var owner = await IdentityAccessTestSetup.CreateUserAsync(identities.ServiceProvider);
        async Task<IdentityAccessTestSetup.Setup> AddTenant(string name, LicenseStatus status, DateTimeOffset start, DateTimeOffset end, bool branches = false)
        {
            await using var scope = seed.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var created = await services.WithPlatformActor(admin.Id).GetRequiredService<CreateTenantHandler>()
                .HandleAsync(new(name, start, end, 3, status, admin.Id), Token);
            var member = await services.GetRequiredService<CreateMembershipHandler>()
                .HandleAsync(new(created.TenantId, owner.Id, TenantRole.Owner, admin.Id), Token);
            var branchId = Guid.Empty;
            if (branches)
            {
                var legal = await services.GetRequiredService<CreateLegalEntityHandler>()
                    .HandleAsync(new(created.TenantId, name + " SAC", "123", admin.Id), Token);
                var branch = await services.GetRequiredService<CreateBranchHandler>()
                    .HandleAsync(new(created.TenantId, legal.Id, "Principal", admin.Id), Token);
                await services.GetRequiredService<CreateBranchHandler>()
                    .HandleAsync(new(created.TenantId, legal.Id, "Segunda sede", admin.Id), Token);
                branchId = branch.Id;
            }
            return new(created.TenantId, branchId, owner.Id, member.Id, created.LicenseId, admin.Id);
        }

        var trial = await AddTenant("Botica Trial sintética", LicenseStatus.Trial, now.AddDays(-1), boundary, branches: true);
        await using var browser = await host.NewBrowserContextAsync();
        var page = await browser.NewPageAsync();
        await page.Clock.InstallAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.Id);
        async Task<JsonElement[]> DirectoryAsync() => (await FoundationReadAsync(page, "/api/me/tenants?limit=100"))
            .GetProperty("items").EnumerateArray().ToArray();
        var initial = Assert.Single(await DirectoryAsync());
        Assert.Equal("expiring", initial.GetProperty("license").GetProperty("state").GetString());
        Assert.Equal(1, initial.GetProperty("license").GetProperty("daysUntilExpiry").GetInt32());
        var route = host.Origin + Workspace(trial) + "/caja";
        var select = host.Origin + "/seleccionar-botica";
        var denied = page.GetByRole(AriaRole.Dialog, new() { Name = "Tu licencia ha vencido", Exact = true });
        await GoToAsync(page, select + "?elegir=1");
        await Expect(page.GetByText("Vence en 1 día", new() { Exact = true })).ToBeVisibleAsync();
        await GoToAsync(page, route);
        var open = Button(page, "Abrir caja");
        await Expect(open).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Tu licencia vence en 1 día" })).ToBeVisibleAsync();

        clock.Instant = boundary;
        await page.Clock.FastForwardAsync(51_000);
        await Expect(denied).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(open).ToHaveCountAsync(0);
        await Expect(denied.GetByText("Botica Trial sintética", new() { Exact = true })).ToBeVisibleAsync();
        Assert.Equal(boundary, DateTimeOffset.Parse((await denied.Locator("time").GetAttributeAsync("datetime"))!, CultureInfo.InvariantCulture));
        Assert.Equal("expired", Assert.Single(await DirectoryAsync()).GetProperty("license").GetProperty("state").GetString());
        var blockedWrite = await page.EvaluateAsync<int>("""
            async path => {
                const {requestToken} = await (await fetch('/auth/csrf')).json();
                const response = await fetch(path, { method: 'POST', headers: {'Content-Type': 'application/json', 'X-CSRF-TOKEN': requestToken},
                    body: JSON.stringify({openingAmount: 12}) });
                return response.status;
            }
            """, BranchApi(trial) + "/cash-sessions");
        Assert.Equal(403, blockedWrite);
        await using (var check = database.CreateContext(trial.TenantId))
            Assert.Empty(check.CashSessions);

        await page.ReloadAsync();
        await Expect(denied).ToBeVisibleAsync();
        await GoToAsync(page, select);
        await Expect(denied).ToBeVisibleAsync();
        await Expect(page).ToHaveURLAsync(select);
        await Expect(denied.GetByRole(AriaRole.Link, new() { Name = "Cambiar botica" })).ToBeVisibleAsync();
        await Expect(denied.GetByRole(AriaRole.Button, new() { Name = "Cerrar sesión" })).ToBeVisibleAsync();
        await page.GoBackAsync();
        await Expect(denied).ToBeVisibleAsync();
        await GoToAsync(page, host.Origin + $"/boticas/{trial.TenantId:D}/sucursales?elegir=1");
        await Expect(denied).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Principal", Exact = false })).ToHaveCountAsync(0);
        output.WriteLine("LICENSE EXACT TRIAL ACTIVE SESSION RELOAD HISTORY BRANCH POST 403 PASS");

        var active = await AddTenant("Botica Vigente sintética", LicenseStatus.Active, now.AddDays(-2), now.AddDays(30), branches: true);
        await AddTenant("Botica Próxima sintética", LicenseStatus.Active, now.AddDays(-2), boundary.AddDays(7));
        await AddTenant("Botica Suspendida sintética", LicenseStatus.Suspended, now.AddDays(-2), now.AddDays(30));
        await AddTenant("Botica Futura sintética", LicenseStatus.Active, now.AddDays(1), now.AddDays(30));
        await using (var other = seed.CreateAsyncScope()) await IdentityAccessTestSetup.CreateAsync(other.ServiceProvider, TenantRole.Owner, boundary);
        await GoToAsync(page, select + "?elegir=1");
        var items = await DirectoryAsync();
        Assert.Equal(5, items.Length);
        Assert.Equal(DirectoryLicenseStates,
            items.Select(row => row.GetProperty("license").GetProperty("state").GetString()).Order());
        await Expect(page.GetByText("Vence en 7 días", new() { Exact = true })).ToBeVisibleAsync();
        await Button(page, "Ver restricción de Botica Suspendida sintética").ClickAsync();
        var suspended = page.GetByRole(AriaRole.Dialog, new() { Name = "Licencia suspendida" });
        await Expect(suspended).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await Expect(suspended).ToBeVisibleAsync();
        await suspended.GetByRole(AriaRole.Button, new() { Name = "Cerrar Licencia suspendida" }).ClickAsync();
        await Expect(suspended).ToHaveCountAsync(0);
        await Button(page, "Ver restricción de Botica Futura sintética").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Dialog, new() { Name = "Licencia aún no iniciada" })).ToBeVisibleAsync();
        await Button(page, "Cerrar Licencia aún no iniciada").ClickAsync();
        await page.GetByRole(AriaRole.Link, new() { NameRegex = new("^Entrar a Botica Vigente") }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Mis sucursales" })).ToBeVisibleAsync();
        Assert.Contains(active.TenantId.ToString("D"), page.Url, StringComparison.Ordinal);
        output.WriteLine("LICENSE SCOPED DIRECTORY MIXED STATES OTHER TENANT PASS");

        await GoToAsync(page, route);
        await Expect(denied).ToBeVisibleAsync();
        var screenshot = Environment.GetEnvironmentVariable("MEDIPOS_LICENSE_SCREENSHOT");
        if (screenshot is not null)
        {
            await page.SetViewportSizeAsync(390, 844);
            await page.ScreenshotAsync(new() { Path = screenshot, Animations = ScreenshotAnimations.Disabled });
        }
        await browser.SetOfflineAsync(true);
        await page.Clock.FastForwardAsync(61_000);
        await Expect(open).ToHaveCountAsync(0);
        var accessUrl = host.Origin + $"/api/tenants/{trial.TenantId:D}/access?branchId={trial.BranchId:D}";
        var reconnected = page.WaitForResponseAsync(response => response.Url == accessUrl && response.Status == 200);
        await browser.SetOfflineAsync(false);
        await reconnected;
        await Expect(denied).ToBeVisibleAsync();
        await using (var scope = seed.CreateAsyncScope())
            await scope.ServiceProvider.WithPlatformActor(admin.Id).GetRequiredService<RenewLicenseHandler>()
                .HandleAsync(new(trial.TenantId, trial.LicenseId, now.AddDays(30), admin.Id), Token);
        var afterRenewal = page.WaitForResponseAsync(response => response.Url == accessUrl && response.Status == 200);
        await page.Clock.RunForAsync(61_000);
        var renewed = (await (await afterRenewal).JsonAsync())!.Value;
        Assert.True(renewed.GetProperty("isAllowed").GetBoolean());
        await Expect(open).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await Expect(denied).ToHaveCountAsync(0);
        await Expect(page).ToHaveURLAsync(route);
        output.WriteLine("LICENSE RECONNECT AND AUTOMATIC RENEWAL SAME SESSION PASS");
    }
}
