using System.Security.Cryptography;
using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

namespace MediPOS.Application.Modules.TenancyLicensing;

public readonly record struct TenantExportKey(Guid TenantId, Guid BranchId, Guid ActorId, Guid RequestId);
public sealed record TenantExportArtifact(DateTimeOffset ExpiresAt, byte[] ProtectedContent);
public sealed record TenantExportSettings(TimeSpan Lifetime);
public interface ITenantExportArtifactStore
{
    Task SaveAsync(TenantExportKey key, TenantExportArtifact artifact, DateTimeOffset now, CancellationToken token);
    Task<TenantExportArtifact?> ReadAsync(TenantExportKey key, DateTimeOffset now, CancellationToken token);
}
public interface ITenantExportProtector
{
    byte[] Protect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content);
    byte[] Unprotect(TenantExportKey key, DateTimeOffset expiresAt, byte[] content);
}

public sealed class TenantCommercialExport(ITenantOperationAuthorizer authorization, IRecoverableOperations receipts,
    ITenantStructureSnapshotReader reader, ITenantExportArtifactStore artifacts, ITenantExportProtector protector,
    TenantExportSettings settings, TimeProvider clock)
{
    public const string ReceiptKind = "tenant-commercial-export";
    public const int MaximumArchiveBytes = 8 * 1024 * 1024;
    private const int MaxProtectionOverhead = 4096;
    private static readonly string PayloadHash = Convert.ToHexString(SHA256.HashData("medipos.tenant.commercial.v2"u8));
    private static readonly ApplicationError Missing = new("export.not_observed", ErrorCategory.NotFound, "The export receipt was not found.");
    private static readonly ApplicationError Expired = new("export.unavailable", ErrorCategory.NotFound, "The original export is expired or unavailable.");
    private static readonly ApplicationError Integrity = new("export.integrity", ErrorCategory.Conflict, "The stored export cannot be verified.");

    public async Task<byte[]> HandleAsync(TenantExportKey key, bool create, CancellationToken token)
    {
        if (key.RequestId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var initial = await AuthorizeAsync(key, token).ConfigureAwait(false);
        var receipt = create
            ? await receipts.ExecuteAsync(key.TenantId, key.BranchId, key.RequestId, ReceiptKind, PayloadHash, async ct =>
            {
                var content = await reader.ReadCommercialAsync(key, ct).ConfigureAwait(false);
                if (content.Length is < 1 or > MaximumArchiveBytes)
                    throw new ApplicationErrorException(new("export.too_large", ErrorCategory.Validation, "The export exceeds its size limit."));
                var now = clock.GetUtcNow();
                var expires = now.Add(settings.Lifetime);
                expires = new(expires.UtcTicks - expires.UtcTicks % 10, TimeSpan.Zero);
                var encrypted = protector.Protect(key, expires, content);
                if (encrypted.Length > MaximumArchiveBytes + MaxProtectionOverhead) throw new ApplicationErrorException(Integrity);
                await artifacts.SaveAsync(key, new(expires, encrypted), now, ct).ConfigureAwait(false);
                return JsonSerializer.Serialize(new ExportAcknowledgement(Convert.ToHexString(SHA256.HashData(content)), expires));
            }, token).ConfigureAwait(false)
            : await receipts.ReadAsync(key.TenantId, key.BranchId, key.RequestId, token).ConfigureAwait(false);
        if (receipt.Kind != ReceiptKind || receipt.RequestId != key.RequestId) throw new ApplicationErrorException(Missing);
        var observed = JsonSerializer.Deserialize<ExportAcknowledgement>(receipt.ResultJson) ?? throw new ApplicationErrorException(Integrity);
        var nowRead = clock.GetUtcNow();
        if (nowRead >= observed.ExpiresAt) throw new ApplicationErrorException(Expired);
        var artifact = await artifacts.ReadAsync(key, nowRead, token).ConfigureAwait(false) ?? throw new ApplicationErrorException(Expired);
        if (artifact.ExpiresAt != observed.ExpiresAt) throw new ApplicationErrorException(Integrity);
        byte[] original;
        try { original = protector.Unprotect(key, artifact.ExpiresAt, artifact.ProtectedContent); }
        catch (CryptographicException) { throw new ApplicationErrorException(Integrity); }
        if (original.Length is < 1 or > MaximumArchiveBytes ||
            !string.Equals(observed.Sha256, Convert.ToHexString(SHA256.HashData(original)), StringComparison.Ordinal))
            throw new ApplicationErrorException(Integrity);
        var fresh = await AuthorizeAsync(key, token).ConfigureAwait(false);
        if (fresh.UserId != initial.UserId || fresh.MembershipId != initial.MembershipId)
            throw new ApplicationErrorException(new("export.authority_changed", ErrorCategory.Forbidden, "Export authority changed."));
        if (clock.GetUtcNow() >= observed.ExpiresAt) throw new ApplicationErrorException(Expired);
        return original;
    }

    private Task<AccessContext> AuthorizeAsync(TenantExportKey key, CancellationToken token) =>
        authorization.RequireAsync(key.TenantId, key.BranchId, key.ActorId, TenantOperation.Administration, token);

    private sealed record ExportAcknowledgement(string Sha256, DateTimeOffset ExpiresAt);
}
