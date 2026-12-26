using System.Net;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Catalog;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Application.Tenancy;
using MediPOS.Domain.Modules.TenancyLicensing;
using Microsoft.Extensions.DependencyInjection;
using GoogleHost = MediPOS.UnitTests.Api.GoogleAuthenticationHttpTests.Host;

namespace MediPOS.UnitTests.Api;

// Real local HTTP/session/origin boundary; provider and reader are unit doubles, not PostgreSQL/E2E evidence.
[Collection("Observability")]
public sealed class PlatformDirectoryHttpTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("change", false, HttpStatusCode.Forbidden)]
    [InlineData("revoke", false, HttpStatusCode.Forbidden)]
    [InlineData("change", true, HttpStatusCode.BadRequest)]
    [InlineData("revoke", true, HttpStatusCode.BadRequest)]
    public async Task PendingOwnerWritesRequireIndependentPlatformAndCsrfBeforePersistence(string action, bool approved, HttpStatusCode expected)
    {
        var reader = new Reader(); await using var host = await Host(reader, approved: approved);
        await PlatformLicenseHttpTests.Login(host);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/platform/tenants/{reader.Tenant}/initial-owner/{action}")
        { Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Add("Origin", "https://medipos.example.test");
        using var response = await host.Client.SendAsync(request, Token);
        Assert.Equal(expected, response.StatusCode); Assert.Equal(0, reader.Calls);
    }
    [Fact]
    public async Task OverviewAndLiteralNameSearchUseTheExistingReadBoundary()
    {
        var reader = new Reader();
        await using var host = await Host(reader);
        await PlatformLicenseHttpTests.Login(host);
        using var overview = await Get(host, "/platform/tenants?overview=true");
        Assert.Equal(HttpStatusCode.OK, overview.StatusCode);
        using var json = JsonDocument.Parse(await overview.Content.ReadAsStringAsync(Token));
        Assert.Equal(37, json.RootElement.GetProperty("totalTenants").GetInt32());
        Assert.True(reader.Overview);
        using var search = await Get(host, "/platform/tenants?q=%20QA%20%25%20%20");
        Assert.Equal(HttpStatusCode.OK, search.StatusCode);
        Assert.Equal("QA %", reader.Search);
        Assert.False(reader.Overview);
        Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public async Task ScopedDirectoryForwardsOnlyKnownScopesAndDoesNotPretendToHaveResults()
    {
        var reader = new Reader();
        await using var host = await Host(reader);
        await PlatformLicenseHttpTests.Login(host);
        using (var response = await Get(host, "/platform/tenants?scope=owners&q=por%20vencer"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
            Assert.False(json.RootElement.GetProperty("scopeAvailable").GetBoolean());
            Assert.Empty(json.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal("owners", reader.Scope);
            Assert.Equal("por vencer", reader.Search);
        }
        foreach (var query in new[] { "scope=unknown", "scope=", "scope=owners&scope=licenses", "scope=licenses&overview=true" })
        {
            using var response = await Get(host, "/platform/tenants?" + query);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        Assert.Equal(1, reader.Calls);
    }

    private static readonly string[] SummaryFields = ["tenantId", "tradingName", "createdAt", "administration"];

    [Theory]
    [InlineData("same-origin", "approved", HttpStatusCode.OK)]
    [InlineData("none", "approved", HttpStatusCode.OK)]
    [InlineData("same-origin", "anonymous", HttpStatusCode.Unauthorized)]
    [InlineData("none", "anonymous", HttpStatusCode.Unauthorized)]
    [InlineData("same-origin", "ordinary", HttpStatusCode.Forbidden)]
    [InlineData("none", "ordinary", HttpStatusCode.Forbidden)]
    public async Task BrowserPlatformGetWithoutOriginRequiresAnApprovedSession(string site, string identity, HttpStatusCode expected)
    {
        var reader = new Reader(); await using var host = await Host(reader, approved: identity == "approved");
        if (identity != "anonymous") await PlatformLicenseHttpTests.Login(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/platform/session");
        request.Headers.Add("Sec-Fetch-Site", site);
        using var response = await host.Client.SendAsync(request, Token);
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
            Assert.True(json.RootElement.GetProperty("allowed").GetBoolean());
        }
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("same-site", null)]
    [InlineData("cross-site", null)]
    [InlineData("same-origin", "https://foreign.example.invalid")]
    [InlineData("same-origin", "null")]
    [InlineData("cross-site", "https://medipos.example.test")]
    public async Task PlatformGetStillRejectsMissingOrForeignBrowserProvenance(string? site, string? origin)
    {
        var reader = new Reader(); await using var host = await Host(reader); await PlatformLicenseHttpTests.Login(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/platform/session");
        if (site is not null) request.Headers.Add("Sec-Fetch-Site", site);
        if (origin is not null) request.Headers.Add("Origin", origin);
        using var response = await host.Client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal("auth.origin_denied", json.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Forbidden, "auth.origin_denied")]
    [InlineData(true, HttpStatusCode.BadRequest, "auth.csrf_invalid")]
    public async Task BrowserMetadataCannotReplaceOriginOrCsrfOnPlatformWrites(bool exactOrigin, HttpStatusCode expected, string code)
    {
        var reader = new Reader(); await using var host = await Host(reader); await PlatformLicenseHttpTests.Login(host);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/platform/catalog/categories")
        { Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        if (exactOrigin) request.Headers.Add("Origin", "https://medipos.example.test");
        using var response = await host.Client.SendAsync(request, Token);
        Assert.Equal(expected, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(code, json.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData("/platform/session")]
    [InlineData("/platform/catalog/categories?limit=100")]
    [InlineData("/platform/tenants?limit=20")]
    [InlineData("/platform/tenants/019a0162-0000-7000-8000-000000000002/details")]
    [InlineData("/platform/identities/019a0162-0000-7000-8000-000000000002")]
    [InlineData("/platform/tenant-requests/019a0162-0000-7000-8000-000000000002")]
    [InlineData("/platform/tenants/019a0162-0000-7000-8000-000000000002/initial-owner")]
    public async Task AnonymousAndOrdinaryGoogleSessionsCannotReadPlatform(string path)
    {
        var reader = new Reader(); await using var host = await Host(reader, approved: false);
        using var anonymous = await Get(host, path); Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await PlatformLicenseHttpTests.Login(host);
        using var ordinary = await Get(host, path); Assert.Equal(HttpStatusCode.Forbidden, ordinary.StatusCode);
        Assert.Equal(0, reader.Calls);
    }

    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=101")]
    [InlineData("?limit=1&limit=2")]
    [InlineData("?role=owner")]
    [InlineData("?actorId=arbitrary")]
    [InlineData("?afterTenantId=bad")]
    [InlineData("?overview=yes")]
    [InlineData("?overview=true&q=abc")]
    [InlineData("?q=abc&q=def")]
    [InlineData("?q=%00")]
    [InlineData("?q=%20")]
    public async Task InvalidOrUnboundedQueriesNeverReadPersistence(string query)
    {
        var reader = new Reader(); await using var host = await Host(reader); await PlatformLicenseHttpTests.Login(host);
        using var response = await Get(host, "/platform/tenants" + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task ApprovedReadsExposeOnlyBoundedDirectoryLicenseAndExactRegisteredIdentity()
    {
        var reader = new Reader(); await using var host = await Host(reader); await PlatformLicenseHttpTests.Login(host);
        using var response = await Get(host, "/platform/tenants?limit=2"); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var page = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(2, reader.Limit); Assert.Single(page.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(SummaryFields, page.RootElement.GetProperty("items")[0].EnumerateObject().Select(p => p.Name));
        using var license = await Get(host, $"/platform/tenants/{reader.Tenant:D}/details"); Assert.Equal(HttpStatusCode.OK, license.StatusCode);
        using var data = JsonDocument.Parse(await license.Content.ReadAsStringAsync(Token));
        Assert.Equal("trial", data.RootElement.GetProperty("license").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, data.RootElement.GetProperty("initialOwnerUserId").ValueKind);
        using var identity = await Get(host, $"/platform/identities/{reader.User:D}"); Assert.Equal(HttpStatusCode.OK, identity.StatusCode);
        using var user = JsonDocument.Parse(await identity.Content.ReadAsStringAsync(Token));
        Assert.False(user.RootElement.TryGetProperty("googleSubject", out _)); Assert.Equal(3, user.RootElement.EnumerateObject().Count());
    }

    [Fact]
    public async Task ReceiptReadUsesServerActorAndMissingResultDoesNotReserveOrWrite()
    {
        var reader = new Reader(); await using var host = await Host(reader); await PlatformLicenseHttpTests.Login(host);
        using var response = await Get(host, $"/platform/tenant-requests/{Guid.NewGuid():D}"); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(reader.Operator.Id, reader.ReceiptActor);
        reader.Missing = true;
        using var missing = await Get(host, $"/platform/tenant-requests/{Guid.NewGuid():D}"); Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var identity = await Get(host, $"/platform/identities/{Guid.NewGuid():D}"); Assert.Equal(HttpStatusCode.NotFound, identity.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadOriginAndDisabledSurfaceStayClosed(bool disabled)
    {
        var reader = new Reader(); await using var host = await Host(reader, enabled: !disabled); await PlatformLicenseHttpTests.Login(host);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/platform/tenants");
        request.Headers.Add("Origin", "https://foreign.example.invalid");
        using var response = await host.Client.SendAsync(request, Token);
        Assert.Equal(disabled ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden, response.StatusCode); Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task AuthorityRevocationAfterReadCannotExposeItsResult()
    {
        var reader = new Reader(); var authority = new Authority(reader.Operator.Id);
        var queries = new PlatformDirectoryQueries(reader, authority);
        var failure = await Assert.ThrowsAsync<ApplicationErrorException>(() => queries.TenantsAsync(null, 20, Token));
        Assert.Equal("access.platform_denied", failure.Error.Code); Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task CategoriesAreBoundedGlobalReferenceMetadataAndNeverCommercialProducts()
    {
        var reader = new Reader(); var categories = new Categories();
        await using var host = await Host(reader, categories: categories); await PlatformLicenseHttpTests.Login(host);
        using var invalid = await Get(host, "/platform/catalog/categories?limit=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode); Assert.Equal(0, categories.Limit);
        using var duplicate = await Get(host, "/platform/catalog/categories?limit=1&limit=2");
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode); Assert.Equal(0, categories.Limit);
        using var result = await Get(host, "/platform/catalog/categories?limit=2");
        Assert.Equal(HttpStatusCode.OK, result.StatusCode); Assert.True(result.Headers.CacheControl?.NoStore);
        Assert.Equal(2, categories.Limit);
        using var data = JsonDocument.Parse(await result.Content.ReadAsStringAsync(Token));
        Assert.Single(data.RootElement.EnumerateArray());
        Assert.Equal("Synthetic category", data.RootElement[0].GetProperty("name").GetString());
        var denied = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            new PlatformCategoryQueries(categories, new Authority(reader.Operator.Id)).ReadAsync(20, Token));
        Assert.Equal("access.platform_denied", denied.Error.Code);
    }

    [Fact]
    public async Task ThreeReadSlotsPermitNormalNavigationAndAdmissionWhileExcessReadsNeverReachPersistence()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var parallel = 0;
        var reader = new Reader
        {
            BeforePage = async token =>
            {
                if (Interlocked.Increment(ref parallel) == 3) entered.TrySetResult();
                await release.Task.WaitAsync(token);
            }
        };
        await using var host = await Host(reader);
        await PlatformLicenseHttpTests.Login(host);
        var reads = Enumerable.Range(0, 3).Select(_ => Get(host, "/platform/tenants?limit=20")).ToArray();
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
            using var admission = await Get(host, "/platform/session");
            Assert.Equal(HttpStatusCode.OK, admission.StatusCode);
            for (var index = 0; index < 35; index++)
            {
                using var excess = await Get(host, "/platform/tenants");
                Assert.Equal(HttpStatusCode.TooManyRequests, excess.StatusCode);
                Assert.Null(excess.Headers.RetryAfter);
                await AssertCode(excess, "platform.busy");
            }
            Assert.Equal(3, reader.Calls);
        }
        finally
        {
            release.TrySetResult();
            foreach (var read in reads)
            {
                using var response = await read;
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
        // The concurrent rejections did not consume the next navigation's read budget.
        using var next = await Get(host, $"/platform/tenants/{reader.Tenant:D}/details");
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        Assert.Equal(4, reader.Calls);
    }

    [Fact]
    public async Task ReadQuotaProvidesRetryAfterWithoutExhaustingAdmissionOrWriteBudgets()
    {
        var reader = new Reader();
        await using var host = await Host(reader);
        await PlatformLicenseHttpTests.Login(host);
        for (var index = 0; index < 30; index++)
        {
            using var read = await Get(host, "/platform/tenants");
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        }
        using var limited = await Get(host, "/platform/tenants");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.InRange(limited.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, 1, 60);
        await AssertCode(limited, "platform.rate_limited");
        using var admission = await Get(host, "/platform/session");
        Assert.Equal(HttpStatusCode.OK, admission.StatusCode);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/platform/catalog/categories")
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Origin", "https://medipos.example.test");
        using var write = await host.Client.SendAsync(request, Token);
        Assert.Equal(HttpStatusCode.BadRequest, write.StatusCode);
        await AssertCode(write, "auth.csrf_invalid");
        Assert.Equal(30, reader.Calls);
    }

    [Fact]
    public async Task ReSelectingAnotherTenantIsAConflictAndTheResponseIsSanitized()
    {
        var reader = new Reader
        {
            BeforePage = _ =>
            {
                var scope = new TenantDataContext();
                scope.SelectTenant(Guid.NewGuid());
                scope.SelectTenant(Guid.NewGuid());
                return Task.CompletedTask;
            }
        };
        await using var host = await Host(reader);
        await PlatformLicenseHttpTests.Login(host);
        using var response = await Get(host, "/platform/tenants");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await AssertCode(response, "tenant.scope_conflict");
    }

    private static async Task AssertCode(HttpResponseMessage response, string code)
    {
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("traceId").GetString()));
        Assert.False(problem.RootElement.TryGetProperty("detail", out _));
    }

    private static Task<GoogleHost> Host(Reader reader, bool approved = true, bool enabled = true, Categories? categories = null) => GoogleHost.CreateAsync(
        configure: config =>
        {
            config["PlatformAdministration:Enabled"] = "true"; config["PlatformAdministration:AdministratorUserIds:0"] = (approved ? reader.Operator.Id : Guid.NewGuid()).ToString("D");
            config["PlatformApi:Enabled"] = enabled ? "true" : "false";
        }, seedUsers: users => users.BySubject[reader.Operator.GoogleSubject] = reader.Operator,
        configureServices: services =>
        {
            services.AddScoped<IPlatformDirectoryReader>(_ => reader);
            services.AddScoped<ICatalogDirectoryReader>(_ => categories ?? new Categories());
        });
    private static async Task<HttpResponseMessage> Get(GoogleHost host, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path); request.Headers.Add("Origin", "https://medipos.example.test");
        return await host.Client.SendAsync(request, Token);
    }
    private sealed class Authority(Guid actor) : IPlatformAdministration
    {
        private int _calls;
        public Task<Guid?> GetAuthorizedActorAsync(CancellationToken token) => Task.FromResult<Guid?>(++_calls == 1 ? actor : null);
    }
    private sealed class Reader : IPlatformDirectoryReader
    {
        internal MediPOS.Domain.Modules.IdentityAccess.User Operator { get; } = PlatformLicenseHttpTests.Operator();
        internal Guid Tenant { get; } = Guid.NewGuid(); internal Guid User { get; } = Guid.NewGuid();
        internal int Calls, Limit; internal Guid ReceiptActor; internal bool Missing, Overview; internal string? Search, Scope;
        private LicenseDetails License => new(Tenant, Guid.NewGuid(), LicenseStatus.Trial, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 2);
        internal Func<CancellationToken, Task>? BeforePage { get; init; }
        public async Task<PlatformTenantPage> TenantsAsync(Guid? afterTenantId, int limit, CancellationToken token, string? search = null, bool overview = false, string? scope = null)
        {
            Interlocked.Increment(ref Calls);
            Limit = limit;
            Search = search;
            Overview = overview;
            Scope = scope;
            if (scope is not null) return new([], null, ScopeAvailable: false);
            if (BeforePage is not null) await BeforePage(token);
            return new([new(Tenant, "Synthetic QA tenant", DateTimeOffset.UtcNow)], null, DateTimeOffset.UtcNow, overview ? 37 : null);
        }
        public Task<PlatformTenantDetails?> TenantAsync(Guid tenantId, CancellationToken token)
        { Calls++; return Task.FromResult<PlatformTenantDetails?>(new(new(Tenant, "Synthetic QA tenant", DateTimeOffset.UtcNow), License, null)); }
        public Task<PlatformGoogleIdentity?> GoogleIdentityAsync(Guid userId, CancellationToken token)
        { Calls++; return Task.FromResult<PlatformGoogleIdentity?>(Missing ? null : new(User, "Synthetic registered user", "qa@example.invalid")); }
        public Task<LicenseDetails?> CreationResultAsync(Guid actorId, Guid requestKey, CancellationToken token)
        { Calls++; ReceiptActor = actorId; return Task.FromResult<LicenseDetails?>(Missing ? null : License); }
    }
    private sealed class Categories : ICatalogDirectoryReader
    {
        internal int Limit;
        public Task<IReadOnlyList<CategoryDetails>> CategoriesAsync(int offset, int limit, CancellationToken token)
        { Assert.Equal(0, offset); Limit = limit; return Task.FromResult<IReadOnlyList<CategoryDetails>>([new(Guid.NewGuid(), "Synthetic category", true, DateTimeOffset.UtcNow)]); }
        public Task<IReadOnlyList<GlobalProductDetails>> GlobalProductsAsync(int offset, int limit, CancellationToken token, string search = "", Guid? unadoptedTenant = null, Guid? adoptionTenant = null) => throw new InvalidOperationException("Not a product directory.");
        public Task<IReadOnlyList<BusinessProductDetails>> ProductsAsync(Guid tenantId, int offset, int limit, CancellationToken token, CatalogProductFilters? filters = null) => throw new InvalidOperationException("No tenant access.");
        public Task<CatalogProductView?> ProductAsync(Guid tenantId, Guid productId, CancellationToken token) => throw new InvalidOperationException("No tenant access.");
    }
}
