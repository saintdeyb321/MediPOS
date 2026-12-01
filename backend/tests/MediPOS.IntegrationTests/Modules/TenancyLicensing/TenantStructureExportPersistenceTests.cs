using System.IO.Compression;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using Microsoft.Extensions.DependencyInjection;

namespace MediPOS.IntegrationTests.Modules.TenancyLicensing;

[Collection("PostgreSQL")]
[Trait("Category", "PostgreSql")]
public sealed class TenantStructureExportPersistenceTests(PostgreSqlFixture fixture)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RealRuntimeExportsOnlyTheOwnerTenantAndRecoversTheAcknowledgedBytes()
    {
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture);
        await using var first = seed.CreateAsyncScope();
        await using var second = seed.CreateAsyncScope();
        var own = await IdentityAccessTestSetup.CreateAsync(first.ServiceProvider, TenantRole.Owner);
        var foreign = await IdentityAccessTestSetup.CreateAsync(second.ServiceProvider, TenantRole.Owner);
        await using var runtime = IdentityAccessTestSetup.CreateServices(fixture, fixtureAuthorization: false);

        async Task<byte[]> Download(Guid tenant, Guid branch, Guid actor, Guid key, bool create)
        {
            await using var scope = runtime.CreateAsyncScope();
            ((IdentityAccessTestSetup.TestServerSession)scope.ServiceProvider.GetRequiredService<IAuthenticatedMediPosUser>()).UserId = actor;
            return await scope.ServiceProvider.GetRequiredService<TenantStructureExport>().HandleAsync(tenant, branch, actor, key, create, Token);
        }

        var request = Guid.NewGuid();
        var original = await Download(own.TenantId, own.BranchId, own.UserId, request, true);
        Assert.Equal(original, await Download(own.TenantId, own.BranchId, own.UserId, request, false));
        Assert.Equal(original, await Download(own.TenantId, own.BranchId, own.UserId, request, true));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Download(own.TenantId, foreign.BranchId, own.UserId, request, false));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Download(own.TenantId, own.BranchId, foreign.UserId, request, false));
        using var archive = new ZipArchive(new MemoryStream(original));
        await using var rows = archive.GetEntry("branches.json")!.Open();
        using var json = await JsonDocument.ParseAsync(rows, cancellationToken: Token);
        var branch = Assert.Single(json.RootElement.EnumerateArray());
        Assert.Equal(own.TenantId, branch.GetProperty("tenantId").GetGuid());
        Assert.Equal(own.BranchId, branch.GetProperty("id").GetGuid());
        Assert.Null(archive.GetEntry("users.json"));
        Assert.Null(archive.GetEntry("tenant_operation_receipts.json"));
    }
}
