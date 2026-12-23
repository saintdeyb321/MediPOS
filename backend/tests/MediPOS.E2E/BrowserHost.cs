using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MediPOS.Api.Authentication;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using MediPOS.TestSupport;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;

namespace MediPOS.E2E;

internal sealed class BrowserHost : IAsyncDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("medipos-b02-");
    private readonly ConcurrentDictionary<string, Guid> _tickets = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<IBrowserContext, CsrfEntry> _csrf = new();
    private sealed record CsrfEntry(string Session, string Cookie, string Token);
    private WebApplication? _app;
    private Func<bool, WebApplication>? _apiFactory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private TcpListener? _deadProxy;
    private X509Certificate2? _certificate;
    private SyntheticOidcProvider? _identityProvider;

    internal string Origin { get; private set; } = "";

    internal static void RejectAmbientConfiguration(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            // Windows may inject this standard compatibility marker into every child process.
            // It is not an ASP.NET configuration path or a database/hosting override.
            if (key.Equals("__COMPAT_LAYER", StringComparison.OrdinalIgnoreCase)) continue;
            if (key.Contains("__", StringComparison.Ordinal) || key.Contains(':', StringComparison.Ordinal) ||
                key.Contains("CONNSTR_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("TESTCONTAINERS_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("DOCKER_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("NPGSQL_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("PG", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("FORWARDEDHEADERS_ENABLED", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("URLS", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("B-02 refuses ambient hosting, Docker or database configuration.");
        }
    }

    internal static (string Build, string Sha, string Mode) ReadInputs()
    {
        RejectAmbientConfiguration(Environment.GetEnvironmentVariables().Keys.Cast<string>());
        // Testcontainers also reads per-user properties. Refuse rather than inheriting Docker overrides.
        if (File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".testcontainers.properties")))
            throw new InvalidOperationException("B-02 requires a clean Testcontainers profile.");
        var build = Environment.GetEnvironmentVariable("MEDIPOS_E2E_BUILD");
        var sha = Environment.GetEnvironmentVariable("MEDIPOS_E2E_SHA");
        var mode = Environment.GetEnvironmentVariable("MEDIPOS_E2E_MODE");
        if (mode is not ("legacy" or "direct" or "pricing" or "opening" or "access" or "pwa" or "foundations" or "personal" or "license" or "owner1" or "multisite" or "multisite-baseline" or "b02-visual" or "b02-recovery" or "blue-studio" or "blue-layout" or "blue-layout-before" or "blue-secondary" or "blue-closing-views" or "b03" or "b04-c1" or "b04-commercial" or "b04-grid" or "b04-xml" or "b04-workbook" or "b04-distribution" or "b06" or "b06-expiration"))
            throw new InvalidOperationException("MediPOS E2E requires a supported build mode.");
        if (build is null || !Path.IsPathFullyQualified(build) || !File.Exists(Path.Combine(build, "index.html")) ||
            !Directory.Exists(Path.Combine(build, "assets")) || sha is null || sha.Length != 40 || !sha.All(Uri.IsHexDigit))
            throw new InvalidOperationException("B-02 requires an explicit frontend build directory and checkout SHA.");
        return (build, sha, mode);
    }

    internal async Task StartAsync(PostgreSqlFixture database, string build, CancellationToken token, bool pricing = false, bool access = false, bool serviceWorkerPilot = false, Guid? platformAdministrator = null, TimeProvider? clock = null, bool commercialSessions = false)
    {
        var reserve = new TcpListener(IPAddress.Loopback, 0);
        reserve.Start();
        var port = ((IPEndPoint)reserve.LocalEndpoint).Port;
        reserve.Stop();
        if (port < 1024 || port is 7243 or 7343 or 7443)
            throw new InvalidOperationException("B-02 requires an ephemeral API port outside operational addresses.");
        Origin = $"https://localhost:{port}";
        if (access) _identityProvider = new(Origin + "/auth/google/callback");
        var content = _root.CreateSubdirectory("content").FullName;
        var keys = _root.CreateSubdirectory("keys").FullName;
        var certificatePath = Path.Combine(_root.FullName, "keys.pfx");
        var password = Guid.NewGuid().ToString("N");
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        request.CertificateExtensions.Add(san.Build());
        var now = DateTimeOffset.UtcNow;
        using var generated = request.CreateSelfSigned(now.AddMinutes(-5), now.AddHours(2));
        await File.WriteAllBytesAsync(certificatePath, generated.Export(X509ContentType.Pfx, password), token);
        // Schannel requires a loaded user key, as in the existing HTTPS/OIDC test host.
        _certificate = X509CertificateLoader.LoadPkcs12FromFile(certificatePath, password, X509KeyStorageFlags.UserKeySet);

        _apiFactory = enablePricing => global::Program.CreateApplication(
        [
            "--environment=Production", "--contentRoot=" + content, "--AllowedHosts=localhost",
            "--preventHostingStartup=true", "--ForwardedHeaders_Enabled=false",
            "--ConnectionStrings:MediPosDatabase=" + database.ConnectionString,
            "--PublishedFrontend:Enabled=true", "--PublishedFrontend:RootPath=" + build, "--LocalFrontend:Enabled=false",
            "--TenantApi:Enabled=true", $"--PlatformAdministration:Enabled={platformAdministrator.HasValue}", $"--PlatformApi:Enabled={platformAdministrator.HasValue}",
            "--PlatformAdministration:AdministratorUserIds:0=" + platformAdministrator.GetValueOrDefault().ToString("D"),
            "--Notifications:ExpirationAlerts:Enabled=false",
            $"--Commerce:PresentationPricing:Enabled={enablePricing}",
            "--Authentication:Google:Enabled=true", "--Authentication:Google:ClientId=" + SyntheticOidcProvider.ClientId,
            $"--Authentication:Google:PreauthorizedEmployeeInvitations={access}",
            $"--Authentication:Google:ExtendedPrivilegedSessions={access}",
            $"--Authentication:Google:CommercialSessions={commercialSessions}",
            "--Authentication:Google:ClientSecret=" + Guid.NewGuid().ToString("N"),
            "--Authentication:Google:PublicOrigin=" + Origin, "--Authentication:Google:HttpsMode=Direct",
            "--Authentication:Google:DataProtection:KeyRingPath=" + keys,
            "--Authentication:Google:DataProtection:CertificatePath=" + certificatePath,
            "--Authentication:Google:DataProtection:CertificatePassword=" + password,
        ], services =>
        {
            services.AddLogging(logging => logging.ClearProviders());
            if (clock is not null) services.AddSingleton<TimeProvider>(clock);
            services.Configure<KestrelServerOptions>(options => options.Listen(IPAddress.Loopback, port, listen => listen.UseHttps(_certificate)));
            services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => new DenyExternalHttp()));
            if (_identityProvider is { } provider)
                ConfigureSyntheticOidc(services, provider);
            else
                services.Configure<OpenIdConnectOptions>(GoogleAuthenticationRegistration.GoogleScheme,
                    options => options.Backchannel = new HttpClient(new DenyExternalHttp()));
        });
        await StartApiAsync(pricing, token);

        // A local sink proxy plus request-level exact-origin enforcement prevents browser egress.
        _deadProxy = new TcpListener(IPAddress.Loopback, 0);
        _deadProxy.Start();
        var proxyPort = ((IPEndPoint)_deadProxy.LocalEndpoint).Port;
        _playwright = await Playwright.CreateAsync();
        var arguments = new List<string> { "--disable-background-networking", "--disable-quic",
            "--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE localhost" };
        if (serviceWorkerPilot)
        {
            // The worker will trust only the ephemeral host key. No OS trust or broad TLS exception.
            var spki = Convert.ToBase64String(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
            arguments.Add("--ignore-certificate-errors-spki-list=" + spki);
            arguments.Add("--force-webrtc-ip-handling-policy=disable_non_proxied_udp");
        }
        _browser = await _playwright.Chromium.LaunchAsync(new()
        {
            Channel = OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("MEDIPOS_E2E_POSTGRES_BIN") is not null ? "chrome" : null,
            Proxy = new()
            {
                Server = $"http://127.0.0.1:{proxyPort}",
                Bypass = serviceWorkerPilot ? $"<-loopback>,localhost:{port}" : "<-loopback>,localhost",
            },
            Args = arguments,
        });
    }

    internal async Task StartApiAsync(bool pricing, CancellationToken token)
    {
        if (_app is not null || _apiFactory is null) throw new InvalidOperationException("The isolated API cannot be started.");
        var app = _apiFactory(pricing);
        _app = app;
        app.MapPost("/auth/b02-session", IssueSessionAsync);
        await app.StartAsync(token);
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses;
        Assert.Equal($"https://127.0.0.1:{new Uri(Origin).Port}", Assert.Single(addresses!));
    }

    internal async Task StopApiAsync(CancellationToken token)
    {
        var app = _app ?? throw new InvalidOperationException("The isolated API is not running.");
        try { await app.StopAsync(token); }
        finally
        {
            await app.DisposeAsync();
            _app = null;
            _tickets.Clear();
            _csrf.Clear();
        }
    }

    internal async Task<IBrowserContext> NewBrowserContextAsync(bool touch = false, bool serviceWorkers = false)
    {
        if (_browser is null) throw new InvalidOperationException("Browser has not started.");
        var context = await _browser.NewContextAsync(new()
        {
            IgnoreHTTPSErrors = !serviceWorkers,
            ServiceWorkers = serviceWorkers ? ServiceWorkerPolicy.Allow : ServiceWorkerPolicy.Block,
            HasTouch = touch,
            ViewportSize = touch ? new() { Width = 390, Height = 844 } : null,
        });
        await context.RouteAsync("**/*", route => IsTestOrigin(route.Request.Url) ? route.ContinueAsync() : route.AbortAsync());
        await context.RouteWebSocketAsync("**/*", route => route.CloseAsync());
        context.Close += (_, _) => _csrf.TryRemove(context, out _);
        context.Response += (sender, response) =>
        {
            if (!IsTestOrigin(response.Url)) return;
            if (new Uri(response.Url).AbsolutePath is "/auth/logout" or "/auth/login" or "/auth/google/callback")
                _csrf.TryRemove(context, out _);
            else if (response.Request.Method is "POST" or "PUT")
                ObserveWriteStatus(context, response.Status);
        };
        return context;
    }

    internal bool IsTestOrigin(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.UserInfo.Length == 0 && uri.GetLeftPart(UriPartial.Authority) == Origin;

    // Configure before the framework creates the metadata manager and captures its backchannel.
    internal static void ConfigureSyntheticOidc(IServiceCollection services, SyntheticOidcProvider provider) =>
        services.Configure<OpenIdConnectOptions>(GoogleAuthenticationRegistration.GoogleScheme, options =>
        {
            options.Backchannel = new HttpClient(provider, disposeHandler: false);
            options.Configuration = provider.Configuration();
        });

    internal async Task SignInThroughCallbackAsync(IBrowserContext browser, string subject, string email, bool verified,
        Action<int>? observeStatus = null, Action? beforeCallback = null)
    {
        var provider = _identityProvider ?? throw new InvalidOperationException("The synthetic provider is disabled.");
        provider.Subject = subject;
        provider.Email = email;
        provider.EmailVerified = verified;
        provider.PkceVerified = false;
        var start = await browser.APIRequest.PostAsync(Origin + "/auth/login", new()
        {
            Headers = new Dictionary<string, string> { ["Origin"] = Origin, ["X-CSRF-TOKEN"] = await CsrfAsync(browser, observeStatus) },
            MaxRedirects = 0,
        });
        try
        {
            if (start.Status != 302) observeStatus?.Invoke(start.Status);
            Assert.Equal(302, start.Status);
            var redirect = new Uri(start.Headers["location"]);
            Assert.Equal("accounts.google.com", redirect.Host);
            var flow = QueryHelpers.ParseQuery(redirect.Query);
            Assert.Equal(Origin + "/auth/google/callback", flow["redirect_uri"].ToString());
            Assert.Equal("S256", flow["code_challenge_method"].ToString());
            provider.Nonce = flow["nonce"].ToString();
            provider.Challenge = flow["code_challenge"].ToString();
            Assert.False(string.IsNullOrWhiteSpace(provider.Nonce) || string.IsNullOrWhiteSpace(provider.Challenge) ||
                string.IsNullOrWhiteSpace(flow["state"].ToString()));

            beforeCallback?.Invoke();
            var login = await browser.APIRequest.GetAsync(Origin + "/auth/google/callback?code=" + Guid.NewGuid().ToString("N") +
                "&state=" + Uri.EscapeDataString(flow["state"].ToString()), new() { MaxRedirects = 0 });
            try
            {
                if (login.Status != 302) observeStatus?.Invoke(login.Status);
                Assert.Equal(302, login.Status);
                Assert.Equal(verified ? "/" : "/?acceso=denegado", login.Headers["location"]);
                Assert.True(provider.PkceVerified);
            }
            finally { await login.DisposeAsync(); }
        }
        finally { await start.DisposeAsync(); }
    }

    internal async Task SignInThroughPageCallbackAsync(IPage page, string subject, string email, bool verified, Action<string>? enter = null)
    {
        Assert.True(IsTestOrigin(page.Url));
        var provider = _identityProvider ?? throw new InvalidOperationException("The synthetic provider is disabled.");
        provider.Subject = subject; provider.Email = email; provider.EmailVerified = verified; provider.PkceVerified = false;
        string? state = null;
        const string pattern = "https://accounts.google.com/**";
        enter?.Invoke("PWA_POS_AUTH_ROUTE");
        await page.RouteAsync(pattern, async route =>
        {
            var flow = QueryHelpers.ParseQuery(new Uri(route.Request.Url).Query);
            Assert.Equal(Origin + "/auth/google/callback", flow["redirect_uri"].ToString());
            Assert.Equal("S256", flow["code_challenge_method"].ToString());
            provider.Nonce = flow["nonce"].ToString(); provider.Challenge = flow["code_challenge"].ToString();
            state = flow["state"].ToString();
            // Page routing fulfills this request in memory, before the context's external-egress rejection.
            await route.FulfillAsync(new() { Status = 200, ContentType = "text/html", Body = "<h1>Proveedor OIDC de pruebas</h1>" });
        });
        try
        {
            enter?.Invoke("PWA_POS_AUTH_LOGIN");
            await page.GetByRole(AriaRole.Button, new() { Name = "Continuar con Google", Exact = true }).ClickAsync();
            enter?.Invoke("PWA_POS_AUTH_PROVIDER");
            await Microsoft.Playwright.Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Proveedor OIDC de pruebas" })).ToBeVisibleAsync();
            Assert.False(string.IsNullOrWhiteSpace(state));
            enter?.Invoke("PWA_POS_AUTH_CALLBACK");
            await page.GotoAsync(Origin + "/auth/google/callback?code=" + Guid.NewGuid().ToString("N") + "&state=" + Uri.EscapeDataString(state));
            Assert.True(provider.PkceVerified);
            Assert.True(IsTestOrigin(page.Url));
        }
        finally { await page.UnrouteAsync(pattern); }
    }

    internal async Task SignInPageAsync(IPage page, Guid userId, Action<string>? enter = null, Action<int>? observeStatus = null)
    {
        // The exact-port Chromium proxy boundary stays in place. Use the page's same-origin fetch,
        // not APIRequestContext's separate Node proxy client.
        enter?.Invoke("PWA_POS_AUTH_ORIGIN");
        Assert.True(IsTestOrigin(page.Url));
        enter?.Invoke("PWA_POS_AUTH_TICKET");
        var once = Guid.NewGuid().ToString("N");
        Assert.True(_tickets.TryAdd(once, userId));
        try
        {
            enter?.Invoke("PWA_POS_AUTH_EXCHANGE");
            var statuses = await page.EvaluateAsync<int[]>("""
                async ticket => {
                  const csrf = await fetch('/auth/csrf', { cache: 'no-store', redirect: 'error' });
                  if (!csrf.ok) return [csrf.status];
                  const { requestToken } = await csrf.json();
                  const session = await fetch('/auth/b02-session', { method: 'POST', redirect: 'error',
                    headers: { 'X-B02-Ticket': ticket, 'X-CSRF-TOKEN': requestToken } });
                  return [csrf.status, session.status];
                }
                """, once);
            enter?.Invoke("PWA_POS_AUTH_CSRF");
            observeStatus?.Invoke(statuses[0]);
            Assert.Equal(2, statuses.Length);
            enter?.Invoke("PWA_POS_AUTH_SESSION");
            observeStatus?.Invoke(statuses[1]);
            Assert.Equal(204, statuses[1]);
        }
        finally { _tickets.TryRemove(once, out _); }
    }

    internal async Task SignInAsync(IBrowserContext browser, Guid userId)
    {
        var ticket = Guid.NewGuid().ToString("N");
        Assert.True(_tickets.TryAdd(ticket, userId));
        try
        {
            var response = await browser.APIRequest.PostAsync(Origin + "/auth/b02-session", new()
            {
                Headers = new Dictionary<string, string> { ["Origin"] = Origin, ["X-B02-Ticket"] = ticket, ["X-CSRF-TOKEN"] = await CsrfAsync(browser) },
                MaxRedirects = 0,
            });
            try { Assert.Equal(204, response.Status); }
            finally { await response.DisposeAsync(); }
        }
        finally { _csrf.TryRemove(browser, out _); }
    }

    internal void ObserveWriteStatus(IBrowserContext browser, int status)
    {
        if (status is 400 or 401 or 403) _csrf.TryRemove(browser, out _);
    }

    internal async Task<string> CsrfAsync(IBrowserContext browser, Action<int>? observeStatus = null, Action? observeReuse = null)
    {
        var cookies = await browser.CookiesAsync([Origin]);
        var session = cookies.SingleOrDefault(cookie => cookie.Name == GoogleAuthenticationRegistration.SessionCookie)?.Value;
        var antiforgery = cookies.SingleOrDefault(cookie => cookie.Name == "__Host-MediPOS.Antiforgery")?.Value;
        if (_csrf.TryGetValue(browser, out var saved) && saved.Session == session && saved.Cookie == antiforgery)
        {
            observeReuse?.Invoke();
            return saved.Token;
        }
        _csrf.TryRemove(browser, out _);
        var response = await browser.APIRequest.GetAsync(Origin + "/auth/csrf", new() { MaxRedirects = 0 });
        try
        {
            observeStatus?.Invoke(response.Status);
            Assert.Equal(200, response.Status);
            var json = await response.JsonAsync();
            var token = json!.Value.GetProperty("requestToken").GetString()!;
            var current = await browser.CookiesAsync([Origin]);
            var currentSession = current.SingleOrDefault(cookie => cookie.Name == GoogleAuthenticationRegistration.SessionCookie)?.Value;
            var currentAntiforgery = current.SingleOrDefault(cookie => cookie.Name == "__Host-MediPOS.Antiforgery")?.Value;
            // Tokens acquired anonymously are used only once. Never transfer a token across a cookie/session transition.
            if (session is not null && session == currentSession && currentAntiforgery is not null)
                _csrf[browser] = new(session, currentAntiforgery, token);
            return token;
        }
        finally { await response.DisposeAsync(); }
    }

    private async Task<IResult> IssueSessionAsync(HttpContext context, IAntiforgery csrf)
    {
        if (!IPAddress.IsLoopback(context.Connection.RemoteIpAddress!) || context.Request.Headers.Origin != Origin ||
            !await csrf.IsRequestValidAsync(context) || context.Request.Headers["X-B02-Ticket"] is not { Count: 1 } ticket ||
            !_tickets.TryRemove(ticket.ToString(), out var user))
            return Results.StatusCode(403);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.ToString("D"), ClaimValueTypes.String, "MediPOS")],
            GoogleAuthenticationRegistration.SessionScheme));
        await context.SignInAsync(GoogleAuthenticationRegistration.SessionScheme, principal);
        return Results.NoContent();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_browser is not null) await _browser.DisposeAsync();
        }
        finally
        {
            try
            {
                _playwright?.Dispose();
                _deadProxy?.Stop();
                if (_app is not null) await StopApiAsync(CancellationToken.None);
            }
            finally
            {
                _certificate?.Dispose();
                _identityProvider?.Dispose();
                _root.Delete(recursive: true);
            }
        }
    }

    private sealed class DenyExternalHttp : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("External HTTP is disabled for B-02.");
    }
}
