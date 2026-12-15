using MediPOS.Api.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Infrastructure;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MediPOS.Api.Authentication;

public static class GoogleAuthenticationRegistration
{
    public const string SessionScheme = "MediPOS.Session";
    public const string GoogleScheme = "MediPOS.Google";
    public const string SessionCookie = "__Host-MediPOS.Session";

    public static GoogleAuthenticationSettings? AddGoogleAuthentication(this WebApplicationBuilder builder)
    {
        var settings = GoogleAuthenticationSettings.Read(builder.Configuration, builder.Environment.ContentRootPath);
        if (settings is null) return null;
        var certificate = settings.LoadKeyEncryptionCertificate();
        builder.Services.AddSingleton<System.Security.Cryptography.X509Certificates.X509Certificate2>(_ => certificate);
        builder.Services.AddSingleton(settings);
        builder.Services.AddDataProtection().SetApplicationName("MediPOS.Authentication")
            .PersistKeysToFileSystem(new DirectoryInfo(settings.KeyRingPath)).ProtectKeysWithCertificate(certificate);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<VerifiedGoogleIdentitySource>();
        builder.Services.AddIdentityAuthentication<VerifiedGoogleIdentitySource, AuthenticatedMediPosUser>();
        // Both contracts must use the same scoped source populated only by TicketReceived.
        builder.Services.AddScoped<MediPOS.Application.Modules.IdentityAccess.Authentication.IVerifiedGoogleIdentitySource>(provider => provider.GetRequiredService<VerifiedGoogleIdentitySource>());
        builder.Services.AddScoped<GoogleAuthenticationEvents>();
        builder.Services.AddScoped<IGoogleSessionAdmission, GoogleSessionAdmission>();
        builder.Services.AddSingleton<ServerSessionTicketStore>();
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.Name = "__Host-MediPOS.Antiforgery";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });
        IdentityModelEventSource.ShowPII = false;
        IdentityModelEventSource.LogCompleteSecurityArtifact = false;
        builder.Services.AddAuthentication(SessionScheme).AddCookie(SessionScheme, options =>
        {
            options.Cookie.Name = SessionCookie;
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = TimeSpan.FromMinutes(settings.SessionMinutes);
            options.SlidingExpiration = false;
            options.Events.OnValidatePrincipal = async context =>
            {
                var request = context.HttpContext;
                if (SessionIdentity.TryGetUser(context.Principal, out var id) &&
                    await request.RequestServices.GetRequiredService<IGoogleSessionAdmission>()
                        .AllowsSessionAsync(request, id, request.RequestAborted).ConfigureAwait(false)) return;
                context.RejectPrincipal();
                await request.SignOutAsync(SessionScheme).ConfigureAwait(false);
            };
            options.Events.OnRedirectToLogin = context => AuthProblem.WriteAsync(context.HttpContext, 401, "auth.session_required");
            options.Events.OnRedirectToAccessDenied = context => AuthProblem.WriteAsync(context.HttpContext, 403, "auth.denied");
        }).AddOpenIdConnect(GoogleScheme, options =>
        {
            options.Authority = "https://accounts.google.com";
            options.ClientId = settings.ClientId;
            options.ClientSecret = settings.ClientSecret;
            options.SignInScheme = SessionScheme;
            options.CallbackPath = GoogleAuthenticationSettings.CallbackPath;
            options.RemoteSignOutPath = PathString.Empty;
            options.SignedOutCallbackPath = PathString.Empty;
            options.ResponseType = OpenIdConnectResponseType.Code;
            options.ResponseMode = OpenIdConnectResponseMode.Query;
            options.UsePkce = true;
            options.RequireHttpsMetadata = true;
            options.MapInboundClaims = false;
            options.SaveTokens = false;
            options.GetClaimsFromUserInfoEndpoint = false;
            options.UseTokenLifetime = false;
            options.RemoteAuthenticationTimeout = TimeSpan.FromMinutes(10);
            options.BackchannelTimeout = TimeSpan.FromSeconds(10);
            options.Scope.Clear(); options.Scope.Add("openid"); options.Scope.Add("email"); options.Scope.Add("profile");
            options.ProtocolValidator.RequireNonce = true;
            options.ProtocolValidator.RequireState = true;
            options.ProtocolValidator.RequireTimeStampInNonce = true;
            options.ProtocolValidator.NonceLifetime = TimeSpan.FromMinutes(10);
            options.NonceCookie.SecurePolicy = CookieSecurePolicy.Always;
            options.NonceCookie.SameSite = SameSiteMode.Lax;
            options.NonceCookie.HttpOnly = true;
            options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
            options.CorrelationCookie.SameSite = SameSiteMode.Lax;
            options.CorrelationCookie.HttpOnly = true;
            options.TokenValidationParameters.ValidIssuers = ["https://accounts.google.com", "accounts.google.com"];
            options.TokenValidationParameters.ValidateIssuer = true;
            options.TokenValidationParameters.ValidAudience = settings.ClientId;
            options.TokenValidationParameters.ValidateAudience = true;
            options.TokenValidationParameters.ValidateLifetime = true;
            options.TokenValidationParameters.RequireExpirationTime = true;
            options.TokenValidationParameters.RequireSignedTokens = true;
            options.TokenValidationParameters.ValidateIssuerSigningKey = true;
            options.TokenValidationParameters.ValidAlgorithms = ["RS256"];
            options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(60);
            options.EventsType = typeof(GoogleAuthenticationEvents);
        });
        builder.Services.AddOptions<CookieAuthenticationOptions>(SessionScheme).Configure<ServerSessionTicketStore>((options, store) => options.SessionStore = store);
        builder.Services.AddAuthorization();
        builder.Services.PostConfigure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = settings.BehindProxy ? ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedFor : ForwardedHeaders.None;
            options.ForwardLimit = 1;
            options.RequireHeaderSymmetry = true;
            options.KnownProxies.Clear(); options.KnownIPNetworks.Clear();
            foreach (var proxy in settings.TrustedProxies)
                options.KnownIPNetworks.Add(new(proxy, proxy.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128));
        });
        builder.Services.AddRateLimiter(AuthenticationRateLimits.Configure);
        return settings;
    }

    public static void UseGoogleAuthenticationBoundary(this WebApplication app, GoogleAuthenticationSettings settings, bool protectPlatform = false, bool protectTenant = false)
    {
        // Resolve through DI so the certificate is disposed with the host.
        _ = app.Services.GetRequiredService<System.Security.Cryptography.X509Certificates.X509Certificate2>();
        // Verify the socket peer before native forwarding replaces RemoteIpAddress.
        var forwardedClient = new object();
        bool Protected(HttpContext context) => context.Request.Path.StartsWithSegments("/auth") || protectPlatform && context.Request.Path.StartsWithSegments("/platform") ||
            protectTenant && context.Request.Path.StartsWithSegments("/api");
        app.Use(async (context, next) =>
        {
            if (!Protected(context)) { await next(context); return; }
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.Pragma = "no-cache";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.OnStarting(() =>
            {
                // The central exception middleware clears response headers before writing errors.
                context.Response.Headers["Referrer-Policy"] = "no-referrer";
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                return Task.CompletedTask;
            });
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
                bodyLimit.MaxRequestBodySize = context.Request.Path.StartsWithSegments("/platform") ? Platform.PlatformLicenseEndpoints.MaximumBodyBytes :
                    context.Request.Path.StartsWithSegments("/api") ? context.GetEndpoint()?.Metadata.GetMetadata<Tenant.TenantRequestPolicy>()?.MaximumBodyBytes ?? Tenant.TenantHttp.MaximumBodyBytes : 16_384;
            if (settings.BehindProxy)
            {
                var peer = context.Connection.RemoteIpAddress;
                if (peer?.IsIPv4MappedToIPv6 == true) peer = peer.MapToIPv4();
                var forwarded = context.Request.Headers["X-Forwarded-For"];
                if (peer is null || !settings.TrustedProxies.Contains(peer) || forwarded.Count != 1 ||
                    !System.Net.IPAddress.TryParse(forwarded[0], out var client) ||
                    client.Equals(System.Net.IPAddress.Any) || client.Equals(System.Net.IPAddress.IPv6Any) ||
                    context.Request.Headers["X-Forwarded-Proto"].Count != 1 || context.Request.Headers["X-Forwarded-Proto"] != "https")
                { await AuthProblem.WriteAsync(context, 403, "auth.origin_denied"); return; }
                context.Items[forwardedClient] = client.IsIPv4MappedToIPv6 ? client.MapToIPv4() : client;
            }
            await next(context);
        });
        app.UseForwardedHeaders();
        app.Use(async (context, next) =>
        {
            if (!Protected(context)) { await next(context); return; }
            var callback = context.Request.Path == GoogleAuthenticationSettings.CallbackPath;
            var platformRequest = protectPlatform && context.Request.Path.StartsWithSegments("/platform");
            var tenantRequest = protectTenant && context.Request.Path.StartsWithSegments("/api");
            var proxy = context.Connection.RemoteIpAddress;
            if (proxy?.IsIPv4MappedToIPv6 == true) proxy = proxy.MapToIPv4();
            if (!context.Request.IsHttps || !string.Equals(context.Request.Host.Value, settings.Origin.Authority, StringComparison.OrdinalIgnoreCase) ||
                (settings.BehindProxy ? proxy is null || !proxy.Equals(context.Items[forwardedClient]) :
                    proxy is null || context.Features.Get<ITlsConnectionFeature>() is null) ||
                (!callback && (context.Request.Headers.Origin.Count > 0 && context.Request.Headers.Origin != settings.Origin.GetLeftPart(UriPartial.Authority) ||
                    context.Request.Headers["Sec-Fetch-Site"] == "cross-site")) || (callback && context.Request.Method != "GET"))
            { await AuthProblem.WriteAsync(context, 403, "auth.origin_denied"); return; }
            // Browsers control Origin and normally omit it on same-origin GET. Only that safe
            // method may use native same-origin/navigation metadata instead; mutations and
            // all mutations still require the exact Origin as well as their CSRF check.
            var sameOriginRead = (tenantRequest || platformRequest) && HttpMethods.IsGet(context.Request.Method) && context.Request.Headers.Origin.Count == 0 &&
                context.Request.Headers["Sec-Fetch-Site"].ToString() is "same-origin" or "none";
            if ((platformRequest || tenantRequest) && ((!sameOriginRead && context.Request.Headers.Origin != settings.Origin.GetLeftPart(UriPartial.Authority)) ||
                context.Request.Headers["Sec-Fetch-Site"].ToString() is not ("" or "same-origin" or "none")))
            { await AuthProblem.WriteAsync(context, 403, "auth.origin_denied"); return; }
            await next(context);
        });
    }

    public static void MapGoogleAuthentication(this WebApplication app, bool extendedPrivilegedSessions)
    {
        app.MapGet("/auth/csrf", (HttpContext context, IAntiforgery csrf) =>
            Results.Json(new { requestToken = csrf.GetAndStoreTokens(context).RequestToken })).WithName("medipos.auth.csrf");
        app.MapPost("/auth/login", async (HttpContext context, IAntiforgery csrf) =>
        {
            if (!await ValidCsrf(context, csrf)) return;
            if (context.Request.Query.TryGetValue("returnUrl", out var target) && target != "/")
            { await AuthProblem.WriteAsync(context, 400, "auth.redirect_denied"); return; }
            var properties = new AuthenticationProperties { RedirectUri = "/" };
            if (context.Request.HasFormContentType && (await context.Request.ReadFormAsync(context.RequestAborted)).ContainsKey("invitationTicket"))
            {
                context.Response.Redirect("/?invitacion=no-disponible");
                return;
            }
            // Revoke the previous session before starting a new round trip; callback creates a fresh session key.
            await context.SignOutAsync(SessionScheme);
            await context.ChallengeAsync(GoogleScheme, properties);
        }).WithName("medipos.auth.login");
        app.MapGet(GoogleAuthenticationSettings.CallbackPath, (HttpContext context) => AuthProblem.WriteAsync(context, 401, "auth.google_failed"))
            .WithName("medipos.auth.callback");
        app.MapGet("/auth/me", async (HttpContext context, MediPOS.Application.Modules.IdentityAccess.Authentication.IAuthenticatedMediPosUser user, TimeProvider clock, ServerSessionTicketStore store, GoogleAuthenticationSettings settings) =>
        {
            var session = await context.AuthenticateAsync(SessionScheme);
            var now = clock.GetUtcNow();
            var displayName = session.Properties?.GetString(ServerSessionTicketStore.DisplayNameProperty);
            return Results.Json(new SessionDetails(user.UserId, session.Properties?.ExpiresUtc, now,
                store.PrivilegedExpiry(context), settings.PreauthorizedEmployeeInvitations, displayName, store.IsCommercialOwner(context), session.Properties?.IssuedUtc));
        })
            .RequireAuthorization().WithName("medipos.auth.me");
        if (extendedPrivilegedSessions)
        {
            app.MapPost("/auth/activity", async (HttpContext context, IAntiforgery csrf, GoogleAuthenticationSettings settings,
                MediPOS.Application.Modules.IdentityAccess.Authentication.IAuthenticatedMediPosUser user, ServerSessionTicketStore store) =>
            {
                if (context.Request.Headers.Origin.Count != 1 || context.Request.Headers.Origin[0] != settings.Origin.GetLeftPart(UriPartial.Authority))
                { await AuthProblem.WriteAsync(context, 403, "auth.origin_denied"); return; }
                if (!await ValidCsrf(context, csrf)) return;
                if (user.UserId is not { } userId || store.PrivilegedExpiry(context) is null ||
                    !await AllowsActivityAsync(context, userId, store.IsCommercialOwner(context)))
                { await AuthProblem.WriteAsync(context, 403, "auth.activity_denied"); return; }
                if (!store.RegisterActivity(context, userId))
                { await AuthProblem.WriteAsync(context, 401, "auth.session_required"); return; }
                context.Response.StatusCode = StatusCodes.Status204NoContent;
            }).RequireAuthorization().WithName("medipos.auth.activity");
        }
        app.MapPost("/auth/logout", async (HttpContext context, IAntiforgery csrf) =>
        {
            if (!await ValidCsrf(context, csrf)) return;
            await context.SignOutAsync(SessionScheme);
            context.Response.StatusCode = StatusCodes.Status204NoContent;
        }).WithName("medipos.auth.logout");
    }
    private sealed record SessionDetails(Guid? UserId, DateTimeOffset? ExpiresAtUtc, DateTimeOffset ServerTimeUtc,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ActivityExpiresAtUtc,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool PreauthorizedEmployeeInvitations,
        string? DisplayName, bool CommercialOwnerActivity, DateTimeOffset? IssuedAtUtc);

    private static async Task<bool> AllowsActivityAsync(HttpContext context, Guid userId, bool commercialOwner)
    {
        if (!commercialOwner) return await PrivilegedSessionAccess.AllowsAsync(context, userId, context.RequestAborted);
        if (context.Request.Query["tenantId"] is not { Count: 1 } tenantValue ||
            !Guid.TryParseExact(tenantValue[0], "D", out var tenantId) || tenantId == Guid.Empty) return false;
        var branchValue = context.Request.Query["branchId"];
        Guid? branch = null;
        if (branchValue.Count > 0)
        {
            if (branchValue.Count != 1 || !Guid.TryParseExact(branchValue[0], "D", out var id) || id == Guid.Empty) return false;
            branch = id;
        }
        var clock = context.RequestServices.GetRequiredService<TimeProvider>();
        var resolver = context.RequestServices.GetRequiredService<ResolveAccessContextHandler>();
        var access = await resolver.HandleAsync(tenantId, branch, clock.GetUtcNow(), context.RequestAborted);
        return access.IsAllowed && access.Context is { Role: TenantRole.Owner } current && current.UserId == userId;
    }

    private static async Task<bool> ValidCsrf(HttpContext context, IAntiforgery csrf)
    {
        try { await csrf.ValidateRequestAsync(context); return true; }
        catch (AntiforgeryValidationException) { await AuthProblem.WriteAsync(context, 400, "auth.csrf_invalid"); return false; }
    }
}

internal static class AuthProblem
{
    internal static Task WriteAsync(HttpContext context, int status, string code)
    {
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";
        var problem = new ProblemDetails { Status = status, Title = "Authentication request could not be completed." };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = ApplicationExceptionHandler.GetTraceId(context);
        return context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", context.RequestAborted);
    }
}
