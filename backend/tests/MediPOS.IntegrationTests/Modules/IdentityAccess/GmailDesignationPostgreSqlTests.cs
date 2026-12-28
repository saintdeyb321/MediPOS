using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.Branches.CreateBranch;
using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.DeactivateMembership;
using MediPOS.Application.Modules.IdentityAccess.Directory;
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
    public async Task ExistingVerifiedWorkerConflictsAtIssueOnlyForAnOwnerOfBothBoticas()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var source = await CreateOwner(seed);
        var shared = await CreateOwner(seed);
        var independent = await CreateOwner(seed);
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, shared.UserId);
            await scope.ServiceProvider.GetRequiredService<CreateMembershipHandler>().CreateTenantMembershipAsync(
                new(shared.TenantId, source.UserId, TenantRole.Owner, shared.UserId), Token);
        }

        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var worker = await Register(services, identity);
        await Issue(services, source, identity.Email, Guid.NewGuid());
        await Claim(services, source.TenantId, worker, identity);
        var existing = Assert.IsType<Membership>(await WorkerAsync(source.TenantId, worker));
        Assert.True(existing.IsActive);

        WorkWindow[] overlapping = [new(DayOfWeek.Monday, new(1, 0), new(3, 0))];
        var sharedOwner = shared with { UserId = source.UserId };
        var sharedIntent = Guid.NewGuid();
        var independentIntent = Guid.NewGuid();
        var early = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            Issue(services, sharedOwner, identity.Email, sharedIntent, windows: overlapping));
        Assert.Equal(ApplicationErrors.WorkScheduleConflict, early.Error);
        Assert.Equal("pending", (await Issue(services, independent, identity.Email, independentIntent, windows: overlapping)).Status);

        await Claim(services, shared.TenantId, worker, identity);
        await Claim(services, independent.TenantId, worker, identity);
        Assert.Null(await WorkerAsync(shared.TenantId, worker));
        Assert.Null(await WorkerAsync(independent.TenantId, worker));
        Assert.Equal("pending", (await Issue(services, independent, identity.Email, independentIntent, windows: overlapping)).Status);
        foreach (var target in new[] { sharedOwner, independent })
        {
            await using var context = fixture.CreateContext(target.TenantId);
            Assert.False(await context.AuditLogs.AnyAsync(row => row.TenantId == target.TenantId && row.ActorId == worker, Token));
        }
        Assert.Equal(existing.Id, (await WorkerAsync(source.TenantId, worker))!.Id);

        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, source.UserId);
            await scope.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(new(source.TenantId,
                existing.Id, [new(DayOfWeek.Sunday, new(22, 0), new(1, 0), true)], source.UserId), Token);
        }
        Assert.Equal("pending", (await Issue(services, sharedOwner, identity.Email, sharedIntent, windows: overlapping)).Status);
        await Claim(services, shared.TenantId, worker, identity);
        Assert.Equal("claimed", (await Issue(services, sharedOwner, identity.Email, sharedIntent, windows: overlapping)).Status);
    }

    [Fact]
    public async Task BranchSchedulesLimitAccessAndNextShiftAndRejectOverlappingReplacementAtomically()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var owner = await CreateOwner(seed);
        Guid secondBranch;
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, owner.UserId);
            var first = (await scope.ServiceProvider.GetRequiredService<IBranchesStore>().FindBranchAsync(owner.TenantId, owner.BranchId, Token))!;
            secondBranch = (await scope.ServiceProvider.GetRequiredService<CreateBranchHandler>()
                .HandleAsync(new(owner.TenantId, first.LegalEntityId, "Concepción", owner.UserId), Token)).Id;
        }
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var worker = await Register(services, identity);
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, owner.UserId);
            await scope.ServiceProvider.GetRequiredService<GmailDesignation>().IssueAsync(owner.TenantId, owner.UserId,
                new(Guid.NewGuid(), identity.Email, TenantRole.Cashier, [owner.BranchId, secondBranch],
                    [new(DayOfWeek.Monday, new(22, 0), new(6, 0), true, owner.BranchId),
                     new(DayOfWeek.Tuesday, new(6, 0), new(8, 0), false, secondBranch)]), Token);
        }
        await Claim(services, owner.TenantId, worker, identity);
        var member = Assert.IsType<Membership>(await WorkerAsync(owner.TenantId, worker));
        var duringFirst = new DateTimeOffset(2026, 10, 6, 10, 0, 0, TimeSpan.Zero);
        foreach (var branch in new[] { owner.BranchId, secondBranch })
        {
            await using var scope = services.CreateAsyncScope();
            var snapshot = await scope.ServiceProvider.GetRequiredService<IOperationalAccessReader>().ReadAsync(worker, owner.TenantId, branch, Token);
            Assert.Equal(branch, Assert.Single(snapshot.Schedule).BranchId);
            var access = EvaluateOperationalAccess.Evaluate(worker, owner.TenantId, branch, duringFirst, snapshot);
            Assert.Equal(branch == owner.BranchId, access.IsAllowed);
            if (branch == secondBranch)
            {
                Assert.Equal("access.schedule_denied", access.Code);
                Assert.Equal(duringFirst.AddHours(1), access.Context!.NextScheduleStartsAtUtc);
            }
        }
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, owner.UserId);
            var handler = scope.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>();
            var failure = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
                handler.HandleAsync(new(owner.TenantId, member.Id,
                    [new(DayOfWeek.Monday, new(22, 0), new(6, 0), true, owner.BranchId),
                     new(DayOfWeek.Tuesday, new(4, 0), new(8, 0), false, owner.BranchId)], owner.UserId, [owner.BranchId]), Token));
            Assert.Equal(ApplicationErrors.InvalidRequest, failure.Error);
        }
        await using var verification = fixture.CreateContext(owner.TenantId);
        Assert.Equal(2, await verification.MembershipBranches.CountAsync(row => row.MembershipId == member.Id, Token));
        Assert.Equal(new TimeOnly(6, 0), (await verification.WorkSchedules.SingleAsync(
            row => row.MembershipId == member.Id && row.BranchId == secondBranch, Token)).StartTime);
        Assert.Equal(2, await verification.AuditLogs.CountAsync(row => row.EntityId == member.Id &&
            (row.Action == AuditAction.MembershipBranchesReplaced || row.Action == AuditAction.MembershipScheduleReplaced), Token));
        // Keep this shared fixture eligible for the independent historical rollback test.
        await using var cleanup = services.CreateAsyncScope();
        SetActor(cleanup.ServiceProvider, owner.UserId);
        await cleanup.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(new(owner.TenantId, member.Id,
            [new(DayOfWeek.Monday, new(22, 0), new(6, 0), true, owner.BranchId)], owner.UserId, [owner.BranchId]), Token);
    }

    [Fact]
    public async Task WeeklyScheduleGuardRejectsForeignTargetsAndKeepsActorAuthorizationAtApplicationBoundary()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var owner = await CreateOwner(seed);
        var outsider = await CreateOwner(seed);
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var worker = await Register(services, identity);
        await Issue(services, owner, identity.Email, Guid.NewGuid());
        await Claim(services, owner.TenantId, worker, identity);
        var active = Assert.IsType<Membership>(await WorkerAsync(owner.TenantId, worker));

        foreach (var (session, targetTenant, target, requestedActor, code) in new[]
        {
            (outsider.UserId, owner.TenantId, active.Id, outsider.UserId, "access.membership_missing"),
            (worker, owner.TenantId, active.Id, worker, "access.branch_required"),
            (owner.UserId, owner.TenantId, active.Id, outsider.UserId, "access.actor_mismatch"),
            (outsider.UserId, outsider.TenantId, active.Id, outsider.UserId, "membership.not_found"),
        })
        {
            await using var scope = services.CreateAsyncScope();
            SetActor(scope.ServiceProvider, session);
            var handler = scope.ServiceProvider.GetRequiredService<ReplaceWorkScheduleHandler>();
            var failure = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
                handler.HandleAsync(new(targetTenant, target, [new(DayOfWeek.Monday, new(1, 0), new(3, 0))], requestedActor), Token));
            Assert.Equal(code, failure.Error.Code);
        }

        foreach (var (actor, code) in new[] { (outsider.UserId, "access.membership_missing"), (worker, "access.branch_required") })
        {
            await using var directoryScope = services.CreateAsyncScope();
            SetActor(directoryScope.ServiceProvider, actor);
            var directory = directoryScope.ServiceProvider.GetRequiredService<EmployeeDirectoryQueries>();
            var gmail = directoryScope.ServiceProvider.GetRequiredService<GmailDesignation>();
            var read = await Assert.ThrowsAsync<ApplicationErrorException>(() => directory.HandleAsync(owner.TenantId, 0, 1, Token, active.Id));
            Assert.Equal(code, read.Error.Code);
            var probe = await Assert.ThrowsAsync<ApplicationErrorException>(() => gmail.IssueAsync(owner.TenantId, actor,
                new(Guid.NewGuid(), identity.Email, TenantRole.Cashier, [owner.BranchId],
                    [new(DayOfWeek.Monday, new(1, 0), new(3, 0))]), Token));
            Assert.Equal(code, probe.Error.Code);
        }
        await using (var directoryScope = services.CreateAsyncScope())
        {
            SetActor(directoryScope.ServiceProvider, outsider.UserId);
            var directory = directoryScope.ServiceProvider.GetRequiredService<EmployeeDirectoryQueries>();
            Assert.Empty(await directory.HandleAsync(outsider.TenantId, 0, 1, Token, active.Id));
        }

        await using var foreignDatabaseScope = fixture.CreateContext(outsider.TenantId);
        var rejected = await Assert.ThrowsAsync<PostgresException>(() => foreignDatabaseScope.Database.SqlQuery<bool>($"""
            SELECT public.medipos_weekly_schedule_conflict({outsider.UserId}, {active.Id},
                NULL::text, '[]'::jsonb, {IdentityAccessTestSetup.Now}) AS "Value"
            """).SingleAsync(Token));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, rejected.SqlState);
        Assert.Empty(await foreignDatabaseScope.WorkSchedules.Where(row => row.MembershipId == active.Id).ToListAsync(Token));

        await using var ownDatabaseScope = fixture.CreateContext(owner.TenantId);
        var rejectedPendingActor = await Assert.ThrowsAsync<PostgresException>(() => ownDatabaseScope.Database.SqlQuery<bool>($"""
            SELECT public.medipos_weekly_schedule_conflict({outsider.UserId}, NULL::uuid,
                {identity.Email}, '[]'::jsonb, {IdentityAccessTestSetup.Now}) AS "Value"
            """).SingleAsync(Token));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, rejectedPendingActor.SqlState);
        var original = await ownDatabaseScope.WorkSchedules.SingleAsync(row => row.MembershipId == active.Id, Token);
        Assert.Equal((DayOfWeek.Sunday, new TimeOnly(22, 0), new TimeOnly(2, 0)), (original.DayOfWeek, original.StartTime, original.EndTime));
        foreach (var actor in new[] { outsider.UserId, worker })
        {
            var denied = await Assert.ThrowsAsync<PostgresException>(() => ownDatabaseScope.Database.SqlQuery<bool>($"""
                SELECT public.medipos_weekly_schedule_conflict({actor}, {active.Id},
                    NULL::text, '[]'::jsonb, {IdentityAccessTestSetup.Now}) AS "Value"
                """).SingleAsync(Token));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        }
        Assert.False(await ownDatabaseScope.Database.SqlQueryRaw<bool>("""
            SELECT has_function_privilege(current_user,
                'public.medipos_match_weekly_schedule(uuid,uuid,text,jsonb,timestamptz)', 'EXECUTE') AS "Value"
            """).SingleAsync(Token));

        Assert.True(await ownDatabaseScope.Database.SqlQueryRaw<bool>("""
            SELECT p.prosecdef AND r.rolname = 'medipos_schedule_guard' AND NOT r.rolcanlogin
              AND NOT r.rolbypassrls AND NOT r.rolsuper AND NOT r.rolcreaterole
              AND NOT pg_has_role(current_user, r.oid, 'MEMBER')
              AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) a
                WHERE a.privilege_type = 'EXECUTE' AND a.grantee NOT IN (r.oid, (SELECT oid FROM pg_roles WHERE rolname = current_user)))
              AND has_function_privilege(current_user, p.oid, 'EXECUTE')
              AND NOT has_table_privilege(r.oid, 'public.work_schedules', 'SELECT')
              AND NOT has_any_column_privilege(r.oid, 'public.work_schedules', 'UPDATE')
              AND (SELECT count(*) = 3 FROM pg_class WHERE oid IN ('public.memberships'::regclass,
                   'public.work_schedules'::regclass, 'public.gmail_employee_designations'::regclass)
                   AND relrowsecurity AND relforcerowsecurity) AS "Value"
            FROM pg_proc p JOIN pg_roles r ON r.oid = p.proowner
            WHERE p.oid = 'public.medipos_weekly_schedule_conflict(uuid,uuid,text,jsonb,timestamptz)'::regprocedure
            """).SingleAsync(Token));
    }

    [Fact]
    public async Task WeeklyScheduleMigrationPreservesPopulatedDataAndScopedAccessAfterRollback()
    {
        const string withGuard = "20261227090000_GuardWeeklyScheduleConflicts";
        const string branchSchedules = "20261228090000_BindWorkerSchedulesToBranches";
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var services = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);
        var owner = await CreateOwner(seed);
        var identity = new VerifiedGoogleIdentity(Guid.NewGuid().ToString("N"), $"{Guid.NewGuid():N}@gmail.com", "Fixture", true);
        var worker = await Register(services, identity);
        await Issue(services, owner, identity.Email, Guid.NewGuid());
        await Claim(services, owner.TenantId, worker, identity);
        var member = (await WorkerAsync(owner.TenantId, worker))!;
        Guid secondBranch;
        await using (var scope = services.CreateAsyncScope())
        {
            SetActor(scope.ServiceProvider, owner.UserId);
            var first = (await scope.ServiceProvider.GetRequiredService<IBranchesStore>().FindBranchAsync(owner.TenantId, owner.BranchId, Token))!;
            secondBranch = (await scope.ServiceProvider.GetRequiredService<CreateBranchHandler>()
                .HandleAsync(new(owner.TenantId, first.LegalEntityId, "Sede adicional", owner.UserId), Token)).Id;
        }
        await using var admin = fixture.CreateConstraintContext();
        var migrator = admin.GetService<IMigrator>();

        Task<string> ReadWindowAsync() => admin.Database.SqlQuery<string>($"""
            SELECT (id::text || '/' || day_of_week || '/' || start_time || '/' || end_time) AS "Value"
            FROM public.work_schedules WHERE tenant_id = {owner.TenantId} AND membership_id = {member.Id}
            """).SingleAsync(Token);

        var original = await ReadWindowAsync();
        await migrator.MigrateAsync(withGuard, Token);
        try
        {
            Assert.Equal(withGuard, (await admin.Database.GetAppliedMigrationsAsync(Token)).Last());
            Assert.Equal(original, await ReadWindowAsync());
            Assert.True(await admin.Database.SqlQueryRaw<bool>(
                """SELECT to_regprocedure('public.medipos_owner_designation_schedule_conflict(uuid,text,jsonb,timestamptz)') IS NULL AS "Value" """)
                .SingleAsync(Token));
            await admin.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.membership_branches (tenant_id, membership_id, branch_id)
                VALUES ({owner.TenantId}, {member.Id}, {secondBranch})
                """, Token);
            try
            {
                var blocked = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(branchSchedules, Token));
                Assert.Equal("Worker schedules require explicit branch assignment before upgrade", blocked.MessageText);
                Assert.Equal(withGuard, (await admin.Database.GetAppliedMigrationsAsync(Token)).Last());
                Assert.Equal(original, await ReadWindowAsync());
            }
            finally
            {
                await admin.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM public.membership_branches
                    WHERE tenant_id = {owner.TenantId} AND membership_id = {member.Id} AND branch_id = {secondBranch}
                    """, Token);
            }
        }
        finally
        {
            await migrator.MigrateAsync(branchSchedules, Token);
            await admin.Database.ExecuteSqlRawAsync("""
                GRANT EXECUTE ON FUNCTION public.medipos_weekly_schedule_conflict(uuid, uuid, text, jsonb, timestamptz) TO medipos_test_runtime;
                GRANT EXECUTE ON FUNCTION public.medipos_owner_designation_schedule_conflict(uuid, text, jsonb, timestamptz) TO medipos_test_runtime;
                """, Token);
        }

        Assert.Equal(branchSchedules, (await admin.Database.GetAppliedMigrationsAsync(Token)).Last());
        Assert.Equal(original, await ReadWindowAsync());
        Assert.True(await admin.Database.SqlQueryRaw<bool>("""
            SELECT p.prosecdef AND NOT r.rolcanlogin AND NOT r.rolbypassrls AND NOT r.rolsuper
              AND NOT pg_has_role('medipos_test_runtime', r.oid, 'MEMBER')
              AND NOT EXISTS (SELECT FROM aclexplode(p.proacl) a WHERE a.grantee = 0 AND a.privilege_type = 'EXECUTE')
              AND has_function_privilege('medipos_test_runtime', p.oid, 'EXECUTE')
              AND (SELECT relrowsecurity AND relforcerowsecurity FROM pg_class WHERE oid = 'public.work_schedules'::regclass) AS "Value"
            FROM pg_proc p JOIN pg_roles r ON r.oid = p.proowner
            WHERE p.oid = 'public.medipos_owner_designation_schedule_conflict(uuid,text,jsonb,timestamptz)'::regprocedure
            """).SingleAsync(Token));
        await using var runtime = fixture.CreateContext(owner.TenantId);
        Assert.Equal(owner.BranchId, (await runtime.WorkSchedules.SingleAsync(row => row.MembershipId == member.Id, Token)).BranchId);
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
