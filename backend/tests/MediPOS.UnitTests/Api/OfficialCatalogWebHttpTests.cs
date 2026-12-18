using System.Net;
using MediPOS.Api.Authentication;
using MediPOS.Application.Modules.Catalog.OfficialImport;
using MediPOS.Application.Modules.Catalog.OfficialRefresh;
using MediPOS.Domain.Modules.Catalog.OfficialRefresh;
using Microsoft.Extensions.DependencyInjection;
using static MediPOS.UnitTests.Api.TenantApiHttpTests;

namespace MediPOS.UnitTests.Api;

[Collection("Observability")]
public sealed class OfficialCatalogWebHttpTests
{
    [Fact]
    public async Task PlatformCatalogIsAbsentByDefault()
    {
        var state = SeedBranch();
        await using var host = await Host(state, platform: true);
        await PlatformLicenseHttpTests.Login(host);
        using var response = await Send(host, "GET", "/platform/official-catalog/sources");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(1_137_511, 403, "official_catalog.source_checksum_unapproved")]
    [InlineData(16_777_217, 413, "platform.body_too_large")]
    public async Task ApprovedWorkbookRouteUsesItsBoundedFileLimit(int bytes, int status, string code)
    {
        var state = SeedBranch();
        await using var host = await Host(state, platform: true, extraConfiguration: config =>
        {
            SetCatalog(config, state.User.Id);
            config["OfficialCatalogWeb:ApprovedInputs:0:OriginalWorkbookSha256"] = new string('1', 64);
        });
        await PlatformLicenseHttpTests.Login(host);
        using var request = Request("POST", "/platform/official-catalog/imports?source=synthetic&version=v1&file=fixture.xlsx", csrf: await host.Csrf());
        request.Headers.ExpectContinue = true;
        request.Content = new ByteArrayContent(new byte[bytes]);
        request.Content.Headers.ContentType = new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        await Problem(response, status, code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlatformAdmissionAndSeparateScopeProtectOfficialCatalog(bool scoped)
    {
        var state = SeedBranch();
        await using var host = await Host(state, platform: true, extraConfiguration: config =>
        {
            SetCatalog(config, scoped ? state.User.Id : Guid.NewGuid());
        });
        const string sources = "/platform/official-catalog/sources";
        using (var anonymous = await Send(host, "GET", sources))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await PlatformLicenseHttpTests.Login(host);
        using (var response = await Send(host, "GET", sources))
        {
            Assert.Equal(scoped ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
            if (scoped)
            {
                Assert.True(response.Headers.CacheControl?.NoStore);
                using var result = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                Assert.Equal("2026-10-03T16:25:00.123456+00:00", result.RootElement.GetProperty("inputs")[0]
                    .GetProperty("sourcePublishedAtUtc").GetString());
            }
        }
        if (scoped)
        {
            using var withoutCsrf = await Send(host, "POST", "/platform/official-catalog/imports?source=synthetic&version=v1&file=fixture.csv");
            await Problem(withoutCsrf, 400, "auth.csrf_invalid");
        }
        using var publisherDenied = await Send(host, "POST", $"/platform/official-catalog/candidates/{Guid.NewGuid():D}/publish",
            new { approvedVersion = 1 }, await host.Csrf());
        Assert.Equal(HttpStatusCode.Forbidden, publisherDenied.StatusCode);
        foreach (var action in new[] { "bulk-approve", "bulk-publish" })
        {
            using var denied = await Send(host, "POST", "/platform/official-catalog/candidates/" + action,
                new { items = new[] { new { candidateId = Guid.NewGuid(), version = 1 } } }, await host.Csrf());
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }
        using var prepareDenied = await Send(host, "POST", "/platform/official-catalog/rows/bulk-prepare",
            new { rowIds = new[] { Guid.NewGuid() } }, await host.Csrf());
        Assert.Equal(HttpStatusCode.Forbidden, prepareDenied.StatusCode);
        if (!scoped)
        {
            using var historyDenied = await Send(host, "GET", "/platform/official-catalog/publications");
            Assert.Equal(HttpStatusCode.Forbidden, historyDenied.StatusCode);
        }
        using var unapprovedReceipt = await Send(host, "GET", "/platform/official-catalog/imports/by-source?source=synthetic&version=unapproved");
        Assert.Equal(HttpStatusCode.Forbidden, unapprovedReceipt.StatusCode);
    }
    [Fact]
    public async Task RefreshRoutesRequireExplicitRoleAndRecheckCsrfBeforeWrites()
    {
        var state = SeedBranch();
        var candidateId = Guid.NewGuid();
        var publicationId = Guid.NewGuid();
        var read = new RefreshReader(candidateId, publicationId);
        await using var host = await Host(state, platform: true,
            configureServices: services => services.AddSingleton<IOfficialCatalogRefreshStore>(read), extraConfiguration: config =>
        {
            SetCatalog(config, state.User.Id);
            config["OfficialCatalogWeb:Reviewers:0"] = state.User.Id.ToString("D");
        });
        string candidate = $"/platform/official-catalog/candidates/{candidateId:D}/refresh";
        string refresh = $"/platform/official-catalog/refreshes/{Guid.NewGuid():D}";
        using (var anonymous = await Send(host, "GET", candidate))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await PlatformLicenseHttpTests.Login(host);
        using (var target = await Json(host, "GET", candidate))
        {
            var document = target.RootElement.GetProperty("target");
            Assert.Equal(publicationId, document.GetProperty("publicationId").GetGuid());
            Assert.Equal("official_catalog.refresh_source_order_unverified", document.GetProperty("blockCode").GetString());
        }
        using (var prepareWithoutCsrf = await Send(host, "POST", candidate))
            await Problem(prepareWithoutCsrf, 400, "auth.csrf_invalid");
        using (var reviewWithoutCsrf = await Send(host, "POST", refresh + "/review"))
            await Problem(reviewWithoutCsrf, 400, "auth.csrf_invalid");
        using (var applyWithoutPublisherScope = await Send(host, "POST", refresh + "/apply",
            new { approvedVersion = 3 }, await host.Csrf()))
            Assert.Equal(HttpStatusCode.Forbidden, applyWithoutPublisherScope.StatusCode);
    }

    [Theory]
    [InlineData("2026-10-03")]
    [InlineData("2026-10-03T16:25:00.1234567Z")]
    [InlineData("2026-10-03T16:25:00-05:00")]
    [InlineData("not-an-instant")]
    public async Task ManifestRejectsAnUnverifiedTimestampRepresentation(string malformed)
    {
        var state = SeedBranch();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var host = await Host(state, platform: true, extraConfiguration: config =>
            {
                SetCatalog(config, state.User.Id);
                config["OfficialCatalogWeb:ApprovedInputs:0:SourcePublishedAtUtc"] = malformed;
            });
        });
        Assert.Contains("approved file versions", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("OfficialCatalogDatabase")]
    [InlineData("OfficialCatalogReviewDatabase")]
    [InlineData("OfficialCatalogPublicationDatabase")]
    public async Task OfficialWebRequiresVerifiedPostgreSqlForEveryDedicatedConnection(string connection)
    {
        var state = SeedBranch();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var host = await Host(state, platform: true, extraConfiguration: config =>
            {
                SetCatalog(config, state.User.Id);
                var key = "ConnectionStrings:" + connection;
                config[key] = config[key].Replace("VerifyFull", "Require", StringComparison.Ordinal);
            });
        });
        Assert.Contains("TLS VerifyFull", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApprovedHashCannotBeReusedWithDifferentSourceChronology()
    {
        var state = SeedBranch();
        await using var host = await Host(state, platform: true, extraConfiguration: config => SetCatalog(config, state.User.Id));
        var source = host.App.Services.GetRequiredService<IOfficialCatalogPublicationSource>();
        var officialDate = new DateTimeOffset(2026, 10, 3, 16, 25, 0, TimeSpan.Zero).AddTicks(1234560);
        string checksum = new('0', 64);
        Assert.True(source.IsApproved("synthetic", "v1", checksum, officialDate));
        Assert.False(source.IsApproved("synthetic", "v1", checksum, null));
        Assert.False(source.IsApproved("synthetic", "v1", checksum, officialDate.AddSeconds(1)));
        Assert.False(source.IsApproved("synthetic", "v1", new string('1', 64), officialDate));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    public async Task LocalCatalogManifestRequiresIsolatedDevelopmentAndTheSameVerifiedDatabase(bool isolatedDevelopment, bool wrongDatabase, bool reference)
    {
        await using var source = await GoogleAuthenticationHttpTests.Host.CreateAsync();
        var google = source.App.Services.GetRequiredService<GoogleAuthenticationSettings>();
        var config = GoogleAuthenticationHttpTests.Host.Configuration(google.KeyRingPath, google.CertificatePath, google.CertificatePassword);
        var actor = Guid.NewGuid();
        SetCatalog(config, actor);
        config["PlatformApi:Enabled"] = "true";
        config["PlatformAdministration:Enabled"] = "true";
        config["PlatformAdministration:AdministratorUserIds:0"] = actor.ToString("D");
        if (isolatedDevelopment)
        {
            config["environment"] = "Development";
            config["Kestrel:Certificates:Default:Path"] = google.CertificatePath;
            config["Kestrel:Certificates:Default:Password"] = google.CertificatePassword;
            config[LocalDevelopmentPlatform.EnableKey] = "true";
            config["PlatformAdministration:Development:UseIsolatedDatabase"] = "true";
            config["Authentication:Google:PublicOrigin"] = LocalDevelopmentPlatform.Origin;
            config["Authentication:Google:HttpsMode"] = "Direct";
            config["urls"] = LocalDevelopmentPlatform.Origin;
            config["AllowedHosts"] = "localhost";
        }
        var sourceCode = reference ? "digemid_opm" : "dev_simulation_run73";
        config["OfficialCatalogWeb:ApprovedInputs:0:SourceCode"] = sourceCode;
        if (reference)
        {
            config["OfficialCatalogWeb:ApprovedInputs:0:DevReferenceOnly"] = "true";
            config["OfficialCatalogWeb:ApprovedInputs:0:OriginalWorkbookSha256"] = new string('1', 64);
        }
        config.Remove("OfficialCatalogWeb:ApprovedInputs:0:SourcePublishedAtUtc");
        const string target = "Host=127.0.0.1;Port=5434;Database=medipos_dev;SSL Mode=VerifyFull;Root Certificate=qa.crt";
        config["ConnectionStrings:MediPosDatabase"] = target + ";Username=medipos_runtime";
        config["ConnectionStrings:OfficialCatalogDatabase"] = target + ";Username=synthetic_importer";
        config["ConnectionStrings:OfficialCatalogReviewDatabase"] = target + ";Username=synthetic_reviewer";
        config["ConnectionStrings:OfficialCatalogPublicationDatabase"] = (wrongDatabase
            ? target.Replace("medipos_dev", "medipos_lab", StringComparison.Ordinal) : target) + ";Username=synthetic_publisher";
        var arguments = config.Select(pair => "--" + pair.Key + "=" + pair.Value).ToArray();
        if (!isolatedDevelopment || wrongDatabase)
            Assert.Contains("approved file versions", Assert.Throws<InvalidOperationException>(() => global::Program.CreateApplication(arguments)).Message, StringComparison.Ordinal);
        else
        {
            await using var app = global::Program.CreateApplication(arguments);
            var registry = app.Services.GetRequiredService<IOfficialCatalogPublicationSource>();
            Assert.True(registry.IsApproved(sourceCode, "v1", new string('0', 64), null));
            Assert.False(registry.IsApproved(sourceCode, "v1", new string('1', 64), null));
        }
    }

    private static void SetCatalog(Dictionary<string, string> config, Guid importer)
    {
        config["OfficialCatalogWeb:Enabled"] = "true";
        config["OfficialCatalogWeb:Importers:0"] = importer.ToString("D");
        config["ConnectionStrings:OfficialCatalogDatabase"] = "Host=localhost;Database=unused_auth_test;Username=synthetic_importer;SSL Mode=VerifyFull";
        config["ConnectionStrings:OfficialCatalogReviewDatabase"] = "Host=localhost;Database=unused_auth_test;Username=synthetic_reviewer;SSL Mode=VerifyFull";
        config["ConnectionStrings:OfficialCatalogPublicationDatabase"] = "Host=localhost;Database=unused_auth_test;Username=synthetic_publisher;SSL Mode=VerifyFull";
        const string prefix = "OfficialCatalogWeb:ApprovedInputs:0:";
        config[prefix + "SourceCode"] = "synthetic";
        config[prefix + "Version"] = "v1";
        config[prefix + "Sha256"] = new string('0', 64);
        config[prefix + "Institution"] = "Fixture";
        config[prefix + "OfficialReference"] = "Fixture artifact";
        config[prefix + "ReuseAuthorization"] = "Synthetic only";
        config[prefix + "Coverage"] = "Synthetic";
        config[prefix + "RecordIdentifierDescription"] = "Synthetic ID";
        config["OfficialCatalogWeb:ApprovedInputs:0:SourcePublishedAtUtc"] = "2026-10-03T16:25:00.123456Z";
    }


    private sealed class RefreshReader(Guid candidate, Guid publication) : IOfficialCatalogRefreshStore
    {
        public Task<OfficialCatalogRefreshTarget?> TargetAsync(Guid candidateId, CancellationToken token)
        {
            Assert.Equal(candidate, candidateId);
            return Task.FromResult<OfficialCatalogRefreshTarget?>(new(publication, Guid.NewGuid(),
                "official_catalog.refresh_source_order_unverified", null));
        }

        public Task<OfficialCatalogRefresh> PrepareAsync(PrepareOfficialCatalogRefreshCommand command, OfficialCatalogActor actor, DateTimeOffset now,
            CancellationToken token) => throw new NotSupportedException();
        public Task<OfficialCatalogRefresh> ReviewAsync(ReviewOfficialCatalogRefreshCommand command, OfficialCatalogActor actor, DateTimeOffset now,
            CancellationToken token) => throw new NotSupportedException();
        public Task<OfficialCatalogRefreshPage> QueueAsync(GetOfficialCatalogRefreshQueueCommand command, CancellationToken token) => throw new NotSupportedException();
        public Task<OfficialCatalogVersionHistoryPage> HistoryAsync(GetOfficialCatalogRefreshHistoryCommand command, CancellationToken token) => throw new NotSupportedException();
        public Task RecordFailureAsync(Guid target, long? version, OfficialCatalogActor actor, string action, string code, DateTimeOffset now,
            CancellationToken token) => throw new NotSupportedException();
    }

}
