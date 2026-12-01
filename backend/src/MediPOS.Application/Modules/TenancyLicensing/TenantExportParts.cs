using System.Security.Cryptography;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

namespace MediPOS.Application.Modules.TenancyLicensing;

public interface ITenantExportPartStore
{
    Task ReserveAsync(Guid tenantId, CancellationToken token);
    Task SaveAsync(TenantExportKey key, int part, TenantExportArtifact artifact, CancellationToken token);
    Task<TenantExportArtifact?> ReadAsync(TenantExportKey key, int part, DateTimeOffset at, CancellationToken token);
}
public sealed record ExportPart(int Number, int Bytes, string Sha256);
public sealed record ExportPartManifest(int Version, DateTimeOffset ExpiresAt, long Bytes, string Sha256, ExportPart[] Parts);

public sealed class TenantExportParts(ITenantOperationAuthorizer authorization, IRecoverableOperations receipts,
    ITenantStructureSnapshotReader reader, ITenantExportPartStore store, ITenantExportProtector protector,
    TenantExportSettings settings, TimeProvider clock)
{
    public const string ReceiptKind = "tenant-commercial-parts";
    public const int PartBytes = 1024 * 1024;
    public const int MaxParts = 128;
    private static readonly string PayloadHash = Convert.ToHexString(SHA256.HashData("medipos.tenant.commercial.parts.v1"u8));
    private static readonly ApplicationError Unavailable = new("export.unavailable", ErrorCategory.NotFound, "The original export is expired or unavailable.");
    private static readonly ApplicationError Integrity = new("export.integrity", ErrorCategory.Conflict, "The stored export cannot be verified.");

    public async Task<ExportPartManifest> ManifestAsync(TenantExportKey key, bool create, CancellationToken token)
    {
        var initial = await AuthorizeAsync(key, token).ConfigureAwait(false);
        var receipt = create
            ? await receipts.ExecuteAsync(key.TenantId, key.BranchId, key.RequestId, ReceiptKind, PayloadHash,
                ct => GenerateAsync(key, ct), token).ConfigureAwait(false)
            : await receipts.ReadExportPartsAsync(key.TenantId, key.BranchId, key.RequestId, token).ConfigureAwait(false);
        var manifest = Parse(receipt, key.RequestId);
        await VerifyAuthorityAsync(key, initial, manifest.ExpiresAt, token).ConfigureAwait(false);
        return manifest;
    }

    public async Task<byte[]> ReadPartAsync(TenantExportKey key, int part, CancellationToken token)
    {
        var initial = await AuthorizeAsync(key, token).ConfigureAwait(false);
        var receipt = await receipts.ReadExportPartsAsync(key.TenantId, key.BranchId, key.RequestId, token).ConfigureAwait(false);
        var manifest = Parse(receipt, key.RequestId);
        var now = clock.GetUtcNow();
        if (part < 1 || part > manifest.Parts.Length || now >= manifest.ExpiresAt) throw new ApplicationErrorException(Unavailable);
        var expected = manifest.Parts[part - 1];
        var artifact = await store.ReadAsync(key, part, now, token).ConfigureAwait(false) ?? throw new ApplicationErrorException(Unavailable);
        if (artifact.ExpiresAt != manifest.ExpiresAt) throw new ApplicationErrorException(Integrity);
        byte[] bytes;
        try { bytes = protector.Unprotect(key, artifact.ExpiresAt, artifact.ProtectedContent); }
        catch (CryptographicException) { throw new ApplicationErrorException(Integrity); }
        if (bytes.Length != expected.Bytes || !string.Equals(expected.Sha256, Digest(bytes), StringComparison.Ordinal))
            throw new ApplicationErrorException(Integrity);
        await VerifyAuthorityAsync(key, initial, manifest.ExpiresAt, token).ConfigureAwait(false);
        return bytes;
    }

    private async Task<string> GenerateAsync(TenantExportKey key, CancellationToken token)
    {
        await store.ReserveAsync(key.TenantId, token).ConfigureAwait(false);
        var at = clock.GetUtcNow().Add(settings.Lifetime);
        var expires = new DateTimeOffset(at.UtcTicks - at.UtcTicks % 10, TimeSpan.Zero);
        await using var output = new TenantExportPartStream(async (number, bytes, ct) =>
        {
            var artifact = new TenantExportArtifact(expires, protector.Protect(key, expires, bytes));
            await store.SaveAsync(key, number, artifact, ct).ConfigureAwait(false);
        });
        await reader.WriteCommercialPartsAsync(key, output, token).ConfigureAwait(false);
        var manifest = await output.FinishAsync(expires, token).ConfigureAwait(false);
        if (clock.GetUtcNow() >= expires) throw new ApplicationErrorException(Unavailable);
        return JsonSerializer.Serialize(manifest);
    }

    private async Task VerifyAuthorityAsync(TenantExportKey key, AccessContext initial, DateTimeOffset expiresAt, CancellationToken token)
    {
        var current = await AuthorizeAsync(key, token).ConfigureAwait(false);
        if (current.UserId != initial.UserId || current.MembershipId != initial.MembershipId)
            throw new ApplicationErrorException(new("export.authority_changed", ErrorCategory.Forbidden, "Export authority changed."));
        if (clock.GetUtcNow() >= expiresAt) throw new ApplicationErrorException(Unavailable);
    }

    private Task<AccessContext> AuthorizeAsync(TenantExportKey key, CancellationToken token)
    {
        if (key.RequestId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        return authorization.RequireAsync(key.TenantId, key.BranchId, key.ActorId, TenantOperation.ExportParts, token);
    }

    private static ExportPartManifest Parse(OperationReceipt receipt, Guid requestId)
    {
        if (receipt.Kind != ReceiptKind || receipt.RequestId != requestId) throw new ApplicationErrorException(Unavailable);
        ExportPartManifest? manifest;
        try { manifest = JsonSerializer.Deserialize<ExportPartManifest>(receipt.ResultJson); }
        catch (JsonException) { throw new ApplicationErrorException(Integrity); }
        if (manifest?.Version != 1 || manifest.Parts is not { Length: > 0 and <= MaxParts } || !IsDigest(manifest.Sha256) ||
            manifest.Parts.Where((part, index) => part is null || part.Number != index + 1 ||
                part.Bytes is < 1 or > PartBytes || (index < manifest.Parts.Length - 1 && part.Bytes != PartBytes) ||
                !IsDigest(part.Sha256)).Any() || manifest.Bytes != manifest.Parts.Sum(part => (long)part.Bytes))
            throw new ApplicationErrorException(Integrity);
        return manifest;
    }

    private static bool IsDigest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    internal static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
