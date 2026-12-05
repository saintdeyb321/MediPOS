using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.IdentityAccess;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.Invitations;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.UpsertGoogleUser;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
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
        Guid intention, TenantRole role = TenantRole.Cashier, Guid? branch = null)
    {
        await using var scope = services.CreateAsyncScope();
        SetActor(scope.ServiceProvider, owner.UserId);
        WorkWindow[] windows = [new(DayOfWeek.Sunday, new(22, 0), new(2, 0), true)];
        return await scope.ServiceProvider.GetRequiredService<GmailDesignation>().IssueAsync(owner.TenantId, owner.UserId,
            new(intention, email, role, [branch ?? owner.BranchId], windows), Token);
    }

    private static async Task Claim(IServiceProvider services, Guid tenant, Guid user, VerifiedGoogleIdentity identity)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GmailDesignation>().ClaimAsync(tenant, user, identity, Token);
    }

    private static void SetActor(IServiceProvider services, Guid actor) =>
        ((IdentityAccessTestSetup.TestServerSession)services.GetRequiredService<IAuthenticatedMediPosUser>()).UserId = actor;
}
