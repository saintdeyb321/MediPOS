using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private async Task RunStructureAsync(BrowserHost host, PostgreSqlFixture database, IPage ownerPage, Guid tenant, Guid ownerId)
    {
        var api = $"/api/tenants/{tenant:D}";
        await GoToAsync(ownerPage, host.Origin + $"/boticas/{tenant:D}/configuracion");
        var start = Button(ownerPage, "Crear sucursal y comenzar");
        await Expect(start).ToBeDisabledAsync();
        await ownerPage.GetByLabel("Razón social", new() { Exact = true }).FillAsync("Entidad sintética RFA");
        await ownerPage.GetByLabel("RUC", new() { Exact = true }).FillAsync("123");
        await ownerPage.GetByLabel("Nombre de la sucursal", new() { Exact = true }).FillAsync("Principal RFA");
        await Expect(start).ToBeDisabledAsync();
        await Expect(ownerPage.GetByText("Ingresa los 11 dígitos del RUC.", new() { Exact = true })).ToBeVisibleAsync();
        await ownerPage.GetByLabel("RUC", new() { Exact = true }).FillAsync("20123456786");
        var branchResponse = await ResponseAsync(ownerPage, api + "/branches", start.ClickAsync);
        Assert.Equal(201, branchResponse.Status);
        var first = (await branchResponse.JsonAsync())!.Value.GetProperty("id").GetGuid();
        var workspace = $"/boticas/{tenant:D}/sucursales/{first:D}";
        await Expect(ownerPage).ToHaveURLAsync(host.Origin + workspace);
        await GoToAsync(ownerPage, host.Origin + workspace + "/configuracion");
        await ownerPage.GetByRole(AriaRole.Tab, new() { Name = "Sucursales", Exact = true }).ClickAsync();
        await Button(ownerPage, "Añadir sucursal").ClickAsync();
        var dialog = ownerPage.GetByRole(AriaRole.Dialog, new() { Name = "Crear sucursal", Exact = true });
        await dialog.GetByLabel("Nombre de la sucursal", new() { Exact = true }).FillAsync("Secundaria RFA");
        var secondResponse = await ResponseAsync(ownerPage, api + "/branches", dialog.GetByRole(AriaRole.Button, new() { Name = "Crear sucursal", Exact = true }).ClickAsync);
        Assert.Equal(201, secondResponse.Status);
        var second = (await secondResponse.JsonAsync())!.Value.GetProperty("id").GetGuid();
        await Button(ownerPage, "Añadir sucursal").ClickAsync();
        var capacity = ownerPage.GetByRole(AriaRole.Dialog, new() { Name = "Cupo de sucursales alcanzado", Exact = true });
        await Expect(capacity).ToBeVisibleAsync();
        await capacity.GetByRole(AriaRole.Button, new() { Name = "Cerrar Cupo de sucursales alcanzado" }).ClickAsync();
        Guid legal;
        await using (var verify = database.CreateContext(tenant))
        {
            var entity = Assert.Single(await verify.LegalEntities.ToListAsync(Token));
            legal = entity.Id;
            Assert.Equal("Entidad sintética RFA", entity.LegalName);
            Assert.Equal(2, await verify.Branches.CountAsync(Token));
            Assert.All(await verify.Branches.ToListAsync(Token), row => Assert.Equal(legal, row.LegalEntityId));
        }
        var denied = await FoundationRequestAsync(ownerPage, api + "/branches", "POST", new { legalEntityId = legal, name = "Fuera de cupo" });
        Assert.Equal(409, denied.GetProperty("status").GetInt32());
        await ownerPage.ReloadAsync();
        await Expect(ownerPage.GetByText("Secundaria RFA", new() { Exact = true })).ToBeVisibleAsync();
        await GoToAsync(ownerPage, host.Origin + workspace + "/empleados");
        await DesignateWorkerAsync(ownerPage, api, "worker-rfa@gmail.com", "Cajero", "Simulado", "cashier", "Principal RFA", "00:00", "23:59:59");
        await using var worker = await host.NewBrowserContextAsync();
        var workerPage = await worker.NewPageAsync();
        await GoToAsync(workerPage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(workerPage, "rfa-worker", "worker-rfa@gmail.com", verified: true);
        var employee = (await FoundationReadAsync(workerPage, "/auth/me")).GetProperty("userId").GetGuid();
        await GoToAsync(workerPage, host.Origin + workspace + "/ventas");
        await Expect(workerPage.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta", Exact = true })).ToBeVisibleAsync();
        var allowed = await FoundationReadAsync(workerPage, api + $"/access?branchId={first:D}");
        Assert.True(allowed.GetProperty("isAllowed").GetBoolean());
        var otherBranch = await FoundationReadAsync(workerPage, api + $"/access?branchId={second:D}");
        Assert.False(otherBranch.GetProperty("isAllowed").GetBoolean());
        await FoundationReadAsync(workerPage, api + "/products", 403);
        await FoundationReadAsync(workerPage, "/platform/session", 403);
        await using (var verify = database.CreateContext(tenant))
        {
            var membership = await verify.Memberships.SingleAsync(row => row.UserId == employee, Token);
            Assert.Equal(TenantRole.Cashier, membership.Role);
            Assert.Equal(first, Assert.Single(await verify.MembershipBranches.Where(row => row.MembershipId == membership.Id).ToListAsync(Token)).BranchId);
            Assert.Equal(7, await verify.WorkSchedules.CountAsync(row => row.MembershipId == membership.Id, Token));
            Assert.Equal(1, await verify.Memberships.CountAsync(row => row.UserId == ownerId && row.Role == TenantRole.Owner, Token));
        }
        output.WriteLine("RFA F02 PASS FIRST_SECOND_BRANCH_LICENSE_LIMIT_GMAIL_ROLE_SCOPE_SCHEDULE");
        await RunAdoptionAsync(host, database, ownerPage, workerPage, tenant, first, second);
    }
}
