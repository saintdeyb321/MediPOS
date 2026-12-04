using System.Data.Common;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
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
using Npgsql;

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
        var provision = await script.ReadToEndAsync(Token);
        await admin.Database.ExecuteSqlRawAsync(provision, Token);
        await admin.Database.ExecuteSqlRawAsync(
            "GRANT EXECUTE ON FUNCTION public.platform_global_overview(timestamptz,text[]) TO medipos_test_runtime", Token);
        await admin.Database.ExecuteSqlRawAsync(provision, Token);
        using var directoryScript = new StreamReader(typeof(PlatformDirectoryPersistenceTests).Assembly.GetManifestResourceStream("platform-directory-search.sql")!);
        await admin.Database.ExecuteSqlRawAsync(await directoryScript.ReadToEndAsync(Token), Token);
        await using var identity = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System);
        await using var seedScope = identity.CreateAsyncScope();
        var actor = (await IdentityAccessTestSetup.CreateUserAsync(seedScope.ServiceProvider)).Id;
        var owner = (await IdentityAccessTestSetup.CreateUserAsync(seedScope.ServiceProvider)).Id;
        await using var services = Services(actor);
        await using var runtime = fixture.CreateContext();
        await using (var transaction = await runtime.Database.BeginTransactionAsync(Token))
        {
            await runtime.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('medipos.platform_actor_id', {actor.ToString("D")}, true)", Token);
            var forbidden = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
                runtime.Database.ExecuteSqlRawAsync("SELECT * FROM public.platform_global_overview(now(), ARRAY['trial'])", Token));
            Assert.Equal("42501", forbidden.SqlState);
        }
        await using (var transaction = await runtime.Database.BeginTransactionAsync(Token))
        {
            await runtime.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('medipos.platform_actor_id', {actor.ToString("D")}, true)", Token);
            var forbidden = await Assert.ThrowsAsync<PostgresException>(() => runtime.Database.ExecuteSqlRawAsync(
                "SELECT * FROM public.platform_directory_search('%synthetic%',null,now(),ARRAY['trial'],null,20,'all')", Token));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, forbidden.SqlState);
        }
        Assert.False(await runtime.Database.SqlQuery<bool>($"SELECT pg_has_role(session_user, 'medipos_platform_overview', 'MEMBER') AS \"Value\"").SingleAsync(Token));
        Assert.False(await runtime.Database.SqlQuery<bool>($"SELECT pg_has_role(session_user, 'medipos_platform_overview_reader', 'MEMBER') AS \"Value\"").SingleAsync(Token));
        Assert.Equal(0, await runtime.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM public.licenses").SingleAsync(Token));

        var clock = DateTimeOffset.UtcNow;
        var baseline = await ReadOverviewAsync(admin, clock.AddMinutes(15));
        for (var index = 0; index < 21; index++)
            await Create(services, actor, Guid.NewGuid(), expiresAt: clock.AddDays(5));
        var pending = await Create(services, actor, Guid.NewGuid(), "synthetic-overview@example.invalid");
        var assigned = await Create(services, actor, Guid.NewGuid());
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<CreateMembershipHandler>().BootstrapOwnerAsync(assigned.TenantId, owner, actor, Token);
        var suspended = await Create(services, actor, Guid.NewGuid());
        await using (var scope = services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<MediPOS.Application.Modules.TenancyLicensing.SuspendLicense.SuspendLicenseHandler>()
                .HandleAsync(new(suspended.TenantId, suspended.LicenseId, actor), Token);
        await Create(services, actor, Guid.NewGuid(), expiresAt: clock.AddDays(-2));

        var summary = await ReadOverviewAsync(admin, clock.AddMinutes(15));
        Assert.Equal(baseline.TotalTenants + 25, summary.TotalTenants);
        Assert.Equal(baseline.CurrentLicenses + 23, summary.CurrentLicenses);
        Assert.Equal(baseline.ExpiringLicenses + 21, summary.ExpiringLicenses);
        Assert.Equal(baseline.ExpiredLicenses + 1, summary.ExpiredLicenses);
        Assert.Equal(baseline.PendingOwners + 1, summary.PendingOwners);
        Assert.Equal(baseline.TenantsWithActiveOwner + 1, summary.TenantsWithActiveOwner);
        await using var search = await admin.Database.BeginTransactionAsync(Token);
        await admin.Database.ExecuteSqlRawAsync("SET LOCAL SESSION AUTHORIZATION medipos_platform_overview_reader", Token);
        const string emailPattern = "%synthetic-overview@example.invalid%";
        Assert.False(await admin.Database.SqlQuery<bool>($"""
            SELECT has_column_privilege(session_user, 'public.users', 'email', 'SELECT') AS "Value"
            """).SingleAsync(Token));
        var page = await admin.Database.SqlQuery<Guid>($"""
            SELECT tenant_id AS "Value" FROM public.platform_directory_search({emailPattern},null,{clock},ARRAY['trial'],null,1,'owners')
            """).ToListAsync(Token);
        Assert.Equal(pending.TenantId, Assert.Single(page));
        Assert.Contains(pending.TenantId, await admin.Database.SqlQuery<Guid>($"""
            SELECT tenant_id AS "Value" FROM public.platform_directory_search(NULL,NULL,{clock},ARRAY['trial'],null,100,'owners')
            """).ToListAsync(Token));
        Assert.Empty(await admin.Database.SqlQuery<Guid>($"""
            SELECT tenant_id AS "Value" FROM public.platform_directory_search('%synthetic-overview@example.invalid%',null,{clock},ARRAY['trial'],null,1,'invalid')
            """).ToListAsync(Token));
        Assert.Empty(await admin.Database.SqlQuery<Guid>($"""
            SELECT tenant_id AS "Value" FROM public.platform_directory_search({emailPattern},null,{clock},ARRAY['trial'],{pending.TenantId},1,'owners')
            """).ToListAsync(Token));
        await search.RollbackAsync(Token);
    }

    [Fact]
    public async Task DedicatedOverviewReaderUsesVerifiedTlsAndNoPlatformGuc()
    {
        var now = DateTimeOffset.UtcNow;
        using var caKey = RSA.Create(2048);
        var caRequest = new CertificateRequest("CN=MediPOS Synthetic PostgreSQL CA", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        caRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        caRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        using var issuer = caRequest.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(1));
        using var key = RSA.Create(2048);
        var certificateRequest = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        certificateRequest.CertificateExtensions.Add(names.Build());
        certificateRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        using var certificate = certificateRequest.Create(issuer, now.AddMinutes(-2), now.AddMinutes(30), RandomNumberGenerator.GetBytes(16));
        var directory = Directory.CreateTempSubdirectory("medipos-platform-tls-test-");
        var publicCertificate = Path.Combine(directory.FullName, "ca.pem");
        var certificatePem = certificate.ExportCertificatePem();
        await File.WriteAllTextAsync(publicCertificate, issuer.ExportCertificatePem(), Token);
        try
        {
            await using var pg = new PostgreSqlFixture();
            await pg.StartForPlatformTlsAsync(certificatePem, key.ExportPkcs8PrivateKeyPem());
            await using var admin = pg.CreateConstraintContext();
            using var script = new StreamReader(typeof(PlatformDirectoryPersistenceTests).Assembly.GetManifestResourceStream("platform-global-overview.sql")!);
            await admin.Database.ExecuteSqlRawAsync(await script.ReadToEndAsync(Token), Token);
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            await using var connection = new NpgsqlConnection(admin.Database.GetConnectionString());
            await connection.OpenAsync(Token);
            // The role exists only in this disposable database cluster.
            await using (var provision = new NpgsqlCommand(
                "ALTER ROLE medipos_platform_overview_reader LOGIN PASSWORD '" + password + "'", connection))
                await provision.ExecuteNonQueryAsync(Token);
            var options = new NpgsqlConnectionStringBuilder(pg.ConnectionString)
            {
                Username = "medipos_platform_overview_reader",
                Password = password,
                Pooling = false,
                SslMode = SslMode.VerifyFull,
                RootCertificate = publicCertificate
            };

            await using var reader = new NpgsqlConnection(options.ConnectionString);
            await reader.OpenAsync(Token);
            await using (var check = new NpgsqlCommand("""
                SELECT session_user='medipos_platform_overview_reader' AND ssl FROM pg_stat_ssl WHERE pid=pg_backend_pid()
                """, reader))
                Assert.True(Assert.IsType<bool>(await check.ExecuteScalarAsync(Token)));
            await using (var summary = new NpgsqlCommand("""
                SELECT count(*) FROM public.platform_global_overview(now(), ARRAY['trial','active','grace'])
                """, reader))
                Assert.Equal(1L, Assert.IsType<long>(await summary.ExecuteScalarAsync(Token)));
            await using (var denied = new NpgsqlCommand("SELECT status FROM public.licenses", reader))
                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege,
                    (await Assert.ThrowsAsync<PostgresException>(() => denied.ExecuteScalarAsync(Token))).SqlState);

            using var wrongKey = RSA.Create(2048);
            var wrongRequest = new CertificateRequest("CN=wrong-root", wrongKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var wrongRoot = wrongRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
            var wrongPath = Path.Combine(directory.FullName, "wrong-ca.pem");
            await File.WriteAllTextAsync(wrongPath, wrongRoot.ExportCertificatePem(), Token);
            options.RootCertificate = wrongPath;
            await using var wrongReader = new NpgsqlConnection(options.ConnectionString);
            await Assert.ThrowsAsync<NpgsqlException>(() => wrongReader.OpenAsync(Token));
        }
        finally
        {
            File.Delete(publicCertificate);
            File.Delete(Path.Combine(directory.FullName, "wrong-ca.pem"));
            directory.Delete();
        }
    }

    private static async Task<PlatformOverview> ReadOverviewAsync(MediPosDbContext admin, DateTimeOffset clock)
    {
        await using var transaction = await admin.Database.BeginTransactionAsync(Token);
        await admin.Database.ExecuteSqlRawAsync("SET LOCAL SESSION AUTHORIZATION medipos_platform_overview_reader", Token);
        Assert.False(await admin.Database.SqlQuery<bool>($"SELECT has_column_privilege(session_user, 'public.licenses', 'status', 'SELECT') AS \"Value\"").SingleAsync(Token));
        var result = await admin.Database.SqlQuery<PlatformOverview>(
            $"SELECT * FROM public.platform_global_overview({clock}, ARRAY['trial','active','grace'])").SingleAsync(Token);
        await transaction.RollbackAsync(Token);
        return result;
    }

    private static async Task<LicenseDetails> Create(ServiceProvider services, Guid actor, Guid key, string? ownerEmail = null,
        string tradingName = "Synthetic QA directory tenant", DateTimeOffset? expiresAt = null)
    {
        await using var scope = services.CreateAsyncScope(); var now = DateTimeOffset.UtcNow;
        return (await scope.ServiceProvider.GetRequiredService<CreateTenantIdempotentlyHandler>().HandleAsync(
            new(tradingName, expiresAt is { } end && end < now ? end.AddDays(-7) : now, expiresAt ?? now.AddDays(30), 2, LicenseStatus.Trial, actor, ownerEmail), key, Token)).License;
    }

    private ServiceProvider Services(Guid actor, DirectoryReads? meter = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:MediPosDatabase"] = fixture.ConnectionString }).Build();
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
