using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Infrastructure.Persistence;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace MediPOS.E2E;

public sealed partial class CashPilotTests
{
    internal static IQueryable<WorkSchedule> OvernightSchedules(MediPosDbContext context, Guid membership) =>
        context.WorkSchedules.Where(row => row.MembershipId == membership && row.StartTime > row.EndTime);

    private async Task RunAccessAsync(BrowserHost host, IBrowserContext administrator, PostgreSqlFixture database,
        IdentityAccessTestSetup.Setup owner, IdentityAccessTestSetup.Setup destination, IBrowserContext outsideTenant, PilotTrace trace)
    {
        output.WriteLine("B02 ACCESS START");
        var tenant = $"/api/tenants/{owner.TenantId:D}";
        var designations = tenant + "/employee-gmail-designations";
        const string subject = "employee-b02-synthetic";
        const string email = "employee-b02-synthetic@gmail.com";
        var windows = Enum.GetValues<DayOfWeek>().SelectMany(day => new[]
        {
            new { dayOfWeek = day.ToString().ToLowerInvariant(), startTime = "00:00:00", endTime = "12:00:00", endsNextDay = false },
            new { dayOfWeek = day.ToString().ToLowerInvariant(), startTime = "12:00:00", endTime = "00:00:00", endsNextDay = true },
        }).ToArray();
        var intention = new { intentionId = Guid.CreateVersion7(), email, givenNames = "Personal", familyNames = "Simulado", role = "cashier", branches = new[] { owner.BranchId }, windows };
        trace.Enter("ACCESS_DESIGNATE");
        var denied = await PostAsync(host, outsideTenant, designations, intention);
        trace.Http(denied.Status);
        Assert.Equal(403, denied.Status);
        var created = await PostAsync(host, administrator, designations, intention);
        trace.Http(created.Status);
        Assert.Equal(200, created.Status);
        Assert.Equal("pending", created.Json.GetProperty("status").GetString());
        var designation = created.Json.GetProperty("id").GetGuid();

        trace.Enter("ACCESS_UNVERIFIED");
        Guid internalId;
        await using (var unverified = await host.NewBrowserContextAsync())
        {
            await host.SignInThroughCallbackAsync(unverified, subject, email, verified: false,
                observeStatus: trace.Http, beforeCallback: () => trace.Enter("SETUP_AUTH"));
            trace.Enter("ACCESS_SESSION");
            await GetAsync(host, unverified, "/auth/me", 401, trace.Http);
            trace.Enter("ACCESS_SCOPE");
            await GetAsync(host, unverified, "/api/me/tenants", 401, trace.Http);
            trace.Enter("ACCESS_PERSISTENCE");
            await using var preclaim = database.CreateContext(owner.TenantId);
            Assert.False(await preclaim.Memberships.AnyAsync(row => row.Role == TenantRole.Cashier, Token));
            await using var identity = database.CreateConstraintContext();
            Assert.False(await identity.Users.AnyAsync(row => row.GoogleSubject == subject, Token));
        }

        trace.Enter("ACCESS_VERIFIED");
        await using (var verified = await host.NewBrowserContextAsync())
        {
            await host.SignInThroughCallbackAsync(verified, subject, email, verified: true,
                observeStatus: trace.Http, beforeCallback: () => trace.Enter("SETUP_AUTH"));
            trace.Enter("ACCESS_SESSION");
            var session = await GetAsync(host, verified, "/auth/me", observeStatus: trace.Http);
            internalId = session.GetProperty("userId").GetGuid();
            Assert.False(session.TryGetProperty("activityExpiresAtUtc", out _));
            trace.Enter("ACCESS_SCOPE");
            var membership = Assert.Single((await GetAsync(host, verified, "/api/me/tenants", observeStatus: trace.Http)).GetProperty("items").EnumerateArray());
            Assert.Equal(owner.TenantId, membership.GetProperty("tenantId").GetGuid());
            var access = await GetAsync(host, verified, tenant + $"/access?branchId={owner.BranchId:D}");
            Assert.True(access.GetProperty("isAllowed").GetBoolean());
            Assert.Equal("cashier", access.GetProperty("context").GetProperty("role").GetString());
            var otherBranch = await GetAsync(host, verified, tenant + $"/access?branchId={destination.BranchId:D}");
            Assert.False(otherBranch.GetProperty("isAllowed").GetBoolean());
            await GetAsync(host, verified, designations, 403);

            trace.Enter("ACCESS_REACT");
            var page = await verified.NewPageAsync();
            await GoToAsync(page, host.Origin + Workspace(owner) + "/caja");
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Arqueos y cajas" })).ToBeVisibleAsync();
        }

        trace.Enter("ACCESS_PERSISTENCE");
        await using (var persisted = database.CreateContext(owner.TenantId))
        {
            var employee = await persisted.Memberships.SingleAsync(row => row.UserId == internalId, Token);
            Assert.Equal(TenantRole.Cashier, employee.Role);
            Assert.Equal(owner.BranchId, (await persisted.MembershipBranches.SingleAsync(row => row.MembershipId == employee.Id, Token)).BranchId);
            Assert.Equal(7, await OvernightSchedules(persisted, employee.Id).CountAsync(Token));
            var schedule = await persisted.WorkSchedules.Where(row => row.MembershipId == employee.Id)
                .Select(row => new { row.DayOfWeek, row.StartTime, row.EndTime }).ToArrayAsync(Token);
            Assert.Equal(14, schedule.Length);
            foreach (var day in Enum.GetValues<DayOfWeek>())
            {
                Assert.Single(schedule, row => row.DayOfWeek == day && row.StartTime == TimeOnly.MinValue && row.EndTime == new TimeOnly(12, 0));
                Assert.Single(schedule, row => row.DayOfWeek == day && row.StartTime == new TimeOnly(12, 0) && row.EndTime == TimeOnly.MinValue);
            }
            Assert.Equal(4, await persisted.AuditLogs.CountAsync(row => row.ActorId == internalId &&
                (row.EntityId == employee.Id || row.EntityId == designation), Token));
        }

        trace.Enter("ACCESS_SESSION");
        // Look up only the synthetic seed's original provider identity in the disposable fixture.
        await using var seed = database.CreateConstraintContext();
        var ownerProfile = await seed.Users.Where(row => row.Id == owner.UserId)
            .Select(row => new { row.GoogleSubject, row.Email }).SingleAsync(Token);
        await using var privileged = await host.NewBrowserContextAsync();
        await host.SignInThroughCallbackAsync(privileged, ownerProfile.GoogleSubject, ownerProfile.Email, verified: true,
            observeStatus: trace.Http, beforeCallback: () => trace.Enter("SETUP_AUTH"));
        trace.Enter("ACCESS_SESSION");
        var me = await GetAsync(host, privileged, "/auth/me", observeStatus: trace.Http);
        Assert.Equal(owner.UserId, me.GetProperty("userId").GetGuid());
        var absolute = me.GetProperty("expiresAtUtc").GetDateTimeOffset();
        var idle = me.GetProperty("activityExpiresAtUtc").GetDateTimeOffset();
        var now = me.GetProperty("serverTimeUtc").GetDateTimeOffset();
        Assert.Equal(TimeSpan.FromHours(6), absolute - idle);
        Assert.InRange(now.AddHours(4) - idle, TimeSpan.Zero, TimeSpan.FromSeconds(30));
        Assert.Equal(idle, (await GetAsync(host, privileged, "/auth/me")).GetProperty("activityExpiresAtUtc").GetDateTimeOffset());
        output.WriteLine("B02 ACCESS PASS");
    }
}
