using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace MediPOS.Recovery;

public sealed record RetirementRegistrySettings(string SnapshotPath, string SignaturePath, string PublicKeyPath,
    string PublicKeySha256, long MinimumGeneration);

public sealed record RetirementRegistrySnapshot(int Version, string SourceClusterSha256, string SourceDatabase,
    long Generation, DateTimeOffset IssuedAtUtc, DateTimeOffset ExpiresAtUtc, Guid[] RetiredTenants);

public static class RetirementRegistry
{
    private const int MaxSnapshotBytes = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions RegistryJson = new(RecoveryFiles.JsonOptions)
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };

    public static async Task<RetirementRegistrySnapshot> LoadAsync(RetirementRegistrySettings settings, string workspace,
        string sourceCluster, string sourceDatabase, DateTimeOffset now, CancellationToken token)
    {
        var payload = await ReadAsync(settings.SnapshotPath, workspace, MaxSnapshotBytes, token).ConfigureAwait(false);
        var signature = await ReadAsync(settings.SignaturePath, workspace, 1024, token).ConfigureAwait(false);
        var key = await ReadAsync(settings.PublicKeyPath, workspace, 8192, token).ConfigureAwait(false);
        return Verify(settings, payload, signature, Encoding.UTF8.GetString(key), sourceCluster, sourceDatabase, now);
    }

    public static RetirementRegistrySnapshot Verify(RetirementRegistrySettings settings, byte[] payload, byte[] signature,
        string publicKey, string sourceCluster, string sourceDatabase, DateTimeOffset now)
    {
        if (settings.MinimumGeneration < 1 || payload.Length is 0 or > MaxSnapshotBytes ||
            settings.PublicKeySha256 is not { Length: 64 } || !settings.PublicKeySha256.All(char.IsAsciiHexDigit))
            throw InvalidSnapshot();

        // Accept a public SPKI only. Signing keys are maintained by the independent registry.
        if (!PemEncoding.TryFind(publicKey, out var pem) || !publicKey.AsSpan()[pem.Label].SequenceEqual("PUBLIC KEY") ||
            !publicKey.AsSpan()[..pem.Location.Start].Trim().IsEmpty || !publicKey.AsSpan()[pem.Location.End..].Trim().IsEmpty)
            throw InvalidSnapshot();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(publicKey);
        var fingerprint = SHA256.HashData(rsa.ExportSubjectPublicKeyInfo());
        if (rsa.KeySize is not (3072 or 4096) ||
            !CryptographicOperations.FixedTimeEquals(fingerprint, Convert.FromHexString(settings.PublicKeySha256)) ||
            !rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw InvalidSnapshot();

        var snapshot = JsonSerializer.Deserialize<RetirementRegistrySnapshot>(payload, RegistryJson);
        if (snapshot is null || snapshot.Version != 1 || snapshot.Generation < settings.MinimumGeneration ||
            !string.Equals(snapshot.SourceClusterSha256, sourceCluster, StringComparison.Ordinal) ||
            !string.Equals(snapshot.SourceDatabase, sourceDatabase, StringComparison.Ordinal) ||
            snapshot.IssuedAtUtc.Offset != TimeSpan.Zero || snapshot.ExpiresAtUtc.Offset != TimeSpan.Zero ||
            snapshot.IssuedAtUtc > now || now >= snapshot.ExpiresAtUtc ||
            snapshot.ExpiresAtUtc - snapshot.IssuedAtUtc > TimeSpan.FromHours(24) ||
            snapshot.RetiredTenants is null || snapshot.RetiredTenants.Contains(Guid.Empty) ||
            snapshot.RetiredTenants.Distinct().Count() != snapshot.RetiredTenants.Length)
            throw InvalidSnapshot();
        return snapshot;
    }

    public static async Task RequireNoRetiredTenantAsync(NpgsqlConnection target, RetirementRegistrySnapshot registry,
        CancellationToken token)
    {
        // Check the isolated copy under the already validated recovery identity. Never remove rows here.
        await using var transaction = await target.BeginTransactionAsync(IsolationLevel.RepeatableRead, token).ConfigureAwait(false);
        await RecoveryInspection.ExecuteAsync(target, transaction, "SET TRANSACTION READ ONLY; SET LOCAL row_security=off", token).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM public.tenants WHERE tenant_id = ANY (@retired))", target, transaction);
        command.Parameters.AddWithValue("retired", registry.RetiredTenants);
        if (await command.ExecuteScalarAsync(token).ConfigureAwait(false) is not false)
            throw new InvalidOperationException("Retired tenant is present in the isolated copy. Traffic must remain blocked.");
        // A snapshot with a durable freeze must stay blocked even if an external registry
        // is fresh and signed but omits a tenant whose retirement is still in flight.
        await using (var installed = new NpgsqlCommand(
            "SELECT to_regclass('public.tenant_retirement_state') IS NOT NULL", target, transaction))
        {
            if (await installed.ExecuteScalarAsync(token).ConfigureAwait(false) is true)
            {
                await using var frozen = new NpgsqlCommand(
                    "SELECT EXISTS (SELECT 1 FROM public.tenant_retirement_state WHERE generation > 0)", target, transaction);
                if (await frozen.ExecuteScalarAsync(token).ConfigureAwait(false) is not false)
                    throw new InvalidOperationException("Frozen tenant is present in the isolated copy. Traffic must remain blocked.");
            }
        }
        await transaction.CommitAsync(token).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadAsync(string path, string workspace, int maxBytes, CancellationToken token)
    {
        await using var stream = new FileStream(RecoveryFiles.OutsideWorkspace(path, workspace), FileMode.Open, FileAccess.Read,
            FileShare.Read, 4096, FileOptions.Asynchronous);
        if (stream.Length is <= 0 || stream.Length > maxBytes) throw InvalidSnapshot();
        var bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw InvalidSnapshot();
        return bytes;
    }

    private static InvalidOperationException InvalidSnapshot() =>
        new("External retirement registry identity, freshness, or signature could not be verified.");
}
