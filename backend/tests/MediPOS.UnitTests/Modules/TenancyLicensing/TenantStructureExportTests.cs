using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.TenancyLicensing;

namespace MediPOS.UnitTests.Modules.TenancyLicensing;

public sealed class TenantStructureExportTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DownloadAndReplayDeliverTheSameBytesAndAuditOnlyTheArchiveHash()
    {
        var source = new Source();
        var security = new Authority(source);
        var receipts = new Receipts();
        var exports = new TenantStructureExport(security, receipts, source);
        var request = Guid.NewGuid();
        var generated = await exports.HandleAsync(source.Tenant, source.Branch, security.Actor, request, true, Token);
        var downloaded = await exports.HandleAsync(source.Tenant, source.Branch, security.Actor, request, false, Token);
        var replayed = await exports.HandleAsync(source.Tenant, source.Branch, security.Actor, request, true, Token);
        Assert.Equal(generated, downloaded);
        Assert.Equal(generated, replayed);
        Assert.Equal(1, receipts.Writes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(generated)), JsonSerializer.Deserialize<string>(receipts.Saved!.ResultJson));

        using var zip = new ZipArchive(new MemoryStream(generated));
        Assert.Equal(5, zip.Entries.Count);
        using var manifest = await JsonDocument.ParseAsync(zip.GetEntry("manifest.json")!.Open(), cancellationToken: Token);
        Assert.Equal(1, manifest.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(source.Tenant, manifest.RootElement.GetProperty("tenantId").GetGuid());
        Assert.Equal(request, manifest.RootElement.GetProperty("requestId").GetGuid());
        foreach (var row in manifest.RootElement.GetProperty("tables").EnumerateArray())
        {
            await using var entry = zip.GetEntry(row.GetProperty("file").GetString()!)!.Open();
            using var bytes = new MemoryStream();
            await entry.CopyToAsync(bytes, Token);
            Assert.Equal(row.GetProperty("sha256").GetString(), Convert.ToHexString(SHA256.HashData(bytes.ToArray())));
            using var data = JsonDocument.Parse(bytes.ToArray());
            Assert.Equal(row.GetProperty("rows").GetInt32(), data.RootElement.GetArrayLength());
        }
        source.Snapshot = source.Snapshot with { Tenant = source.Snapshot.Tenant with { TradingName = "Synthetic modified tenant" } };
        var conflict = await Assert.ThrowsAsync<ApplicationErrorException>(
            () => exports.HandleAsync(source.Tenant, source.Branch, security.Actor, request, false, Token));
        Assert.Equal("export.snapshot_changed", conflict.Error.Code);
        Assert.Equal(1, receipts.Writes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RejectsForeignTenantAndOrphanRelations(bool foreign)
    {
        var source = new Source();
        var row = source.Snapshot.Branches.Single();
        var snapshot = source.Snapshot with
        {
            Branches = [foreign ? row with { TenantId = Guid.NewGuid() } : row with { LegalEntityId = Guid.NewGuid() }]
        };
        Assert.Equal("export.snapshot_invalid", Assert.Throws<ApplicationErrorException>(
            () => TenantStructureArchive.Create(source.Tenant, Guid.NewGuid(), snapshot)).Error.Code);
    }

    [Fact]
    public async Task DeniesForeignOwnerAndRechecksAuthorityBeforeDownload()
    {
        var source = new Source();
        var receipts = new Receipts();
        var security = new Authority(source);
        var exports = new TenantStructureExport(security, receipts, source);
        var request = Guid.NewGuid();
        await Assert.ThrowsAsync<ApplicationErrorException>(
            () => exports.HandleAsync(Guid.NewGuid(), source.Branch, security.Actor, request, true, Token));
        Assert.Equal(0, receipts.Writes);
        await exports.HandleAsync(source.Tenant, source.Branch, security.Actor, request, true, Token);
        security.ChangeMembership = true;
        var forbidden = await Assert.ThrowsAsync<ApplicationErrorException>(
            () => exports.HandleAsync(source.Tenant, source.Branch, security.Actor, request, false, Token));
        Assert.Equal("export.authority_changed", forbidden.Error.Code);
        Assert.Equal(1, receipts.Writes);
    }

    private sealed class Source : ITenantStructureSnapshotReader
    {
        internal Guid Tenant { get; } = Guid.NewGuid();
        internal Guid Branch { get; } = Guid.NewGuid();
        internal TenantStructureSnapshot Snapshot { get; set; }

        internal Source()
        {
            var entity = Guid.NewGuid();
            Snapshot = new(new(Tenant, "Synthetic tenant", At), new(Guid.NewGuid(), Tenant, LicenseStatus.Active, At, At.AddDays(7), 1),
                [new(entity, Tenant, "Synthetic entity", "synthetic", At)], [new(Branch, Tenant, entity, "Synthetic branch", false, At)]);
        }

        public Task<TenantStructureSnapshot> ReadAsync(Guid tenantId, CancellationToken token) => Task.FromResult(Snapshot);
        public Task<byte[]> ReadCommercialAsync(TenantExportKey key, CancellationToken token) => throw new NotSupportedException();
    }

    private sealed class Authority(Source source) : ITenantOperationAuthorizer
    {
        internal Guid Actor { get; } = Guid.NewGuid();
        private readonly Guid _member = Guid.NewGuid();
        private int _reads;
        internal bool ChangeMembership { get; set; }

        public Task<AccessContext> RequireAsync(Guid tenantId, Guid? branchId, Guid? actorId, TenantOperation operation, CancellationToken token)
        {
            if (tenantId != source.Tenant || branchId != source.Branch || actorId != Actor || operation != TenantOperation.Administration)
                throw new ApplicationErrorException(new("access.forbidden", ErrorCategory.Forbidden, "Denied"));
            var membership = ChangeMembership && ++_reads == 2 ? Guid.NewGuid() : _member;
            return Task.FromResult(new AccessContext(Actor, tenantId, membership, TenantRole.Owner, branchId, true, true,
                LicenseStatus.Active, At, At.AddDays(7), true, At));
        }

        public Task<AccessContext> IdentifyForBranchLookupAsync(Guid tenantId, Guid? actorId, TenantOperation operation, CancellationToken token) =>
            throw new NotSupportedException();
    }

    private sealed class Receipts : IRecoverableOperations
    {
        internal OperationReceipt? Saved { get; private set; }
        internal int Writes { get; private set; }

        public async Task<OperationReceipt> ExecuteAsync(Guid tenantId, Guid branchId, Guid requestId, string kind, string payloadHash,
            Func<CancellationToken, Task<string>> execute, CancellationToken token)
        {
            if (Saved is null)
            {
                Saved = new(requestId, kind, await execute(token));
                Writes++;
            }
            return Saved;
        }

        public Task<OperationReceipt> ReadAsync(Guid tenantId, Guid branchId, Guid requestId, CancellationToken token) => Task.FromResult(Saved!);
    }
}
