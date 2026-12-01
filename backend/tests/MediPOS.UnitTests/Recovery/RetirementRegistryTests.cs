using System.Security.Cryptography;
using System.Text.Json;
using MediPOS.Recovery;

namespace MediPOS.UnitTests.Recovery;

public sealed class RetirementRegistryTests
{
    [Fact]
    public void SignedRegistryRejectsStaleWrongScopeTamperedAndInvalidEntries()
    {
        using var signer = RSA.Create(3072);
        var pin = Convert.ToHexString(SHA256.HashData(signer.ExportSubjectPublicKeyInfo()));
        var settings = new RetirementRegistrySettings("", "", "", pin, 4);
        var cluster = new string('C', 64);
        var clock = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var retired = Guid.NewGuid();
        var valid = new RetirementRegistrySnapshot(1, cluster, "synthetic_source", 4, clock.AddMinutes(-1), clock.AddHours(1), [retired]);
        Assert.Equal(retired, Assert.Single(Verify(valid).RetiredTenants));
        Assert.Empty(Verify(valid with { RetiredTenants = [] }).RetiredTenants);
        Assert.Throws<InvalidOperationException>(() => Verify(valid with { Generation = 3 }));
        Assert.Throws<InvalidOperationException>(() => Verify(valid with { SourceClusterSha256 = new string('D', 64) }));
        Assert.Throws<InvalidOperationException>(() => Verify(valid with { SourceDatabase = "different_database" }));
        Assert.Throws<InvalidOperationException>(() => Verify(valid with { ExpiresAtUtc = clock }));
        Assert.Throws<InvalidOperationException>(() => Verify(valid with { IssuedAtUtc = clock.AddSeconds(1) }));
        Assert.Throws<InvalidOperationException>(() => Verify(valid with { RetiredTenants = [retired, retired] }));
        Assert.Throws<InvalidOperationException>(() => Verify(valid with { RetiredTenants = [Guid.Empty] }));
        Assert.Throws<InvalidOperationException>(() => Verify(valid, tampered: true));

        RetirementRegistrySnapshot Verify(RetirementRegistrySnapshot snapshot, bool tampered = false)
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(snapshot, RecoveryFiles.JsonOptions);
            var signature = signer.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
            if (tampered) payload[0] ^= 1;
            return RetirementRegistry.Verify(settings, payload, signature, signer.ExportSubjectPublicKeyInfoPem(),
                cluster, "synthetic_source", clock);
        }
    }
}
