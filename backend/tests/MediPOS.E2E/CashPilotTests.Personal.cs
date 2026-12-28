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
        var cashier = await DesignateWorkerAsync(page, api, cashierEmail, "Nombre", "Cajero", "cashier", "Huancayo", ClockTime(start), ClockTime(boundary), start.Date != boundary.Date);
        var pharmacistEnd = boundary.AddMinutes(20);
        var pharmacist = await DesignateWorkerAsync(page, api, pharmacistEmail, "Nombre", "Farmacia", "pharmacist", "Huancayo", ClockTime(start), ClockTime(pharmacistEnd), start.Date != pharmacistEnd.Date);
        var cashierId = cashier.GetProperty("id").GetGuid();
        var pharmacistId = pharmacist.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.Null, cashier.GetProperty("expiresAt").ValueKind);
        Assert.Equal("Nombre", cashier.GetProperty("givenNames").GetString());
        Assert.Equal("Cajero", cashier.GetProperty("familyNames").GetString());
        await page.ReloadAsync();
        await Expect(page.GetByRole(AriaRole.Row, new() { NameRegex = new(cashierEmail) })).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "Cambiar botica", Exact = true })).ToHaveCountAsync(0);
        await CapturePersonalAsync(page, "personal-escritorio");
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
        await GoToAsync(cashierPage, host.Origin + Workspace(owner));
        await Expect(cashierPage.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta", Exact = true })).ToBeVisibleAsync();
        await Expect(cashierPage.GetByRole(AriaRole.Link, new() { Name = "Productos", Exact = true })).ToHaveCountAsync(0);
        await GoToAsync(cashierPage, host.Origin + Workspace(owner) + "/empleados");
        await Expect(cashierPage.GetByRole(AriaRole.Heading, new() { Name = "Punto de venta", Exact = true })).ToBeVisibleAsync();
        Assert.False((await FoundationReadAsync(cashierPage, api + $"/access?branchId={destination.BranchId:D}")).GetProperty("isAllowed").GetBoolean());
        await FoundationReadAsync(cashierPage, api + "/employees", 403);
        await FoundationReadAsync(cashierPage, "/platform/session", 403);
        await FoundationReadAsync(cashierPage, BranchApi(owner) + "/inventory/stock", 403);
        clock.Instant = boundary.UtcDateTime;
        Assert.False((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());
        await GoToAsync(cashierPage, host.Origin + Workspace(owner));
        await Expect(cashierPage.GetByRole(AriaRole.Heading, new() { Name = "Próximo ingreso" })).ToBeVisibleAsync();
        await Expect(cashierPage.GetByText("Botica · Huancayo", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(cashierPage.GetByRole(AriaRole.Region, new() { Name = "Horario autorizado en Lima" }).GetByRole(AriaRole.Row)).ToHaveCountAsync(2);
        await Expect(cashierPage.GetByRole(AriaRole.Link, new() { Name = "Cambiar botica", Exact = true })).ToHaveCountAsync(0);
        await cashierPage.SetViewportSizeAsync(320, 760);
        await CapturePersonalAsync(cashierPage, "fuera-de-horario-320");
        clock.Instant = boundary.UtcDateTime.AddSeconds(-1);

        await using var pharmacistContext = await host.NewBrowserContextAsync();
        var pharmacistPage = await pharmacistContext.NewPageAsync();
        await GoToAsync(pharmacistPage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(pharmacistPage, "rfa-personal-pharmacist", pharmacistEmail, verified: true);
        Assert.Equal("pharmacist", (await FoundationReadAsync(pharmacistPage, allowed)).GetProperty("context").GetProperty("role").GetString());
        await FoundationReadAsync(pharmacistPage, BranchApi(owner) + "/inventory/stock");
        await FoundationReadAsync(pharmacistPage, api + "/employees", 403);
        var category = (await FoundationRequestAsync(page, api + "/categories", "POST", new { name = "Operativa sin saldo" })).GetProperty("body");
        var product = await FoundationRequestAsync(page, api + "/products/local", "POST", new
        {
            name = "Producto sintético sin saldo", productType = "retail", internalCode = (string?)null,
            categoryId = category.GetProperty("id").GetGuid(), brandOrLaboratory = "", retailPrice = 2m,
            initialUnits = new[] { new { name = "Unidad", conversionToBase = 1m, isBaseUnit = true, isActive = true } },
        }, Guid.NewGuid().ToString("D"));
        Assert.Equal(201, product.GetProperty("status").GetInt32());
        var productId = product.GetProperty("body").GetProperty("id").GetGuid();
        await GoToAsync(pharmacistPage, host.Origin + Workspace(owner));
        await Expect(pharmacistPage.GetByRole(AriaRole.Heading, new() { Name = "Productos", Exact = true })).ToBeVisibleAsync();
        var row = pharmacistPage.GetByRole(AriaRole.Row, new() { NameRegex = new("Producto sintético sin saldo") });
        await Expect(row.GetByRole(AriaRole.Cell, new() { Name = "0", Exact = true })).ToBeVisibleAsync();
        await Expect(Button(pharmacistPage, "Nuevo producto")).ToHaveCountAsync(0);
        await Expect(pharmacistPage.GetByRole(AriaRole.Link, new() { Name = "Inicio", Exact = true })).ToHaveCountAsync(0);
        await FoundationReadAsync(pharmacistPage, api + $"/inventory/availability?branchId={destination.BranchId:D}&activeOnly=true&productIds={productId:D}", 403);
        await FoundationReadAsync(pharmacistPage, api + $"/inventory/availability?activeOnly=true&productIds={productId:D}", 403);
        await Button(pharmacistPage, "Ver Producto sintético sin saldo").ClickAsync();
        await Button(pharmacistPage, "Presentaciones y precios").ClickAsync();
        await Expect(pharmacistPage.GetByRole(AriaRole.Region, new() { Name = "Presentaciones activas" })).ToBeVisibleAsync();
        await Expect(pharmacistPage.GetByRole(AriaRole.Region, new() { Name = "Presentaciones activas" })
            .GetByText("Unidad", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(pharmacistPage.GetByRole(AriaRole.Region, new() { Name = "Presentaciones activas" })
            .GetByText("S/ 2.00", new() { Exact = true })).ToBeVisibleAsync();
        await CapturePersonalAsync(pharmacistPage, "productos-farmaceutico");
        await pharmacistPage.SetViewportSizeAsync(320, 760);
        await CapturePersonalAsync(pharmacistPage, "productos-farmaceutico-320");
        await Button(pharmacistPage, "Existencias").ClickAsync();
        await Expect(pharmacistPage.GetByText("Existencia física", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(pharmacistPage.GetByText("No hay lotes en esta página.", new() { Exact = true })).ToBeVisibleAsync();
        foreach (var workerPage in new[] { cashierPage, pharmacistPage })
        {
            var deniedWrite = await FoundationRequestAsync(workerPage, api + $"/products/{productId:D}/status", "PUT", new { isActive = false });
            Assert.Equal(403, deniedWrite.GetProperty("status").GetInt32());
        }
        await using (var personnel = IdentityAccessTestSetup.CreateServices(database, clock, fixtureAuthorization: false))
        await using (var session = personnel.CreateAsyncScope())
        {
            ((IdentityAccessTestSetup.TestServerSession)session.ServiceProvider
                .GetRequiredService<MediPOS.Application.Modules.IdentityAccess.Authentication.IAuthenticatedMediPosUser>()).UserId = foreign.UserId;
            var workerId = (await FoundationReadAsync(pharmacistPage, "/auth/me")).GetProperty("userId").GetGuid();
            var assignment = await session.ServiceProvider.GetRequiredService<MediPOS.Application.Modules.IdentityAccess.CreateMembership.CreateMembershipHandler>()
                .CreateTenantMembershipAsync(new(foreign.TenantId, workerId, TenantRole.Pharmacist, foreign.UserId), Token);
            await session.ServiceProvider.GetRequiredService<MediPOS.Application.Modules.IdentityAccess.SetMembershipBranches.SetMembershipBranchesHandler>()
                .HandleAsync(new(foreign.TenantId, assignment.Id, [foreign.BranchId], foreign.UserId), Token);
        }
        await pharmacistPage.SetViewportSizeAsync(1366, 768);
        await GoToAsync(pharmacistPage, host.Origin + Workspace(owner));
        await Expect(pharmacistPage.GetByRole(AriaRole.Link, new() { Name = "Cambiar botica", Exact = true })).ToBeVisibleAsync();
        await GoToAsync(page, host.Origin + Workspace(owner) + "/productos");
        await Button(page, "Editar Producto sintético sin saldo").ClickAsync();
        await Expect(page.GetByLabel("Estado del producto", new() { Exact = true })).ToHaveValueAsync("active");
        await Expect(Button(page, "Guardar cambios")).ToBeDisabledAsync();
        await Expect(Button(page, "Guardar datos")).ToHaveCountAsync(0);
        await Expect(Button(page, "Guardar estado")).ToHaveCountAsync(0);
        await CapturePersonalAsync(page, "catalogo-estado");
        var editor = page.GetByRole(AriaRole.Dialog, new() { Name = "Editar producto" });
        var productName = editor.GetByLabel("Nombre del producto", new() { Exact = true });
        var productNameTop = await productName.EvaluateAsync<double>("node => node.getBoundingClientRect().top");
        var metadataUrl = host.Origin + api + $"/products/{productId:D}/local-data";
        await page.RouteAsync(metadataUrl, async route =>
        {
            await using var saved = await route.FetchAsync();
            Assert.Equal(200, saved.Status);
            await route.AbortAsync();
        });
        await productName.FillAsync("Producto sintético editado");
        await editor.GetByLabel("Estado del producto", new() { Exact = true }).SelectOptionAsync("inactive");
        await editor.GetByRole(AriaRole.Button, new() { Name = "Guardar cambios", Exact = true }).ClickAsync();
        var verify = editor.GetByRole(AriaRole.Button, new() { Name = "Comprobar resultado", Exact = true });
        await Expect(verify).ToBeEnabledAsync();
        Assert.InRange(await productName.EvaluateAsync<double>("node => node.getBoundingClientRect().top") - productNameTop, -1, 1);
        await verify.ClickAsync();
        var recovery = page.GetByRole(AriaRole.Dialog, new() { Name = "Resultado del cambio de producto" });
        await Expect(recovery.GetByText("Producto consultado: Producto sintético editado", new() { Exact = false })).ToBeVisibleAsync();
        var confirmedProduct = (await FoundationReadAsync(page, api + $"/products/{productId:D}")).GetProperty("product");
        Assert.True(confirmedProduct.GetProperty("isActive").GetBoolean());
        await CapturePersonalAsync(page, "catalogo-comprobar-resultado");
        await recovery.GetByLabel("Código interno de la solicitud original").FillAsync(confirmedProduct.GetProperty("internalCode").GetString()!);
        await recovery.GetByRole(AriaRole.Checkbox, new() { NameRegex = new("Verifiqué el código") }).CheckAsync();
        await recovery.GetByRole(AriaRole.Button, new() { Name = "Continuar", Exact = true }).ClickAsync();
        await Expect(recovery).ToBeHiddenAsync();
        await page.UnrouteAsync(metadataUrl);
        await GoToAsync(page, url);

        await page.ReloadAsync();
        await Expect(Button(page, "Ver Nombre Cajero")).ToBeVisibleAsync();
        await Button(page, "Ver Nombre Cajero").ClickAsync();
        var workerDrawer = page.GetByRole(AriaRole.Dialog, new() { Name = "Nombre Cajero", Exact = true });
        await workerDrawer.GetByRole(AriaRole.Button, new() { Name = "Sucursales y horarios", Exact = true }).ClickAsync();
        await Expect(workerDrawer.GetByLabel("Sucursal 1", new() { Exact = true })).ToHaveValueAsync(owner.BranchId.ToString());
        await Expect(workerDrawer.GetByRole(AriaRole.Button, new() { Name = "Guardar cambios", Exact = true })).ToBeDisabledAsync();
        await page.SetViewportSizeAsync(320, 760);
        await CapturePersonalAsync(page, "horarios-empleado-320");
        await page.SetViewportSizeAsync(1366, 768);
        await Button(page, "Cerrar Nombre Cajero").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Row, new() { NameRegex = new("Nombre Cajero.*Pendiente") })).ToHaveCountAsync(0);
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
        await EditWorkerInPersonalAsync(page, "Nombre Cajero", "Guardar perfil", familyNames: "Actualizado");
        await Expect(Button(page, "Ver Nombre Actualizado")).ToBeVisibleAsync();
        await EditWorkerInPersonalAsync(page, "Nombre Actualizado", "Desactivar empleado una vez", state: "inactive");
        await Expect(page.GetByRole(AriaRole.Row, new() { NameRegex = new("Nombre Actualizado.*Inactivo") })).ToBeVisibleAsync();
        await FoundationReadAsync(cashierPage, allowed, 401);
        await EditWorkerInPersonalAsync(page, "Nombre Actualizado", "Confirmar reactivación", state: "active");
        await Expect(page.GetByRole(AriaRole.Row, new() { NameRegex = new("Nombre Actualizado.*Activo") })).ToBeVisibleAsync();
        await GoToAsync(cashierPage, host.Origin + "/");
        await host.SignInThroughPageCallbackAsync(cashierPage, "rfa-personal-cashier", cashierEmail, verified: true);
        Assert.True((await FoundationReadAsync(cashierPage, allowed)).GetProperty("isAllowed").GetBoolean());

        const string revokedEmail = "rfa-personal-revoke@gmail.com";
        var revoked = await DesignateWorkerAsync(page, api, revokedEmail, "Nombre", "Revocado", "cashier", "Huancayo", "12:00", "13:00");
        var revokedId = revoked.GetProperty("id").GetGuid();
        var revokedRow = page.GetByRole(AriaRole.Row, new() { NameRegex = new(revokedEmail) });
        await revokedRow.GetByText("Acciones", new() { Exact = true }).ClickAsync();
        await revokedRow.GetByRole(AriaRole.Button, new() { Name = "Cancelar invitación" }).ClickAsync();
        var revokeDialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Cancelar invitación", Exact = true });
        var confirmRevocation = revokeDialog.GetByRole(AriaRole.Button, new() { Name = "Confirmar cancelación", Exact = true });
        await Expect(confirmRevocation).ToBeEnabledAsync();
        var revokePath = designations + $"/{revokedId:D}/revoke";
        var dispatched = 0;
        void ObserveRequest(object? _, IRequest request)
        {
            if (request.Method == "POST" && new Uri(request.Url).AbsolutePath == revokePath)
                Interlocked.Increment(ref dispatched);
        }
        Task<IResponse> ConfirmRevocationAsync() => page.RunAndWaitForResponseAsync(() => confirmRevocation.ClickAsync(),
            response => response.Request.Method == "POST" && new Uri(response.Url).AbsolutePath == revokePath ||
                response.Status == 429 && new Uri(response.Url).AbsolutePath == "/auth/csrf");
        page.Request += ObserveRequest;
        try
        {
            var revocation = await ConfirmRevocationAsync();
            if (new Uri(revocation.Url).AbsolutePath == "/auth/csrf")
            {
                // The real limiter denied CSRF before dispatch. Respect its window before another explicit confirmation.
                await Expect(confirmRevocation).ToBeEnabledAsync();
                Assert.Equal(0, Volatile.Read(ref dispatched));
                await Task.Delay(TimeSpan.FromMinutes(1), Token);
                revocation = await ConfirmRevocationAsync();
            }
            Assert.Equal(revokePath, new Uri(revocation.Url).AbsolutePath);
            Assert.Equal(200, revocation.Status);
            Assert.Equal(1, Volatile.Read(ref dispatched));
        }
        finally
        {
            page.Request -= ObserveRequest;
        }
        await Expect(revokedRow).ToHaveCountAsync(0);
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

    private static async Task CapturePersonalAsync(IPage page, string name)
    {
        Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"));
        var directory = Environment.GetEnvironmentVariable("MEDIPOS_E2E_EVIDENCE");
        if (!string.IsNullOrEmpty(directory))
            await page.ScreenshotAsync(new() { Path = Path.Combine(directory, name + ".png"), Animations = ScreenshotAnimations.Disabled });
    }

    private static async Task EditWorkerInPersonalAsync(IPage page, string name, string save, string? familyNames = null, string? state = null)
    {
        await Button(page, "Ver " + name).ClickAsync();
        if (familyNames is not null)
        {
            var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = name, Exact = true });
            await Expect(Button(page, save)).ToBeDisabledAsync();
            await page.SetViewportSizeAsync(320, 760);
            await CapturePersonalAsync(page, "ficha-empleado-320");
            await page.SetViewportSizeAsync(1366, 768);
            await dialog.GetByLabel("Apellidos", new() { Exact = true }).FillAsync(familyNames);
        }
        if (state is not null)
        {
            await Button(page, "Estado").ClickAsync();
            await Expect(Button(page, "Revisar cambio de estado")).ToBeDisabledAsync();
            await page.GetByRole(AriaRole.Combobox, new() { Name = "Estado del integrante", Exact = true }).SelectOptionAsync(state);
            await Button(page, "Revisar cambio de estado").ClickAsync();
        }
        await Button(page, save).ClickAsync();
        if (familyNames is not null)
        {
            await Expect(Button(page, save)).ToBeDisabledAsync();
            name = "Nombre " + familyNames;
        }
        else await Expect(Button(page, save)).ToHaveCountAsync(0);
        var drawer = page.GetByRole(AriaRole.Dialog, new() { Name = name, Exact = true });
        await drawer.GetByRole(AriaRole.Button, new() { Name = "Cerrar " + name, Exact = true }).ClickAsync();
        await Expect(drawer).ToBeHiddenAsync();
    }

    private static async Task<JsonElement> DesignateWorkerAsync(IPage page, string api, string email,
        string givenNames, string familyNames, string role, string selectedBranch, string start, string end, bool endsNextDay = false)
    {
        await Button(page, "Añadir empleado").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog, new() { Name = "Añadir empleado" });
        var save = dialog.GetByRole(AriaRole.Button, new() { Name = "Añadir empleado", Exact = true });
        await Expect(save).ToBeDisabledAsync();
        var assignment = dialog.GetByLabel("Sucursal 1", new() { Exact = true });
        await Expect(assignment.Locator("option:checked")).ToHaveTextAsync(selectedBranch);
        await Expect(dialog.GetByLabel("Hora de inicio", new() { Exact = true })).ToHaveValueAsync("08:00");
        await Expect(dialog.GetByLabel("Hora de fin", new() { Exact = true })).ToHaveValueAsync("20:00");
        await Expect(dialog.GetByText("Segundos y precisión")).ToHaveCountAsync(0);
        await dialog.GetByLabel("Nombres", new() { Exact = true }).FillAsync(givenNames);
        await dialog.GetByLabel("Apellidos", new() { Exact = true }).FillAsync(familyNames);
        await dialog.GetByLabel("Gmail del integrante", new() { Exact = true }).FillAsync(email);
        await dialog.GetByLabel("Rol", new() { Exact = true }).SelectOptionAsync(role);
        foreach (var day in new[] { "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" })
            await dialog.GetByRole(AriaRole.Checkbox, new() { Name = day, Exact = true }).CheckAsync();
        await dialog.GetByLabel("Hora de inicio", new() { Exact = true }).FillAsync(start[..5]);
        await dialog.GetByLabel("Hora de fin", new() { Exact = true }).FillAsync(end[..5]);
        await Expect(dialog.GetByText("El turno termina al día siguiente.", new() { Exact = true })).ToHaveCountAsync(endsNextDay ? 1 : 0);
        var addBranch = dialog.GetByRole(AriaRole.Button, new() { Name = "Agregar sucursal", Exact = true });
        if (familyNames == "Cajero" && await addBranch.IsVisibleAsync())
        {
            await addBranch.ClickAsync();
            var second = dialog.GetByLabel("Sucursal 2", new() { Exact = true });
            await Expect(second.GetByRole(AriaRole.Option, new() { Name = selectedBranch, Exact = true })).ToHaveCountAsync(0);
            var remaining = await second.Locator("option").Nth(1).GetAttributeAsync("value");
            await second.SelectOptionAsync(remaining!);
            await dialog.GetByRole(AriaRole.Checkbox, new() { Name = "Lunes", Exact = true }).Last.CheckAsync();
            await dialog.GetByLabel("Hora de inicio", new() { Exact = true }).Last.FillAsync(start[..5]);
            await dialog.GetByLabel("Hora de fin", new() { Exact = true }).Last.FillAsync(end[..5]);
            await Expect(dialog.GetByText("Hay horarios que se superponen, incluso entre sucursales.", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(save).ToBeDisabledAsync();
            await CapturePersonalAsync(page, "alta-sucursales-conflicto");
            await page.SetViewportSizeAsync(320, 760);
            await CapturePersonalAsync(page, "alta-sucursales-320");
            await page.SetViewportSizeAsync(1366, 768);
            await dialog.GetByRole(AriaRole.Button, new() { Name = "Quitar sucursal 2", Exact = true }).ClickAsync();
        }
        await Expect(save).ToBeEnabledAsync();
        var response = await ResponseAsync(page, api + "/employee-gmail-designations", save.ClickAsync);
        Assert.Equal(200, response.Status);
        await Expect(dialog).ToBeHiddenAsync();
        return (await response.JsonAsync())!.Value;
    }
}
