using System.Data.Common;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Application.Modules.TenancyLicensing.CreateTenant;
using MediPOS.Application.Tenancy;
using MediPOS.Domain.Modules.TenancyLicensing;
using MediPOS.Infrastructure;
using MediPOS.Infrastructure.Persistence;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediPOS.IntegrationTests.Modules.TenancyLicensing;

// Prepared external PostgreSQL evidence. Authentication ports are synthetic; Google/Chrome QA remains separate.
[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class PlatformDirectoryPersistenceTests(PostgreSqlFixture fixture)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DirectoryUsesRestrictedRuntimeAndSelectedTenantWhileReceiptsRemainOperatorOwnedAndReadOnly()
    {
        await using var identityServices = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System);
        Guid actor; Guid other; Guid owner;
        await using (var scope = identityServices.CreateAsyncScope())
        {
            actor = (await IdentityAccessTestSetup.CreateUserAsync(scope.ServiceProvider)).Id;
            other = (await IdentityAccessTestSetup.CreateUserAsync(scope.ServiceProvider)).Id;
            owner = (await IdentityAccessTestSetup.CreateUserAsync(scope.ServiceProvider)).Id;
        }
        await using var services = Services(actor); var key = Guid.NewGuid();
        var first = await Create(services, actor, key); var second = await Create(services, actor, Guid.NewGuid());
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<CreateMembershipHandler>().BootstrapOwnerAsync(first.TenantId, owner, actor, Token);
        await using (var scope = services.CreateAsyncScope())
        {
            var queries = scope.ServiceProvider.GetRequiredService<PlatformDirectoryQueries>();
            var lower = first.TenantId.CompareTo(second.TenantId) < 0 ? first.TenantId : second.TenantId;
            var upper = lower == first.TenantId ? second.TenantId : first.TenantId;
            var page = await queries.TenantsAsync(lower, 1, Token);
            Assert.Single(page.Items); Assert.True(page.Items[0].TenantId.CompareTo(lower) > 0); Assert.True(page.Items[0].TenantId.CompareTo(upper) <= 0);
            var receipt = await queries.CreationResultAsync(key, Token);
            Assert.Equal(first.TenantId, receipt.TenantId); Assert.Equal(first.LicenseId, receipt.LicenseId);
            var context = scope.ServiceProvider.GetRequiredService<MediPosDbContext>();
            Assert.True(await context.Database.SqlQueryRaw<bool>("SELECT coalesce(current_setting('medipos.platform_actor_id',true),'')='' AS \"Value\"").SingleAsync(Token));
            // An unscoped raw SELECT cannot reuse the actor from the receipt transaction.
            Assert.Equal(0, await context.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM platform_tenant_creation_requests").SingleAsync(Token));
        }
        await using (var scope = services.CreateAsyncScope())
        {
            var queries = scope.ServiceProvider.GetRequiredService<PlatformDirectoryQueries>();
            var details = await queries.TenantAsync(first.TenantId, Token); Assert.Equal(owner, details.InitialOwnerUserId);
            var context = scope.ServiceProvider.GetRequiredService<MediPosDbContext>();
            Assert.Empty(await context.Licenses.IgnoreQueryFilters().Where(l => l.TenantId == second.TenantId).ToListAsync(Token));
            var registered = await queries.GoogleIdentityAsync(owner, Token); Assert.Equal(owner, registered.UserId);
            var categories = await scope.ServiceProvider.GetRequiredService<PlatformCategoryQueries>().ReadAsync(3, Token);
            var expectedCategories = await context.Categories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Id).Take(3).Select(c => c.Id).ToListAsync(Token);
            Assert.Equal(expectedCategories, categories.Select(c => c.Id));
        }
        await using var otherServices = Services(other);
        await using (var scope = otherServices.CreateAsyncScope())
        {
            var denied = await Assert.ThrowsAsync<ApplicationErrorException>(() => scope.ServiceProvider.GetRequiredService<PlatformDirectoryQueries>().CreationResultAsync(key, Token));
            Assert.Equal("platform.request_not_found", denied.Error.Code);
        }
    }

    [Fact]
    public async Task PageWithMultipleTenantsUsesIndependentScopesAndDoesNotCarryPlatformOrTenantAuthorityIntoTheDirectoryRoot()
    {
        await using var identityServices = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System);
        Guid actor; Guid owner;
        await using (var identityScope = identityServices.CreateAsyncScope())
        {
            actor = (await IdentityAccessTestSetup.CreateUserAsync(identityScope.ServiceProvider)).Id;
            owner = (await IdentityAccessTestSetup.CreateUserAsync(identityScope.ServiceProvider)).Id;
        }
        var meter = new DirectoryReads();
        await using var services = Services(actor, meter);
        const string email = "synthetic.directory-owner@example.invalid";
        var pending = await Create(services, actor, Guid.NewGuid(), email);
        var assigned = await Create(services, actor, Guid.NewGuid());
        await using (var bootstrap = services.CreateAsyncScope())
            await bootstrap.ServiceProvider.GetRequiredService<CreateMembershipHandler>().BootstrapOwnerAsync(assigned.TenantId, owner, actor, Token);
        var expected = new HashSet<Guid> { pending.TenantId, assigned.TenantId };
        for (var index = 0; index < 19; index++)
            expected.Add((await Create(services, actor, Guid.NewGuid())).TenantId);

        await using var pageScope = services.CreateAsyncScope();
        var queries = pageScope.ServiceProvider.GetRequiredService<PlatformDirectoryQueries>();
        var ctx = pageScope.ServiceProvider.GetRequiredService<MediPosDbContext>();
        var smallest = expected.Min();
        var lower = await ctx.Tenants.AsNoTracking().Where(tenant => tenant.Id.CompareTo(smallest) < 0)
            .OrderByDescending(tenant => tenant.Id).Select(tenant => (Guid?)tenant.Id).FirstOrDefaultAsync(Token);
        meter.Count = 0;
        var first = await queries.TenantsAsync(lower, 20, Token);
        AssertSelectBudget(first, meter.Count);
        Assert.Equal(20, first.Items.Count);
        Assert.Equal(first.Items[^1].TenantId, first.NextAfterTenantId);
        meter.Count = 0;
        var next = await queries.TenantsAsync(first.NextAfterTenantId, 20, Token);
        AssertSelectBudget(next, meter.Count);
        meter.Count = 0;
        var single = await queries.TenantsAsync(lower, 1, Token);
        AssertSelectBudget(single, meter.Count);
        Assert.Equal(first.Items[0].TenantId, Assert.Single(single.Items).TenantId);
        meter.Count = 0;
        var empty = await queries.TenantsAsync(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"), 20, Token);
        Assert.Empty(empty.Items);
        AssertSelectBudget(empty, meter.Count);
        var rows = first.Items.Concat(next.Items).Where(row => expected.Contains(row.TenantId)).ToList();
        Assert.Equal(21, rows.Count);
        var pendingRow = Assert.Single(rows, row => row.TenantId == pending.TenantId);
        Assert.NotNull(pendingRow.Administration);
        Assert.Equal("pending", pendingRow.Administration.OwnerStatus);
        Assert.Equal(email, pendingRow.Administration.OwnerEmail);
        Assert.NotNull(pendingRow.Administration.StartsAt);
        Assert.NotNull(pendingRow.Administration.OwnerAssignedAt);
        Assert.Equal("active", Assert.Single(rows, row => row.TenantId == assigned.TenantId).Administration?.OwnerStatus);
        Assert.Null(pageScope.ServiceProvider.GetRequiredService<ITenantDataContext>().TenantId);
        Assert.Empty(await ctx.Licenses.IgnoreQueryFilters().Where(license => expected.Contains(license.TenantId)).ToListAsync(Token));
    }

    [Fact]
    public async Task WholeDirectoryNameSearchFiltersBeforePagingAndTreatsPatternCharactersLiterally()
    {
        await using var identityServices = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System);
        await using var identityScope = identityServices.CreateAsyncScope();
        var actor = (await IdentityAccessTestSetup.CreateUserAsync(identityScope.ServiceProvider)).Id;
        await using var services = Services(actor);
        var prefix = "QA-" + Guid.NewGuid().ToString("N");
        var unfiltered = await Create(services, actor, Guid.NewGuid(), tradingName: prefix + " plain");
        var match = await Create(services, actor, Guid.NewGuid(), tradingName: prefix + " %_!");
        await using var scope = services.CreateAsyncScope();
        var queries = scope.ServiceProvider.GetRequiredService<PlatformDirectoryQueries>();
        var page = await queries.TenantsAsync(null, 1, Token, prefix.ToLowerInvariant() + " %_!");
        var row = Assert.Single(page.Items);
        Assert.Equal(match.TenantId, row.TenantId);
        Assert.NotEqual(unfiltered.TenantId, row.TenantId);
        Assert.Null(page.NextAfterTenantId);
        Assert.Equal("current", row.Administration?.Validity);
        Assert.NotNull(page.EvaluatedAt);
        Assert.Null(page.TotalTenants);
        var overview = await queries.TenantsAsync(null, 1, Token, overview: true);
        Assert.True(overview.TotalTenants >= 2);
        Assert.Single(overview.Items);
        Assert.Null(scope.ServiceProvider.GetRequiredService<ITenantDataContext>().TenantId);
    }

    [Fact]
    public async Task GlobalOverviewCountsOutsideFirstPageUnderRestrictedRuntime()
    {
        await using var admin = fixture.CreateConstraintContext();
        using var script = new StreamReader(typeof(PlatformDirectoryPersistenceTests).Assembly.GetManifestResourceStream("platform-global-overview.sql")!);
        var sql = (await script.ReadToEndAsync(Token)).Replace(":\"runtime_role\"", "medipos_test_runtime", StringComparison.Ordinal);
        await admin.Database.ExecuteSqlRawAsync(sql, Token);
        await using var identity = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System);
        await using var seedScope = identity.CreateAsyncScope();
        var actor = (await IdentityAccessTestSetup.CreateUserAsync(seedScope.ServiceProvider)).Id;
        var owner = (await IdentityAccessTestSetup.CreateUserAsync(seedScope.ServiceProvider)).Id;
        var meter = new DirectoryReads();
        await using var services = Services(actor, meter, overview: true);
        await using var read = services.CreateAsyncScope();
        var db = read.ServiceProvider.GetRequiredService<MediPosDbContext>();
        Assert.Equal(0, await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM public.platform_global_overview(now(), ARRAY['trial'])").SingleAsync(Token));
        Assert.Equal(0, await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM public.licenses").SingleAsync(Token));
        var queries = read.ServiceProvider.GetRequiredService<PlatformDirectoryQueries>();
        var baseline = Assert.IsType<PlatformOverview>((await queries.TenantsAsync(null, 20, Token, overview: true)).Overview);
        var expiresSoon = DateTimeOffset.UtcNow.AddDays(5);
        for (var index = 0; index < 21; index++)
            await Create(services, actor, Guid.NewGuid(), expiresAt: expiresSoon);
        var pending = await Create(services, actor, Guid.NewGuid(), "synthetic-overview@example.invalid");
        var assigned = await Create(services, actor, Guid.NewGuid());
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<CreateMembershipHandler>().BootstrapOwnerAsync(assigned.TenantId, owner, actor, Token);
        var suspended = await Create(services, actor, Guid.NewGuid());
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<MediPOS.Application.Modules.TenancyLicensing.SuspendLicense.SuspendLicenseHandler>()
                .HandleAsync(new(suspended.TenantId, suspended.LicenseId, actor), Token);
        await Create(services, actor, Guid.NewGuid(), expiresAt: DateTimeOffset.UtcNow.AddDays(-2));
        meter.Count = 0;
        var page = await queries.TenantsAsync(null, 20, Token, overview: true);
        Assert.Equal(20, page.Items.Count);
        Assert.NotNull(page.NextAfterTenantId);
        Assert.NotEqual(Guid.Empty, pending.TenantId);
        var summary = Assert.IsType<PlatformOverview>(page.Overview);
        Assert.Equal(baseline.TotalTenants + 25, summary.TotalTenants);
        Assert.Equal(baseline.CurrentLicenses + 23, summary.CurrentLicenses);
        Assert.Equal(baseline.ExpiringLicenses + 21, summary.ExpiringLicenses);
        Assert.Equal(baseline.ExpiredLicenses + 1, summary.ExpiredLicenses);
        Assert.Equal(baseline.PendingOwners + 1, summary.PendingOwners);
        Assert.Equal(baseline.TenantsWithActiveOwner + 1, summary.TenantsWithActiveOwner);
        AssertSelectBudget(page, meter.Count - 1);
        Assert.Null(read.ServiceProvider.GetRequiredService<ITenantDataContext>().TenantId);
        Assert.Equal(0, await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM public.platform_global_overview(now(), ARRAY['trial'])").SingleAsync(Token));
    }

    private static async Task<LicenseDetails> Create(ServiceProvider services, Guid actor, Guid key, string? ownerEmail = null,
        string tradingName = "Synthetic QA directory tenant", DateTimeOffset? expiresAt = null)
    {
        await using var scope = services.CreateAsyncScope(); var now = DateTimeOffset.UtcNow;
        return (await scope.ServiceProvider.GetRequiredService<CreateTenantIdempotentlyHandler>().HandleAsync(
            new(tradingName, expiresAt is { } end && end < now ? end.AddDays(-7) : now, expiresAt ?? now.AddDays(30), 2, LicenseStatus.Trial, actor, ownerEmail), key, Token)).License;
    }

    private ServiceProvider Services(Guid actor, DirectoryReads? meter = null, bool overview = false)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MediPosDatabase"] = fixture.ConnectionString, ["PlatformApi:GlobalOverview"] = overview.ToString() }).Build();
        var services = new ServiceCollection(); services.AddSingleton(TimeProvider.System); services.AddInfrastructure(configuration);
        if (meter is not null) services.ConfigureDbContext<MediPosDbContext>(options => options.AddInterceptors(meter));
        services.AddIdentityAuthentication<IdentityAccessTestSetup.TestGoogleIdentitySource, IdentityAccessTestSetup.TestServerSession>();
        services.AddScoped<IPlatformAdministration>(_ => new Approved(actor));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
    private static void AssertSelectBudget(PlatformTenantPage page, int count)
    {
        var withLicense = page.Items.Count(row => row.Administration is not null);
        var withHistoricalOwner = page.Items.Count(row => row.Administration?.OwnerStatus is "active" or "inactive");
        // Count EF SELECTs for the directory, license/Owner projection and invitation lookup.
        // Session initialization, transaction commands and pool operations are outside this counter.
        Assert.Equal(1 + page.Items.Count + withLicense - withHistoricalOwner, count);
    }

    private sealed class DirectoryReads : DbCommandInterceptor
    {
        internal int Count { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }

    private sealed class Approved(Guid actor) : IPlatformAdministration
    { public Task<Guid?> GetAuthorizedActorAsync(CancellationToken token) => Task.FromResult<Guid?>(actor); }
}
