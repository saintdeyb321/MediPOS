using MediPOS.Api.Authentication;
using MediPOS.Api.Errors;
using MediPOS.Api.Hosting;
using MediPOS.Api.Observability;
using MediPOS.Api.Platform;
using MediPOS.Api.Tenant;
using MediPOS.Infrastructure;

var app = Program.CreateApplication(args);
app.Run();

public partial class Program
{
    // The real composition is inspectable without opening sockets or connecting to PostgreSQL.
    public static WebApplication CreateApplication(string[] args, Action<IServiceCollection>? configureServices = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddApplicationProblemDetails();
        builder.Services.AddInfrastructure(builder.Configuration);
        builder.AddBackendObservability();
        var authentication = builder.AddGoogleAuthentication();
        var platform = PlatformAdministrationSettings.Read(builder.Configuration, authentication is not null, builder.Environment.IsProduction(), builder.Environment.IsDevelopment());
        if (platform is not null)
        {
            builder.Services.AddSingleton(platform);
            builder.Services.AddScoped<MediPOS.Application.Modules.IdentityAccess.Authentication.IPlatformAdministration, SessionPlatformAdministration>();
        }
        var platformApi = PlatformApiSettings.IsEnabled(builder.Configuration, builder.Environment.IsProduction(), authentication is not null, platform is not null, platform?.IsLocalDevelopment == true);
        if (platform?.IsLocalDevelopment == true) LocalDevelopmentPlatform.Configure(builder);
        if (platformApi) builder.Services.AddSingleton<PlatformApiRateLimiter>();
        var officialCatalog = OfficialCatalogWeb.AddIfEnabled(builder.Services, builder.Configuration, platformApi,
            platform?.IsLocalDevelopment == true && LocalDevelopmentPlatform.UsesIsolatedDatabase(builder.Configuration));
        var tenantApi = TenantApiSettings.IsEnabled(builder.Configuration, authentication is not null);
        if (tenantApi)
        {
            builder.Services.AddSingleton<TenantApiRateLimiter>();
            if (TenantEndpoints.CommercialExportEnabled(builder.Configuration))
                TenantEndpoints.AddCommercialExport(builder.Services, builder.Configuration);
            // OpenAPI composes schemas deeper than an individual request. Incoming tenant JSON
            // still uses TenantHttp's separate options and explicit document limit of 12.
            builder.Services.ConfigureHttpJsonOptions(options => TenantHttp.ConfigureJson(options.SerializerOptions, maximumDepth: 64));
        }
        configureServices?.Invoke(builder.Services);

        if (builder.Environment.IsDevelopment()) builder.Services.AddOpenApi(TenantOpenApi.Configure);

        var application = builder.Build();
        if (platform?.IsLocalDevelopment == true) application.UseLocalDevelopmentPlatformBoundary();
        application.UseRouting();
        application.UseMiddleware<RequestObservationMiddleware>();
        application.UseExceptionHandler(new ExceptionHandlerOptions { SuppressDiagnosticsCallback = _ => true });
        application.UseStatusCodePages();
        if (authentication is not null) application.UseGoogleAuthenticationBoundary(authentication, platformApi, tenantApi);
        application.UseRateLimiter();
        if (authentication is not null)
        {
            application.UseAuthentication();
            application.UseAuthorization();
            application.MapGoogleAuthentication(authentication.ExtendedPrivilegedSessions || authentication.CommercialSessions);
            if (platformApi) application.MapPlatformLicenseEndpoints();
            if (officialCatalog) application.MapOfficialCatalogWeb();
            if (tenantApi) application.MapTenantEndpoints();
        }

        if (application.Environment.IsDevelopment()) application.MapOpenApi();
        application.MapBackendHealth();
        application.MapLocalFrontend();
        application.MapPublishedFrontend();
        return application;
    }
}
