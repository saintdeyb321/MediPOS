using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.DeactivateMembership;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.UpsertGoogleUser;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MediPOS.IntegrationTests.Modules.IdentityAccess;

[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class GmailDesignationPostgreSqlTests(PostgreSqlFixture fixture)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task VerifiedClaimIsScopedAndConcurrentCallbacksCreateOneCompleteMembership()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var owner = await CreateOwner(seed);
        var other = await CreateOwner(seed);
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var claimant = await Register(services, identity);
        var intention = Guid.NewGuid();
        var issued = await Issue(services, owner, identity.Email, intention);
        Assert.Equal(issued.Id, (await Issue(services, owner, identity.Email, intention)).Id);
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Issue(services, owner, identity.Email, intention, TenantRole.Pharmacist));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Issue(services, other, identity.Email, Guid.NewGuid(), branch: owner.BranchId));
        await using (var lookup = services.CreateAsyncScope())
        {
            var workflow = lookup.ServiceProvider.GetRequiredService<GmailDesignation>();
            Assert.Empty(await workflow.DiscoverAsync(claimant, identity with { EmailVerified = false }, Token));
            Assert.Empty(await workflow.DiscoverAsync(claimant, identity with { Email = "wrong@gmail.com" }, Token));
            Assert.Empty(await workflow.DiscoverAsync(claimant, identity with { Subject = "other-subject" }, Token));
            Assert.Equal(owner.TenantId, Assert.Single(await workflow.DiscoverAsync(claimant, identity, Token)));
            await using var context = fixture.CreateContext(other.TenantId);
            await context.Database.OpenConnectionAsync(Token);
            await using var command = (NpgsqlCommand)context.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT count(*) FROM public.gmail_employee_designations";
            Assert.Equal(0L, await command.ExecuteScalarAsync(Token));
        }

        await Task.WhenAll(Claim(services, owner.TenantId, claimant, identity), Claim(services, owner.TenantId, claimant, identity));
        await using var verify = fixture.CreateContext(owner.TenantId);
        var membership = await verify.Memberships.SingleAsync(m => m.UserId == claimant, Token);
        Assert.Equal(TenantRole.Cashier, membership.Role);
        Assert.Equal(owner.BranchId, (await verify.MembershipBranches.SingleAsync(m => m.MembershipId == membership.Id, Token)).BranchId);
        Assert.True((await verify.WorkSchedules.SingleAsync(m => m.MembershipId == membership.Id, Token)).EndsNextDay);
        Assert.Equal(4, await verify.AuditLogs.CountAsync(a => a.ActorId == claimant &&
            (a.EntityId == membership.Id || a.EntityId == issued.Id), Token));
        Assert.Equal("claimed", (await Issue(services, owner, identity.Email, intention)).Status);
    }

    [Fact]
    public async Task PendingChecksAreOwnerScopedAndVerifiedClaimsSerializeAcrossBoticas()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var first = await CreateOwner(seed);
        var second = await CreateOwner(seed);
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var firstIntent = Guid.NewGuid();
        var secondIntent = Guid.NewGuid();
        await Issue(services, first, identity.Email, firstIntent);

        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, second.UserId);
            await scope.ServiceProvider.GetRequiredService<CreateMembershipHandler>().CreateTenantMembershipAsync(
                new(second.TenantId, first.UserId, TenantRole.Owner, second.UserId), Token);
        }

        WorkWindow[] overlappingMonday = [new(DayOfWeek.Monday, new(1, 0), new(3, 0))];
        var conflict = await Assert.ThrowsAsync<ApplicationErrorException>(() => Issue(services,
            second with { UserId = first.UserId }, identity.Email, Guid.NewGuid(), windows: overlappingMonday));
        Assert.Equal(ApplicationErrors.WorkScheduleConflict, conflict.Error);
        // Another Owner cannot reserve or probe the address across boticas before identity verification.
        var pending = await Issue(services, second, identity.Email, secondIntent, windows: overlappingMonday);
        var failedEdit = await Assert.ThrowsAsync<ApplicationErrorException>(() => Issue(services,
            second with { UserId = first.UserId }, identity.Email, Guid.NewGuid(), windows: overlappingMonday, replaces: pending.Id));
        Assert.Equal(ApplicationErrors.WorkScheduleConflict, failedEdit.Error);
        Assert.Equal("pending", (await Issue(services, second, identity.Email, secondIntent, windows: overlappingMonday)).Status);
        var claimant = await Register(services, identity);
        await Task.WhenAll(Claim(services, first.TenantId, claimant, identity), Claim(services, second.TenantId, claimant, identity));

        var left = await WorkerAsync(first.TenantId, claimant);
        var right = await WorkerAsync(second.TenantId, claimant);
        Assert.NotEqual(left is null, right is null);
        var (winner, loser, active) = left is not null ? (first, second, left) : (second, first, right!);
        var loserIntent = loser == first ? firstIntent : secondIntent;
        var loserWindows = loser == first ? null : overlappingMonday;
        Assert.Equal("pending", (await Issue(services, loser, identity.Email, loserIntent, windows: loserWindows)).Status);
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, winner.UserId);
            await scope.ServiceProvider.GetRequiredService<DeactivateMembershipHandler>().HandleAsync(
                new(winner.TenantId, active.Id, winner.UserId), Token);
        }
        await Claim(services, loser.TenantId, claimant, identity);
        Assert.NotNull(await WorkerAsync(loser.TenantId, claimant));
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, winner.UserId);
            var activation = await Assert.ThrowsAsync<ApplicationErrorException>(() => scope.ServiceProvider.GetRequiredService<UpdateWorker>()
                .HandleAsync(new(winner.TenantId, active.Id, winner.UserId, "Nombre", "Prueba", active.Role, true), Token));
            Assert.Equal(ApplicationErrors.WorkScheduleConflict, activation.Error);
        }
        Assert.False((await WorkerAsync(winner.TenantId, claimant))!.IsActive);

        await using var isolated = fixture.CreateContext(winner.TenantId);
        Assert.Empty(await isolated.WorkSchedules.Where(s => s.TenantId == loser.TenantId).ToListAsync(Token));
        Assert.Empty(await isolated.Memberships.Where(s => s.TenantId == loser.TenantId).ToListAsync(Token));
    }

    private async Task<Membership?> WorkerAsync(Guid tenantId, Guid userId)
    {
        await using var context = fixture.CreateContext(tenantId);
        return await context.Memberships.SingleOrDefaultAsync(member => member.UserId == userId, Token);
    }

    [Fact]
    public async Task WeeklyScheduleMigrationPreservesPopulatedDataAndScopedAccessAfterRollback()
    {
        const string beforeGuard = "20261222040402_AddStockIntakeLineNature";
        const string withGuard = "20261227090000_GuardWeeklyScheduleConflicts";
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var owner = await CreateOwner(seed);
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var worker = await Register(services, identity);
        await Issue(services, owner, identity.Email, Guid.NewGuid());
        await Claim(services, owner.TenantId, worker, identity);
        var member = (await WorkerAsync(owner.TenantId, worker))!;
        await using var admin = fixture.CreateConstraintContext();
        var migrator = admin.GetService<IMigrator>();

        async Task<(Guid Id, DayOfWeek Day, TimeOnly From, TimeOnly Until)> ReadWindowAsync()
        {
            await using var runtime = fixture.CreateContext(owner.TenantId);
            var window = await runtime.WorkSchedules.SingleAsync(row => row.MembershipId == member.Id, Token);
            return (window.Id, window.DayOfWeek, window.StartTime, window.EndTime);
        }

        var original = await ReadWindowAsync();
        await migrator.MigrateAsync(beforeGuard, Token);
        try
        {
            Assert.Equal(beforeGuard, (await admin.Database.GetAppliedMigrationsAsync(Token)).Last());
            Assert.Equal(original, await ReadWindowAsync());
            Assert.True(await admin.Database.SqlQueryRaw<bool>(
                """SELECT to_regprocedure('public.medipos_weekly_schedule_conflict(uuid,uuid,text,jsonb,timestamptz)') IS NULL AS "Value" """)
                .SingleAsync(Token));
        }
        finally
        {
            await migrator.MigrateAsync(withGuard, Token);
            await admin.Database.ExecuteSqlRawAsync("""
                GRANT EXECUTE ON FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) TO medipos_test_runtime
                """, Token);
        }

        Assert.Equal(withGuard, (await admin.Database.GetAppliedMigrationsAsync(Token)).Last());
        Assert.Equal(original, await ReadWindowAsync());
        Assert.True(await admin.Database.SqlQueryRaw<bool>("""
            SELECT p.prosecdef AND NOT r.rolcanlogin AND NOT r.rolbypassrls AND NOT r.rolsuper
              AND NOT pg_has_role('medipos_test_runtime', r.oid, 'MEMBER')
              AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) a WHERE a.grantee = 0 AND a.privilege_type = 'EXECUTE')
              AND has_function_privilege('medipos_test_runtime', p.oid, 'EXECUTE')
              AND (SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = 'public.work_schedules'::regclass) AS "Value"
            FROM pg_proc p JOIN pg_roles r ON r.oid = p.proowner
            WHERE p.oid = 'public.medipos_weekly_schedule_conflict(uuid,uuid,text,jsonb,timestamptz)'::regprocedure
            """).SingleAsync(Token));
    }

    [Fact]
    public async Task RevocationWinningLicenseLockLeavesNoMembershipOrSchedule()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var owner = await CreateOwner(seed);
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var claimant = await Register(services, identity);
        var issued = await Issue(services, owner, identity.Email, Guid.NewGuid());
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, owner.UserId);
            await scope.ServiceProvider.GetRequiredService<GmailDesignation>().RevokeAsync(owner.TenantId, owner.UserId, issued.Id, Token);
        }

        await Claim(services, owner.TenantId, claimant, identity);
        await using var verify = fixture.CreateContext(owner.TenantId);
        Assert.False(await verify.Memberships.AnyAsync(m => m.UserId == claimant, Token));
        Assert.False(await verify.AuditLogs.AnyAsync(a => a.ActorId == claimant, Token));
        Assert.Equal(1, await verify.AuditLogs.CountAsync(a => a.EntityId == issued.Id && a.Action == AuditAction.EmployeeInvitationRevoked, Token));
    }

    [Fact]
    public async Task ExpiryAtCommitRollsBackMembershipDesignationAndAudit()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var owner = await CreateOwner(seed);
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var claimant = await Register(services, identity);
        var intention = Guid.NewGuid();
        var issued = await Issue(services, owner, identity.Email, intention);
        await using (var scope = services.CreateAsyncScope())
        {
            var sp = scope.ServiceProvider;
            var clock = new ClaimCommitClock(issued.ExpiresAt!.Value);
            await new GmailDesignation(sp.GetRequiredService<IGmailDesignationStore>(), sp.GetRequiredService<IIdentityAccessStore>(),
                sp.GetRequiredService<IBranchesStore>(), sp.GetRequiredService<ITenantLicenseProvisioning>(),
                sp.GetRequiredService<ITenantOperationAuthorizer>(), clock).ClaimAsync(owner.TenantId, claimant, identity, Token);
            Assert.Equal(5, clock.Reads);
        }
        await using var verify = fixture.CreateContext(owner.TenantId);
        Assert.False(await verify.Memberships.AnyAsync(m => m.UserId == claimant, Token));
        Assert.False(await verify.AuditLogs.AnyAsync(a => a.ActorId == claimant, Token));
        Assert.Equal("pending", (await Issue(services, owner, identity.Email, intention)).Status);
    }

    private sealed class ClaimCommitClock(DateTimeOffset expiresAt) : TimeProvider
    {
        internal int Reads { get; private set; }
        public override DateTimeOffset GetUtcNow() => ++Reads == 5 ? expiresAt : IdentityAccessTestSetup.Now;
    }

    private static async Task<IdentityAccessTestSetup.Setup> CreateOwner(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await IdentityAccessTestSetup.CreateAsync(scope.ServiceProvider, TenantRole.Owner);
    }

    private static async Task<Guid> Register(IServiceProvider services, VerifiedGoogleIdentity identity)
    {
        await using var scope = services.CreateAsyncScope();
        ((IdentityAccessTestSetup.TestGoogleIdentitySource)scope.ServiceProvider.GetRequiredService<IVerifiedGoogleIdentitySource>()).Identity = identity;
        return (await scope.ServiceProvider.GetRequiredService<UpsertGoogleUserHandler>().HandleAsync(Token)).Id;
    }

    private static async Task<GmailDesignationDetails> Issue(IServiceProvider services, IdentityAccessTestSetup.Setup owner, string email,
        Guid intention, TenantRole role = TenantRole.Cashier, Guid? branch = null, WorkWindow[]? windows = null, Guid? replaces = null)
    {
        await using var scope = services.CreateAsyncScope();
        SetActor(scope.ServiceProvider, owner.UserId);
        windows ??= [new(DayOfWeek.Sunday, new(22, 0), new(2, 0), true)];
        return await scope.ServiceProvider.GetRequiredService<GmailDesignation>().IssueAsync(owner.TenantId, owner.UserId,
            new(intention, email, role, [branch ?? owner.BranchId], windows), Token, replaces);
    }

    private static async Task Claim(IServiceProvider services, Guid tenant, Guid user, VerifiedGoogleIdentity identity)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GmailDesignation>().ClaimAsync(tenant, user, identity, Token);
    }

    private static void SetActor(IServiceProvider services, Guid actor) =>
        ((IdentityAccessTestSetup.TestServerSession)services.GetRequiredService<IAuthenticatedMediPosUser>()).UserId = actor;
}
