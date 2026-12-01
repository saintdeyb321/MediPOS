using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.TenancyLicensing;

namespace MediPOS.Application.Modules.TenancyLicensing;

public sealed record ExportTenant(Guid Id, string TradingName, DateTimeOffset CreatedAt);
public sealed record ExportLegalEntity(Guid Id, Guid TenantId, string LegalName, string Ruc, DateTimeOffset CreatedAt);
public sealed record ExportBranch(Guid Id, Guid TenantId, Guid LegalEntityId, string Name, bool IsMainHub, DateTimeOffset CreatedAt);
public sealed record ExportLicense(Guid Id, Guid TenantId, LicenseStatus Status, DateTimeOffset StartsAt, DateTimeOffset ExpiresAt, int MaxBranches);
public sealed record TenantStructureSnapshot(ExportTenant Tenant, ExportLicense License,
    IReadOnlyList<ExportLegalEntity> LegalEntities, IReadOnlyList<ExportBranch> Branches);

public interface ITenantStructureSnapshotReader
{
    Task<TenantStructureSnapshot> ReadAsync(Guid tenantId, CancellationToken token);
    Task<byte[]> ReadCommercialAsync(TenantExportKey key, CancellationToken token);
    Task WriteCommercialPartsAsync(TenantExportKey key, Stream destination, CancellationToken token) => throw new NotSupportedException();
}

public sealed class TenantStructureExport(ITenantOperationAuthorizer authorization, IRecoverableOperations receipts,
    ITenantStructureSnapshotReader reader)
{
    public const string ReceiptKind = "tenant-structure-export";
    private static readonly string PayloadHash = Convert.ToHexString(SHA256.HashData("medipos.tenant.structure.v1"u8));
    private static readonly ApplicationError Missing = new("export.not_observed", ErrorCategory.NotFound, "The export receipt was not found.");
    private static readonly ApplicationError Changed = new("export.snapshot_changed", ErrorCategory.Conflict, "The original file cannot be regenerated from the current snapshot.");

    public async Task<byte[]> HandleAsync(Guid tenantId, Guid branchId, Guid actor, Guid requestId, bool create, CancellationToken token)
    {
        if (requestId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var initial = await authorization.RequireAsync(tenantId, branchId, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        byte[]? content = null;
        async Task<byte[]> GenerateAsync(CancellationToken ct) =>
            TenantStructureArchive.Create(tenantId, requestId, await reader.ReadAsync(tenantId, ct).ConfigureAwait(false));
        var receipt = create
            ? await receipts.ExecuteAsync(tenantId, branchId, requestId, ReceiptKind, PayloadHash, async ct =>
            {
                content = await GenerateAsync(ct).ConfigureAwait(false);
                return JsonSerializer.Serialize(Convert.ToHexString(SHA256.HashData(content)));
            }, token).ConfigureAwait(false)
            : await receipts.ReadAsync(tenantId, branchId, requestId, token).ConfigureAwait(false);
        if (receipt.Kind != ReceiptKind || receipt.RequestId != requestId) throw new ApplicationErrorException(Missing);
        content ??= await GenerateAsync(token).ConfigureAwait(false);
        var current = await authorization.RequireAsync(tenantId, branchId, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        if (current.UserId != initial.UserId || current.MembershipId != initial.MembershipId)
            throw new ApplicationErrorException(new("export.authority_changed", ErrorCategory.Forbidden, "Export authority changed."));
        if (!string.Equals(JsonSerializer.Deserialize<string>(receipt.ResultJson), Convert.ToHexString(SHA256.HashData(content)), StringComparison.Ordinal))
            throw new ApplicationErrorException(Changed);
        return content;
    }
}

public static class TenantStructureArchive
{
    public const int MaximumRowsPerTable = 1000;
    private static readonly DateTimeOffset ZipEpoch = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter<LicenseStatus>(JsonNamingPolicy.SnakeCaseLower) }
    };

    public static byte[] Create(Guid tenantId, Guid requestId, TenantStructureSnapshot snapshot)
    {
        if (snapshot.LegalEntities.Count > MaximumRowsPerTable || snapshot.Branches.Count > MaximumRowsPerTable)
            throw new ApplicationErrorException(new("export.too_large", ErrorCategory.Validation, "The snapshot exceeds the export limit."));
        var entities = snapshot.LegalEntities.Select(value => value.Id).ToHashSet();
        if (tenantId == Guid.Empty || requestId == Guid.Empty || snapshot.Tenant.Id != tenantId || snapshot.License.TenantId != tenantId ||
            snapshot.License.Id == Guid.Empty || entities.Count != snapshot.LegalEntities.Count ||
            snapshot.Branches.Select(row => row.Id).Distinct().Count() != snapshot.Branches.Count ||
            snapshot.LegalEntities.Any(row => row.TenantId != tenantId || row.Id == Guid.Empty) ||
            snapshot.Branches.Any(row => row.TenantId != tenantId || row.Id == Guid.Empty || !entities.Contains(row.LegalEntityId)))
            throw new ApplicationErrorException(new("export.snapshot_invalid", ErrorCategory.Conflict, "Export relations are inconsistent."));

        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            var tables = new[]
            {
                AddTable<ExportTenant>(archive, "tenants.json", [snapshot.Tenant]),
                AddTable<ExportLicense>(archive, "licenses.json", [snapshot.License]),
                AddTable(archive, "legal_entities.json", snapshot.LegalEntities.OrderBy(row => row.Id).ToArray()),
                AddTable(archive, "branches.json", snapshot.Branches.OrderBy(row => row.Id).ToArray()),
            };
            WriteEntry(archive, "manifest.json", JsonSerializer.SerializeToUtf8Bytes(
                new { format = "medipos.tenant.structure", version = 1, tenantId, requestId, tables }, Json));
        }
        return buffer.ToArray();
    }

    private static TableDigest AddTable<T>(ZipArchive archive, string name, IReadOnlyList<T> rows)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(rows, Json);
        WriteEntry(archive, name, bytes);
        return new(name, rows.Count, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = ZipEpoch;
        using var stream = entry.Open();
        stream.Write(bytes);
    }

    private sealed record TableDigest(string File, int Rows, string Sha256);
}
