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

    private sealed class Fixture : TimeProvider, ITenantOperationAuthorizer, IRecoverableOperations, ITenantStructureSnapshotReader,
        ITenantExportArtifactStore, ITenantExportProtector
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

        internal TenantCommercialExport CreateHandler() => new(this, this, this, this, this, new(TimeSpan.FromHours(2)), this);
        public override DateTimeOffset GetUtcNow() => Now;
        public Task<AccessContext> RequireAsync(Guid tenantId, Guid? branchId, Guid? actorId, TenantOperation operation, CancellationToken token)
        {
            if (Denied || (tenantId, branchId, actorId) != (Key.TenantId, Key.BranchId, Key.ActorId) || operation != TenantOperation.Administration)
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
