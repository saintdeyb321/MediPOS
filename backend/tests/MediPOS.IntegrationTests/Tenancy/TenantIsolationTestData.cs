using MediPOS.Application.Modules.Branches.CreateBranch;
using MediPOS.Application.Modules.Catalog.CreateLocalBusinessProduct;
using MediPOS.Application.Modules.Catalog.ReplaceProductUnits;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.IdentityAccess.SetMembershipBranches;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.IntegrationTests.Modules.Cash;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MediPOS.IntegrationTests.Tenancy;

internal static class TenantIsolationTestData
{
    internal static async Task<(TenantRows A, TenantRows B)> CreatePairAsync(PostgreSqlFixture fixture)
    {
        await using var services = IdentityAccessTestSetup.CreateServices(fixture);
        return (await CreateRowsAsync(services, fixture), await CreateRowsAsync(services, fixture));
    }

    private static async Task<TenantRows> CreateRowsAsync(IServiceProvider services, PostgreSqlFixture fixture)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var setup = await IdentityAccessTestSetup.CreateAsync(provider);
        var owner = await CashSessionTestData.AddOwnerAsync(provider, setup);
        setup = setup with { ActorId = owner };
        await provider.GetRequiredService<SetMembershipBranchesHandler>().HandleAsync(
            new(setup.TenantId, setup.MembershipId, [setup.BranchId], Guid.NewGuid()), TestContext.Current.CancellationToken);
        await provider.GetRequiredService<ReplaceWorkScheduleHandler>().HandleAsync(
            new(setup.TenantId, setup.MembershipId, [new(DayOfWeek.Tuesday, new(9, 0), new(18, 0))], owner), TestContext.Current.CancellationToken);
        var context = provider.GetRequiredService<MediPOS.Infrastructure.Persistence.MediPosDbContext>();
        var legalId = await context.Branches.Where(value => value.Id == setup.BranchId).Select(value => value.LegalEntityId)
            .SingleAsync(TestContext.Current.CancellationToken);
        var spare = await provider.GetRequiredService<CreateBranchHandler>().HandleAsync(
            new(setup.TenantId, legalId, "Spare", Guid.NewGuid()), TestContext.Current.CancellationToken);
        var windowId = await context.WorkSchedules.Select(value => value.Id).SingleAsync(TestContext.Current.CancellationToken);
        var category = Category.Create($"Retail {setup.TenantId:N}", DateTimeOffset.UtcNow);
        await using (var global = fixture.CreateContext())
        {
            global.Categories.Add(category);
            await global.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        var product = await provider.GetRequiredService<CreateLocalBusinessProductHandler>().HandleAsync(
            new(setup.TenantId, "R1", ProductType.Retail, "Local retail", category.Id, "Brand", null, null, 0m, null, setup.ActorId),
            TestContext.Current.CancellationToken);
        await provider.GetRequiredService<VersionedProductUnitsFixture>().HandleAsync(
            new(setup.TenantId, product.Id, [new("Base", 1m, true), new("Blíster", 10m, false)], setup.ActorId), TestContext.Current.CancellationToken);
        return new TenantRows(setup, legalId, spare.Id, windowId, category.Id, product.Id);
    }

    internal sealed record TenantRows(IdentityAccessTestSetup.Setup Identity, Guid LegalEntityId, Guid SpareBranchId, Guid ScheduleId, Guid CategoryId, Guid BusinessProductId)
    {
        internal Guid TenantId => Identity.TenantId;
    }
}
