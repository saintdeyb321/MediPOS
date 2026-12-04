using MediPOS.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MediPOS.UnitTests.Modules.TenancyLicensing;

public sealed class PlatformOverviewConfigurationTests
{
    private const string Runtime = "Host=localhost;Port=5432;Database=medipos_test;Username=medipos_runtime";

    [Theory]
    [InlineData(null)]
    [InlineData("Host=localhost;Port=5432;Database=medipos_test;Username=medipos_runtime;SSL Mode=VerifyFull")]
    [InlineData("Host=localhost;Port=5432;Database=medipos_test;Username=medipos_platform_overview_reader;SSL Mode=Require")]
    [InlineData("Host=localhost;Port=5433;Database=medipos_test;Username=medipos_platform_overview_reader;SSL Mode=VerifyFull")]
    [InlineData("Host=localhost;Port=5432;Database=foreign_test;Username=medipos_platform_overview_reader;SSL Mode=VerifyFull")]
    public void EnabledOverviewRejectsAnUnscopedOrUnderprotectedDatabasePrincipal(string? reader)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MediPosDatabase"] = Runtime,
            ["ConnectionStrings:PlatformOverview"] = reader,
            ["PlatformApi:GlobalOverview"] = "true",
        }).Build();
        var failure = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuration));
        Assert.Contains("dedicated reader", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Runtime, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExpandedSearchCannotUseTheCommercialRuntimeWithoutTheDedicatedReader()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MediPosDatabase"] = Runtime,
            ["PlatformApi:DirectorySearch"] = "true",
        }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(config));
    }

    [Fact]
    public void DedicatedTlsPrincipalAndDisabledDefaultCanBeComposedWithoutOpeningADatabase()
    {
        var restricted = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MediPosDatabase"] = Runtime,
            ["ConnectionStrings:PlatformOverview"] = "Host=localhost;Port=5432;Database=medipos_test;Username=medipos_platform_overview_reader;SSL Mode=VerifyFull",
            ["PlatformApi:GlobalOverview"] = "true",
        }).Build();
        Assert.NotEmpty(new ServiceCollection().AddInfrastructure(restricted));

        var disabled = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MediPosDatabase"] = Runtime,
        }).Build();
        Assert.NotEmpty(new ServiceCollection().AddInfrastructure(disabled));
    }
}
