using System.IO.Compression;
using System.Security.Cryptography;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.TenancyLicensing;
using Microsoft.AspNetCore.DataProtection;

namespace MediPOS.UnitTests.Modules.TenancyLicensing;

public sealed class TenantCommercialExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OriginalSurvivesChangedCommercialRowsAndLostResponseWithoutAnotherSnapshot()
    {
        var fixture = new Fixture();
        var export = fixture.CreateHandler();
        await export.HandleAsync(fixture.Key, true, Token);
        fixture.Snapshot = [7, 8, 9];
        var resumed = fixture.CreateHandler();
        Assert.Equal(new byte[] { 1, 2, 3 }, await resumed.HandleAsync(fixture.Key, false, Token));
        Assert.Equal(new byte[] { 1, 2, 3 }, await resumed.HandleAsync(fixture.Key, true, Token));
        Assert.Equal(1, fixture.SnapshotReads);
        Assert.Equal(1, fixture.Saves);
        Assert.False(fixture.Artifact!.ProtectedContent.SequenceEqual(new byte[] { 1, 2, 3 }));
    }

    [Fact]
    public async Task ExpiredTamperedAndRevokedArtifactsAreDeniedWithoutWriting()
    {
        var fixture = new Fixture();
        var export = fixture.CreateHandler();
        await export.HandleAsync(fixture.Key, true, Token);
        var saved = fixture.Artifact!;
        fixture.Denied = true;
        Assert.Equal("access.forbidden", (await Assert.ThrowsAsync<ApplicationErrorException>(
            () => export.HandleAsync(fixture.Key, false, Token))).Error.Code);
        fixture.Denied = false;
        fixture.Artifact = saved with { ProtectedContent = [1, 2, 3] };
        Assert.Equal("export.integrity", (await Assert.ThrowsAsync<ApplicationErrorException>(
            () => export.HandleAsync(fixture.Key, false, Token))).Error.Code);
        fixture.Artifact = saved;
        fixture.Now = saved.ExpiresAt;
        Assert.Equal("export.unavailable", (await Assert.ThrowsAsync<ApplicationErrorException>(
            () => export.HandleAsync(fixture.Key, false, Token))).Error.Code);
        Assert.Equal(1, fixture.Saves);
        Assert.Equal(1, fixture.SnapshotReads);
    }

    [Fact]
    public async Task ArchiveSizeLimitFailsBeforeCustodyOrReceipt()
    {
        var fixture = new Fixture { Snapshot = new byte[TenantCommercialExport.MaximumArchiveBytes + 1] };
        var export = fixture.CreateHandler();
        var error = await Assert.ThrowsAsync<ApplicationErrorException>(() => export.HandleAsync(fixture.Key, true, Token));
        Assert.Equal("export.too_large", error.Error.Code);
        Assert.Null(fixture.Receipt);
        Assert.Equal(0, fixture.Saves);
    }

    [Fact]
    public async Task MultipartArchiveExceedsLegacyLimitAndRecoversVerifiedBytesWithoutWritingAgain()
    {
        var source = new byte[TenantCommercialExport.MaximumArchiveBytes + 1];
        new Random(1234).NextBytes(source);
        var fixture = new Fixture { Snapshot = source };
        var handler = fixture.CreatePartsHandler();
        var first = await handler.ManifestAsync(fixture.Key, true, Token);
        Assert.True(first.Bytes > TenantCommercialExport.MaximumArchiveBytes);
        Assert.True(first.Parts.Length > 8);
        Assert.All(first.Parts, part => Assert.InRange(part.Bytes, 1, TenantExportParts.PartBytes));
        fixture.Snapshot = [7, 8, 9];
        var original = await fixture.CreatePartsHandler().ManifestAsync(fixture.Key, true, Token);
        Assert.Equal(first.Sha256, original.Sha256);
        Assert.Equal(first.Parts, original.Parts);
        Assert.Equal(1, fixture.SnapshotReads);

        using var content = new MemoryStream();
        foreach (var part in original.Parts)
            await content.WriteAsync(await handler.ReadPartAsync(fixture.Key, part.Number, Token), Token);
        Assert.Equal(original.Sha256, Convert.ToHexString(SHA256.HashData(content.ToArray())));
        using var archive = new ZipArchive(content);
        await using var entry = archive.GetEntry("data.jsonl")!.Open();
        var output = new byte[source.Length];
        await entry.ReadExactlyAsync(output, Token);
        Assert.Equal(-1, entry.ReadByte());
        Assert.Equal(source, output);

        var saved = fixture.Parts[1];
        fixture.Parts[1] = fixture.Parts[2];
        Assert.Equal("export.integrity", (await Assert.ThrowsAsync<ApplicationErrorException>(
            () => handler.ReadPartAsync(fixture.Key, 1, Token))).Error.Code);
        fixture.Parts[1] = saved;
        fixture.Now = first.ExpiresAt;
        Assert.Equal("export.unavailable", (await Assert.ThrowsAsync<ApplicationErrorException>(
            () => handler.ReadPartAsync(fixture.Key, 1, Token))).Error.Code);
        Assert.Equal(first.Parts.Length, fixture.Saves);
    }

    private sealed class Fixture : TimeProvider, ITenantOperationAuthorizer, IRecoverableOperations, ITenantStructureSnapshotReader,
        ITenantExportArtifactStore, ITenantExportPartStore, ITenantExportProtector
    {
        private readonly IDataProtector _cipher = new EphemeralDataProtectionProvider().CreateProtector("synthetic-commercial-export");
        private readonly Guid _membership = Guid.NewGuid();
        internal TenantExportKey Key { get; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        internal DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        internal bool Denied { get; set; }
        internal byte[] Snapshot { get; set; } = [1, 2, 3];
        internal TenantExportArtifact? Artifact { get; set; }
        internal OperationReceipt? Receipt { get; private set; }
        internal int SnapshotReads { get; private set; }
        internal int Saves { get; private set; }

        internal Dictionary<int, TenantExportArtifact> Parts { get; } = [];
        internal TenantExportParts CreatePartsHandler() => new(this, this, this, this, this, new(TimeSpan.FromHours(2)), this);

        internal TenantCommercialExport CreateHandler() => new(this, this, this, this, this, new(TimeSpan.FromHours(2)), this);
        public override DateTimeOffset GetUtcNow() => Now;
        public Task<AccessContext> RequireAsync(Guid tenantId, Guid? branchId, Guid? actorId, TenantOperation operation, CancellationToken token)
        {
            if (Denied || (tenantId, branchId, actorId) != (Key.TenantId, Key.BranchId, Key.ActorId) || operation is not (TenantOperation.Administration or TenantOperation.ExportParts))
                throw new ApplicationErrorException(new("access.forbidden", ErrorCategory.Forbidden, "Denied"));
            return Task.FromResult(new AccessContext(Key.ActorId, Key.TenantId, _membership, TenantRole.Owner, Key.BranchId, true, true,
                LicenseStatus.Active, Now, Now.AddDays(7), true, Now));
        }
        public Task<AccessContext> IdentifyForBranchLookupAsync(Guid tenantId, Guid? actorId, TenantOperation operation, CancellationToken token) =>
            throw new NotSupportedException();

        public async Task<OperationReceipt> ExecuteAsync(Guid tenantId, Guid branchId, Guid requestId, string kind, string payloadHash,
            Func<CancellationToken, Task<string>> execute, CancellationToken token) =>
            Receipt ??= new(requestId, kind, await execute(token));
        public Task<OperationReceipt> ReadAsync(Guid tenantId, Guid branchId, Guid requestId, CancellationToken token) => Task.FromResult(Receipt!);
        public Task<OperationReceipt> ReadExportPartsAsync(Guid tenantId, Guid branchId, Guid requestId, CancellationToken token) =>
            ReadAsync(tenantId, branchId, requestId, token);

        public async Task WriteCommercialPartsAsync(TenantExportKey key, Stream destination, CancellationToken token)
        {
            SnapshotReads++;
            await using var archive = await ZipArchive.CreateAsync(destination, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken: token);
            await using var entry = await archive.CreateEntry("data.jsonl", CompressionLevel.NoCompression).OpenAsync(token);
            await entry.WriteAsync(Snapshot, token);
        }

        public Task ReserveAsync(Guid tenantId, CancellationToken token) => Task.CompletedTask;
        public Task SaveAsync(TenantExportKey key, int part, TenantExportArtifact artifact, CancellationToken token)
        {
            Parts.Add(part, artifact);
            Saves++;
            return Task.CompletedTask;
        }

        public Task<TenantExportArtifact?> ReadAsync(TenantExportKey key, int part, DateTimeOffset at, CancellationToken token) =>
            Task.FromResult(Parts.GetValueOrDefault(part));

        public Task<TenantStructureSnapshot> ReadAsync(Guid tenantId, CancellationToken token) => throw new NotSupportedException();
        public Task<byte[]> ReadCommercialAsync(TenantExportKey key, CancellationToken token)
        {
            SnapshotReads++;
            return Task.FromResult(Snapshot);
        }

        public Task SaveAsync(TenantExportKey key, TenantExportArtifact artifact, DateTimeOffset now, CancellationToken token)
        {
            Saves++;
            Artifact = artifact;
            return Task.CompletedTask;
        }
        public Task<TenantExportArtifact?> ReadAsync(TenantExportKey key, DateTimeOffset now, CancellationToken token) => Task.FromResult(Artifact);
        public byte[] Protect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content) => _cipher.Protect(content);
        public byte[] Unprotect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content) => _cipher.Unprotect(content);
    }
}
