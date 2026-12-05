using MediPOS.Api.Authentication;
using MediPOS.Application.Tenancy;
using MediPOS.Infrastructure.Persistence;
using MediPOS.TestSupport;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace MediPOS.E2E;

public sealed class BrowserPreflightTests
{
    [Theory]
    [InlineData("ConnectionStrings__MediPosDatabase")]
    [InlineData("CUSTOMCONNSTR_MediPosDatabase")]
    [InlineData("Authentication:Google:ClientSecret")]
    [InlineData("AspNetCore_Urls")]
    [InlineData("DOCKER_HOST")]
    [InlineData("TESTCONTAINERS_HOST_OVERRIDE")]
    [InlineData("PGHOST")]
    [InlineData("ForwardedHeaders_Enabled")]
    public void RefusesAmbientOverrides(string key) =>
        Assert.Throws<InvalidOperationException>(() => BrowserHost.RejectAmbientConfiguration([key]));

    [Fact]
    public void PermitsRunnerInputsWithoutOperationalConfiguration() =>
        BrowserHost.RejectAmbientConfiguration(["MEDIPOS_E2E_BUILD", "MEDIPOS_E2E_SHA", "MEDIPOS_E2E_MODE", "PATH", "DOTNET_NOLOGO", "__COMPAT_LAYER"]);

    [Fact]
    public void AccessOvernightScheduleQueryTranslatesWithoutConnecting()
    {
        using var context = new MediPosDbContext(new DbContextOptionsBuilder<MediPosDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=9;Database=unused_translation_only;Username=unused").Options, new TenantDataContext());
        context.SelectTenant(Guid.NewGuid());
        var sql = CashPilotTests.OvernightSchedules(context, Guid.NewGuid()).ToQueryString();
        Assert.Contains("start_time > ", sql, StringComparison.Ordinal);
        Assert.Contains("end_time", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccessUsesSyntheticOidcMetadataBeforeTheFrameworkBuildsTheManager()
    {
        using var provider = new SyntheticOidcProvider("https://localhost/auth/google/callback");
        var services = new ServiceCollection();
        services.AddAuthentication().AddOpenIdConnect(GoogleAuthenticationRegistration.GoogleScheme, options =>
        {
            options.Authority = "https://accounts.google.com";
            options.ClientId = SyntheticOidcProvider.ClientId;
        });
        BrowserHost.ConfigureSyntheticOidc(services, provider);
        await using var app = services.BuildServiceProvider();
        var options = app.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(GoogleAuthenticationRegistration.GoogleScheme);
        // Check the type before reading metadata so a regression never sends a real request.
        var manager = Assert.IsType<StaticConfigurationManager<OpenIdConnectConfiguration>>(options.ConfigurationManager);
        Assert.Same(options.Configuration, await manager.GetConfigurationAsync(TestContext.Current.CancellationToken));
    }
}
