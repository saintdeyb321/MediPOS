using System.Net;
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlatformAdmissionAndSeparateScopeProtectOfficialCatalog(bool scoped)
    {
        var state = SeedBranch();
        await using var host = await Host(state, platform: true, extraConfiguration: config =>
        {
            config["OfficialCatalogWeb:Enabled"] = "true";
            config["OfficialCatalogWeb:Importers:0"] = (scoped ? state.User.Id : Guid.NewGuid()).ToString("D");
            config["ConnectionStrings:OfficialCatalogDatabase"] = "Host=localhost;Database=unused_auth_test;Username=synthetic_importer";
            config["ConnectionStrings:OfficialCatalogReviewDatabase"] = "Host=localhost;Database=unused_auth_test;Username=synthetic_reviewer";
            config["ConnectionStrings:OfficialCatalogPublicationDatabase"] = "Host=localhost;Database=unused_auth_test;Username=synthetic_publisher";
            const string prefix = "OfficialCatalogWeb:ApprovedInputs:0:";
            config[prefix + "SourceCode"] = "synthetic";
            config[prefix + "Version"] = "v1";
            config[prefix + "Sha256"] = new string('0', 64);
            config[prefix + "Institution"] = "Fixture";
            config[prefix + "OfficialReference"] = "Fixture artifact";
            config[prefix + "ReuseAuthorization"] = "Synthetic only";
            config[prefix + "Coverage"] = "Synthetic";
            config[prefix + "RecordIdentifierDescription"] = "Synthetic ID";
        });
        const string sources = "/platform/official-catalog/sources";
        using (var anonymous = await Send(host, "GET", sources))
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await PlatformLicenseHttpTests.Login(host);
        using (var response = await Send(host, "GET", sources))
        {
            Assert.Equal(scoped ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
            if (scoped) Assert.True(response.Headers.CacheControl?.NoStore);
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
}
