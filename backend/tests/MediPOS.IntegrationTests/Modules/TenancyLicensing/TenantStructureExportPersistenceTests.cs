using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.IntegrationTests.Modules.IdentityAccess;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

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

    [Fact]
    public async Task CommercialArchiveKeepsExactNumbersAndOriginalLeaseAfterSourceChanges()
    {
        var now = DateTimeOffset.UtcNow;
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System);
        await using var first = seed.CreateAsyncScope();
        await using var second = seed.CreateAsyncScope();
        var own = await IdentityAccessTestSetup.CreateAsync(first.ServiceProvider, TenantRole.Owner, now);
        var foreign = await IdentityAccessTestSetup.CreateAsync(second.ServiceProvider, TenantRole.Owner, now);
        var category = Category.Create("Synthetic export " + Guid.NewGuid().ToString("N"), now);
        await using (var db = fixture.CreateContext())
        {
            db.Categories.Add(category);
            await db.SaveChangesAsync(Token);
        }
        const decimal price = 12345678901234.5678m;
        var product = await AddProductAsync(own.TenantId, category.Id, price, now);
        await AddProductAsync(foreign.TenantId, category.Id, 8m, now);
        await using var runtime = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System, fixtureAuthorization: false);
        var protector = new TestProtection();
        var key = new TenantExportKey(own.TenantId, own.BranchId, own.UserId, Guid.NewGuid());

        async Task<byte[]> Download(TenantExportKey request, bool create)
        {
            await using var scope = runtime.CreateAsyncScope();
            var services = scope.ServiceProvider;
            ((IdentityAccessTestSetup.TestServerSession)services.GetRequiredService<IAuthenticatedMediPosUser>()).UserId = request.ActorId;
            var export = new TenantCommercialExport(services.GetRequiredService<ITenantOperationAuthorizer>(),
                services.GetRequiredService<IRecoverableOperations>(), services.GetRequiredService<ITenantStructureSnapshotReader>(),
                services.GetRequiredService<ITenantExportArtifactStore>(), protector, new(TimeSpan.FromHours(1)), TimeProvider.System);
            return await export.HandleAsync(request, create, Token);
        }

        var original = await Download(key, true);
        await AddProductAsync(own.TenantId, category.Id, 9m, now);
        Assert.Equal(original, await Download(key, false));
        Assert.Equal(original, await Download(key, true));
        await Assert.ThrowsAsync<ApplicationErrorException>(() => Download(key with { ActorId = foreign.UserId }, false));

        using var archive = new ZipArchive(new MemoryStream(original));
        await using (var manifestStream = archive.GetEntry("manifest.json")!.Open())
        {
            using var manifest = await JsonDocument.ParseAsync(manifestStream, cancellationToken: Token);
            Assert.Equal(2, manifest.RootElement.GetProperty("version").GetInt32());
            Assert.Contains(manifest.RootElement.GetProperty("exclusions").EnumerateArray(), value => value.GetString() == "global_identities");
            Assert.Contains(manifest.RootElement.GetProperty("externalReferences").EnumerateArray(), value =>
                value.GetProperty("column").GetString() == "global_product_id");
            Assert.Contains(manifest.RootElement.GetProperty("relations").EnumerateArray(), value =>
                value.GetProperty("source").GetString() == "audit_logs" && value.GetProperty("target").GetString() == "memberships");
        }
        await using (var membershipStream = archive.GetEntry("memberships.jsonl")!.Open())
        using (var membershipReader = new StreamReader(membershipStream))
        using (var membership = JsonDocument.Parse((await membershipReader.ReadLineAsync(Token))!))
        {
            Assert.Equal(own.MembershipId, membership.RootElement.GetProperty("id").GetGuid());
            Assert.False(membership.RootElement.TryGetProperty("user_id", out _));
        }
        await using var rows = archive.GetEntry("business_products.jsonl")!.Open();
        using var lines = new StreamReader(rows);
        using var json = JsonDocument.Parse((await lines.ReadLineAsync(Token))!);
        Assert.Equal(product, json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(price, json.RootElement.GetProperty("retail_price").GetDecimal());
        Assert.Null(await lines.ReadLineAsync(Token));
        Assert.Null(archive.GetEntry("users.jsonl"));
        Assert.Null(archive.GetEntry("tenant_export_artifacts.jsonl"));
        await using var check = fixture.CreateContext(own.TenantId);
        Assert.Equal(1, await check.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM public.tenant_export_artifacts WHERE tenant_id={own.TenantId}").SingleAsync(Token));

        await using (var overwrite = await check.Database.BeginTransactionAsync(Token))
        {
            var denied = await Assert.ThrowsAsync<PostgresException>(() => check.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE public.tenant_export_artifacts SET protected_content={new byte[] { 1 }} WHERE tenant_id={own.TenantId}", Token));
            Assert.Equal(PostgresErrorCodes.CheckViolation, denied.SqlState);
            await overwrite.RollbackAsync(Token);
        }

        var orphan = Guid.NewGuid();
        await using (var incomplete = await check.Database.BeginTransactionAsync(Token))
        {
            var changed = await check.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.tenant_export_artifacts(tenant_id, slot, branch_id, actor_id, request_id, expires_at, protected_content)
                VALUES ({own.TenantId}, 2, {own.BranchId}, {own.UserId}, {orphan}, {now.AddHours(1)}, {new byte[] { 1 }})
                """, Token);
            Assert.Equal(1, changed);
            var denied = await Assert.ThrowsAsync<PostgresException>(() => incomplete.CommitAsync(Token));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, denied.SqlState);
        }
        await using var persisted = fixture.CreateContext(own.TenantId);
        Assert.Equal(0, await persisted.Database.SqlQuery<long>($"""
            SELECT count(*) AS "Value" FROM public.tenant_export_artifacts WHERE request_id={orphan}
            """).SingleAsync(Token));
        Assert.Equal(original, await Download(key, false));
    }

    [Fact]
    public async Task MultipartCustodyCommitsWithReceiptAndReadsOnlyOriginalSnapshot()
    {
        var now = DateTimeOffset.UtcNow;
        await using var seed = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System);
        await using var first = seed.CreateAsyncScope();
        await using var second = seed.CreateAsyncScope();
        var own = await IdentityAccessTestSetup.CreateAsync(first.ServiceProvider, TenantRole.Owner, now);
        var foreign = await IdentityAccessTestSetup.CreateAsync(second.ServiceProvider, TenantRole.Owner, now);
        var category = Category.Create("Synthetic multipart " + Guid.NewGuid().ToString("N"), now);
        await using (var db = fixture.CreateContext())
        {
            db.Categories.Add(category);
            await db.SaveChangesAsync(Token);
        }
        const decimal price = 12.3456m;
        var product = await AddProductAsync(own.TenantId, category.Id, price, now);
        await AddProductAsync(foreign.TenantId, category.Id, 8m, now);
        await using var runtime = IdentityAccessTestSetup.CreateServices(fixture, TimeProvider.System, fixtureAuthorization: false);
        var protector = new TestProtection();
        var key = new TenantExportKey(own.TenantId, own.BranchId, own.UserId, Guid.NewGuid());
        var original = await UseAsync(key, handler => handler.ManifestAsync(key, true, Token));
        await AddProductAsync(own.TenantId, category.Id, 9m, now);
        Assert.Equal(original.Sha256, (await UseAsync(key, handler => handler.ManifestAsync(key, false, Token))).Sha256);
        Assert.Equal(original.Sha256, (await UseAsync(key, handler => handler.ManifestAsync(key, true, Token))).Sha256);
        var parallel = key with { RequestId = Guid.NewGuid() };
        var busy = await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            UseAsync(parallel, handler => handler.ManifestAsync(parallel, true, Token)));
        Assert.Equal("export.capacity", busy.Error.Code);
        await Assert.ThrowsAsync<ApplicationErrorException>(() =>
            UseAsync(key with { ActorId = foreign.UserId }, handler => handler.ReadPartAsync(key with { ActorId = foreign.UserId }, 1, Token)));

        using var bytes = new MemoryStream();
        foreach (var part in original.Parts)
            await bytes.WriteAsync(await UseAsync(key, handler => handler.ReadPartAsync(key, part.Number, Token)), Token);
        Assert.Equal(original.Sha256, Convert.ToHexString(SHA256.HashData(bytes.ToArray())));
        using var archive = new ZipArchive(bytes);
        await using var rows = archive.GetEntry("business_products.jsonl")!.Open();
        using var lines = new StreamReader(rows);
        using var json = JsonDocument.Parse((await lines.ReadLineAsync(Token))!);
        Assert.Equal(product, json.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(price, json.RootElement.GetProperty("retail_price").GetDecimal());
        Assert.Null(await lines.ReadLineAsync(Token));
        Assert.Null(archive.GetEntry("tenant_export_parts.jsonl"));

        await using var check = fixture.CreateContext(own.TenantId);
        Assert.Equal((long)original.Parts.Length, await check.Database.SqlQuery<long>($"""
            SELECT count(*) AS "Value" FROM public.tenant_export_parts WHERE request_id={key.RequestId}
            """).SingleAsync(Token));
        var orphan = Guid.NewGuid();
        await using (var incomplete = await check.Database.BeginTransactionAsync(Token))
        {
            Assert.Equal(1, await check.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO public.tenant_export_parts(tenant_id, part, branch_id, actor_id, request_id, expires_at, protected_content)
                VALUES ({own.TenantId}, 128, {own.BranchId}, {own.UserId}, {orphan}, {now.AddHours(1)}, {new byte[] { 1 }})
                """, Token));
            var denied = await Assert.ThrowsAsync<PostgresException>(() => incomplete.CommitAsync(Token));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, denied.SqlState);
        }
        await using var verify = fixture.CreateContext(own.TenantId);
        Assert.Equal(0L, await verify.Database.SqlQuery<long>($"""
            SELECT count(*) AS "Value" FROM public.tenant_export_parts WHERE request_id={orphan}
            """).SingleAsync(Token));

        async Task<T> UseAsync<T>(TenantExportKey request, Func<TenantExportParts, Task<T>> invoke)
        {
            await using var scope = runtime.CreateAsyncScope();
            var services = scope.ServiceProvider;
            ((IdentityAccessTestSetup.TestServerSession)services.GetRequiredService<IAuthenticatedMediPosUser>()).UserId = request.ActorId;
            return await invoke(new TenantExportParts(services.GetRequiredService<ITenantOperationAuthorizer>(),
                services.GetRequiredService<IRecoverableOperations>(), services.GetRequiredService<ITenantStructureSnapshotReader>(),
                services.GetRequiredService<ITenantExportPartStore>(), protector, new(TimeSpan.FromHours(1)), TimeProvider.System));
        }
    }

    private async Task<Guid> AddProductAsync(Guid tenant, Guid category, decimal price, DateTimeOffset now)
    {
        await using var db = fixture.CreateContext(tenant);
        var product = BusinessProduct.CreateLocal(tenant, Guid.NewGuid().ToString("N"), ProductType.Retail,
            "Synthetic export product", category, "Synthetic brand", null, null, price, null, now);
        db.BusinessProducts.Add(product);
        await db.SaveChangesAsync(Token);
        return product.Id;
    }

    private sealed class TestProtection : ITenantExportProtector
    {
        private readonly IDataProtector _protector = new EphemeralDataProtectionProvider().CreateProtector("isolated-pg-export");
        public byte[] Protect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content) => _protector.Protect(content);
        public byte[] Unprotect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content) => _protector.Unprotect(content);
    }

}
