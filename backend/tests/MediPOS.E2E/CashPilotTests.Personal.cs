using System.Globalization;
using System.Text.Json;
using MediPOS.Application.Modules.TenancyLicensing.SuspendLicense;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    private sealed class PersonalClock : TimeProvider
    {
        public DateTimeOffset? Instant { get; set; }
        public override DateTimeOffset GetUtcNow() => Instant ?? DateTimeOffset.UtcNow;
    }

    private static async Task RunPersonalAsync(BrowserHost host, PostgreSqlFixture database, IdentityAccessTestSetup.Setup owner,
        IdentityAccessTestSetup.Setup destination, IdentityAccessTestSetup.Setup foreign, PersonalClock clock)
    {
        var api = $"/api/tenants/{owner.TenantId:D}";
        var designations = api + "/employee-gmail-designations";
        var url = host.Origin + Workspace(owner) + "/empleados";
        var localNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5));
        var boundary = new DateTimeOffset(localNow.Date.AddHours(localNow.Hour).AddMinutes(localNow.Minute + 2), localNow.Offset);
        var start = boundary.AddMinutes(-3);
        var end = boundary.AddMinutes(1);
        await using var ownerContext = await host.NewBrowserContextAsync();
        var page = await ownerContext.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, page, owner.UserId);
        await GoToAsync(page, url);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Personal", Exact = true })).ToBeVisibleAsync();
        await Expect(Button(page, "Invitar integrante")).ToHaveCountAsync(0);
        const string cashierEmail = "rfa-personal-cashier@gmail.com";
        const string pharmacistEmail = "rfa-personal-pharmacist@gmail.com";
        var cashier = await DesignateWorkerAsync(page, api, cashierEmail, "Nombre", "Cajero", "cashier", "Centro", ClockTime(start), ClockTime(boundary), start.Date != boundary.Date);
        var pharmacist = await DesignateWorkerAsync(page, api, pharmacistEmail, "Nombre", "Farmacia", "pharmacist", "Centro", ClockTime(start), ClockTime(boundary), start.Date != boundary.Date);
        var cashierId = cashier.GetProperty("id").GetGuid();
        var pharmacistId = pharmacist.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, cashier.GetProperty("expiresAt").ValueKind);
        Assert.Equal("Nombre", cashier.GetProperty("givenNames").GetString());
        Assert.Equal("Cajero", cashier.GetProperty("familyNames").GetString());
        await page.ReloadAsync();
        await Expect(Button(page, "Revocar designación de " + cashierEmail)).ToBeVisibleAsync();
        await using (var before = database.CreateContext(owner.TenantId))
            Assert.Equal(2, await before.Memberships.CountAsync(Token));
        await using (var before = database.CreateConstraintContext())
            Assert.False(await before.Users.AnyAsync(user => user.Email == cashierEmail || user.Email == pharmacistEmail, Token));

        await using var strangerContext = await host.NewBrowserContextAsync();
        var stranger = await strangerContext.NewPageAsync();
        await SignInPersonalOwnerAsync(host, database, stranger, foreign.UserId);
        await FoundationReadAsync(stranger, designations, 403);
        await FoundationReadAsync(stranger, $"/api/tenants/{foreign.TenantId:D}/employees");

        // Freeze only the isolated API clock. Google tokens and host time keep their regular clocks.
        clock.Instant = boundary.UtcDateTime.AddSeconds(-1);
        await using var cashierContext = await host.NewBrowserContextAsync();
        var cashierPage = await cashierContext.NewPageAsync();
        await GoToAsync(cashierPage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(cashierPage, "rfa-personal-cashier", cashierEmail, verified: true);
        var userId = (await FoundationReadAsync(cashierPage, "/auth/me")).GetProperty("userId").GetGuid();
        var allowed = api + $"/access?branchId={owner.BranchId:D}";
        Assert.True((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());
        await GoToAsync(cashierPage, host.Origin + Workspace(owner) + "/ventas");
        await Expect(cashierPage.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta", Exact = true })).ToBeVisibleAsync();
        Assert.False((await FoundationReadAsync(cashierPage, api + $"/access?branchId={destination.BranchId:D}")).GetProperty("isAllowed").GetBoolean());
        await FoundationReadAsync(cashierPage, api + "/employees", 403);
        await FoundationReadAsync(cashierPage, "/platform/session", 403);
        await FoundationReadAsync(cashierPage, BranchApi(owner) + "/inventory/stock", 403);
        clock.Instant = boundary.UtcDateTime;
        Assert.False((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());
        clock.Instant = boundary.UtcDateTime.AddSeconds(-1);

        await using var pharmacistContext = await host.NewBrowserContextAsync();
        var pharmacistPage = await pharmacistContext.NewPageAsync();
        await GoToAsync(pharmacistPage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(pharmacistPage, "rfa-personal-pharmacist", pharmacistEmail, verified: true);
        Assert.Equal("pharmacist", (await FoundationReadAsync(pharmacistPage, allowed)).GetProperty("context").GetProperty("role").GetString());
        await FoundationReadAsync(pharmacistPage, BranchApi(owner) + "/inventory/stock");
        await FoundationReadAsync(pharmacistPage, api + "/employees", 403);

        await page.ReloadAsync();
        await Expect(Button(page, "Ver Nombre Cajero")).ToBeVisibleAsync();
        await Expect(Button(page, "Revocar designación de " + cashierEmail)).ToHaveCountAsync(0);
        var claimed = Assert.Single((await FoundationReadAsync(page, designations + $"?designationId={cashierId:D}")).EnumerateArray());
        Assert.Equal("claimed", claimed.GetProperty("status").GetString());
        Guid membershipId;
        await using (var after = database.CreateContext(owner.TenantId))
        {
            var membership = await after.Memberships.SingleAsync(row => row.UserId == userId, Token);
            membershipId = membership.Id;
            Assert.Equal(("Nombre", "Cajero", TenantRole.Cashier, true), (membership.GivenNames, membership.FamilyNames, membership.Role, membership.IsActive));
            Assert.Equal(owner.BranchId, (await after.MembershipBranches.SingleAsync(row => row.MembershipId == membershipId, Token)).BranchId);
            Assert.Equal(7, await after.WorkSchedules.CountAsync(row => row.MembershipId == membershipId, Token));
            Assert.True(await after.AuditLogs.AnyAsync(row => row.EntityId == pharmacistId, Token));
        }
        await using (var after = database.CreateConstraintContext())
        {
            var stored = await after.Database.SqlQuery<string>($"""
                SELECT status AS "Value" FROM gmail_employee_designations
                WHERE id = {cashierId} AND tenant_id = {owner.TenantId} AND membership_id = {membershipId} AND expires_at IS NULL
                """).SingleAsync(Token);
            Assert.Equal("claimed", stored);
        }

        var path = api + $"/employees/{membershipId:D}";
        var invalid = new { givenNames = "Nombre", familyNames = "Cajero", role = "owner", reactivate = false };
        Assert.Equal(403, (await FoundationRequestAsync(page, path + "/worker", "PUT", invalid)).GetProperty("status").GetInt32());
        Assert.Equal(403, (await FoundationRequestAsync(stranger, path + "/worker", "PUT", invalid)).GetProperty("status").GetInt32());
        Assert.Equal(403, (await FoundationRequestAsync(page, api + $"/employees/{owner.MembershipId:D}/worker", "PUT", invalid with { role = "cashier" })).GetProperty("status").GetInt32());
        var shift = new
        {
            windows = Enum.GetValues<DayOfWeek>().Select(day => new
            {
                dayOfWeek = day.ToString().ToLowerInvariant(), startTime = ClockTime(boundary), endTime = ClockTime(end),
                endsNextDay = boundary.Date != end.Date,
            }).ToArray(),
        };
        Assert.Equal(204, (await FoundationRequestAsync(page, path + "/schedule", "PUT", shift)).GetProperty("status").GetInt32());
        Assert.False((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());
        clock.Instant = boundary.UtcDateTime;
        Assert.True((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());
        await EditWorkerInPersonalAsync(page, "Nombre Cajero", "Editar perfil", "Guardar perfil", "Actualizado");
        await Expect(Button(page, "Ver Nombre Actualizado")).ToBeVisibleAsync();
        await EditWorkerInPersonalAsync(page, "Nombre Actualizado", "Revisar estado y desactivación", "Desactivar empleado una vez");
        await Expect(page.GetByRole(AriaRole.Row, new() { NameRegex = new("Nombre Actualizado.*Inactivo") })).ToBeVisibleAsync();
        await FoundationReadAsync(cashierPage, allowed, 401);
        await EditWorkerInPersonalAsync(page, "Nombre Actualizado", "Reactivar empleado", "Confirmar reactivación");
        await Expect(page.GetByRole(AriaRole.Row, new() { NameRegex = new("Nombre Actualizado.*Activo") })).ToBeVisibleAsync();
        await GoToAsync(cashierPage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(cashierPage, "rfa-personal-cashier", cashierEmail, verified: true);
        Assert.True((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());

        const string revokedEmail = "rfa-personal-revoke@gmail.com";
        var revoked = await DesignateWorkerAsync(page, api, revokedEmail, "Nombre", "Revocado", "cashier", "Centro", "12:00", "13:00");
        var revokedId = revoked.GetProperty("id").GetGuid();
        Assert.Equal(200, (await ResponseAsync(page, designations + $"/{revokedId:D}/revoke", Button(page, "Revocar designación de " + revokedEmail).ClickAsync)).Status);
        await Expect(Button(page, "Revocar designación de " + revokedEmail)).ToHaveCountAsync(0);
        await using (var after = database.CreateContext(owner.TenantId))
        {
            Assert.Equal(2, await after.AuditLogs.CountAsync(row => row.EntityId == membershipId && row.Action == AuditAction.MembershipWorkerUpdated, Token));
            Assert.True(await after.AuditLogs.AnyAsync(row => row.EntityId == revokedId && row.Action == AuditAction.EmployeeInvitationRevoked, Token));
        }
        await using var services = IdentityAccessTestSetup.CreateServices(database, TimeProvider.System);
        await using var administration = services.CreateAsyncScope();
        await administration.ServiceProvider.WithPlatformActor(owner.ActorId).GetRequiredService<SuspendLicenseHandler>()
            .HandleAsync(new(owner.TenantId, owner.LicenseId, owner.ActorId), Token);
        Assert.False((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());
    }

    private static string ClockTime(DateTimeOffset instant) => instant.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    private static async Task SignInPersonalOwnerAsync(BrowserHost host, PostgreSqlFixture database, IPage page, Guid userId, Action<string>? enter = null)
    {
        enter?.Invoke("PWA_POS_AUTH_PROFILE");
        await using var seed = database.CreateConstraintContext();
        var identity = await seed.Users.SingleAsync(row => row.Id == userId, Token);
        // SeedAsync predates verified-email admission. Model the existing Owner's verified Google profile.
        identity.UpdateGoogleProfile(identity.Email, identity.DisplayName, googleEmailVerified: true);
        await seed.SaveChangesAsync(Token);
        enter?.Invoke("PWA_POS_AUTH_NAVIGATION");
        await GoToAsync(page, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(page, identity.GoogleSubject, identity.Email, verified: true, enter);
        enter?.Invoke("PWA_POS_AUTH_SESSION");
        Assert.Equal(userId, (await FoundationReadAsync(page, "/auth/me")).GetProperty("userId").GetGuid());
    }

    private static async Task EditWorkerInPersonalAsync(IPage page, string name, string action, string save, string? familyNames = null)
    {
        await Button(page, "Ver " + name).ClickAsync();
        if (familyNames is null) await Button(page, "Estado").ClickAsync();
        await Button(page, action).ClickAsync();
        if (familyNames is not null)
        {
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar perfil", Exact = true });
            await dialog.GetByLabel("Apellidos", new() { Exact = true }).FillAsync(familyNames);
        }
        await Button(page, save).ClickAsync();
        await Expect(Button(page, save)).ToHaveCountAsync(0);
    }

    private static async Task<JsonElement> DesignateWorkerAsync(IPage page, string api, string email,
        string givenNames, string familyNames, string role, string selectedBranch, string start, string end, bool endsNextDay = false)
    {
        await Button(page, "Añadir empleado").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Añadir empleado" });
        var save = dialog.GetByRole(AriaRole.Button, new() { Name = "Añadir empleado", Exact = true });
        await Expect(save).ToBeEnabledAsync();
        var assignment = dialog.Locator(".employee-branch-menu");
        await Expect(assignment.Locator("summary")).ToContainTextAsync(selectedBranch);
        await dialog.GetByLabel("Nombres", new() { Exact = true }).FillAsync(givenNames);
        await dialog.GetByLabel("Apellidos", new() { Exact = true }).FillAsync(familyNames);
        await dialog.GetByLabel("Gmail del integrante", new() { Exact = true }).FillAsync(email);
        await dialog.GetByLabel("Rol", new() { Exact = true }).SelectOptionAsync(role);
        foreach (var day in new[] { "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" })
            await dialog.GetByRole(AriaRole.Checkbox, new() { Name = day, Exact = true }).CheckAsync();
        await dialog.GetByLabel("Hora de inicio", new() { Exact = true }).FillAsync(start);
        await dialog.GetByLabel("Hora de fin", new() { Exact = true }).FillAsync(end);
        await Expect(dialog.GetByText("El turno termina al día siguiente.", new() { Exact = true })).ToHaveCountAsync(endsNextDay ? 1 : 0);
        var response = await ResponseAsync(page, api + "/employee-gmail-designations", save.ClickAsync);
        Assert.Equal(200, response.Status);
        await Expect(dialog).ToBeHiddenAsync();
        return (await response.JsonAsync())!.Value;
    }
}
