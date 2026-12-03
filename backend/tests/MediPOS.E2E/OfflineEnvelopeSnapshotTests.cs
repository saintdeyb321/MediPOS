using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit.Sdk;

namespace MediPOS.E2E;

public sealed class OfflineEnvelopeSnapshotTests
{
    private const string Envelope = """
        {
          "eventId": "019a0162-0000-7000-8000-000000000001",
          "deviceId": "019a0162-0000-7000-8000-000000000002",
          "eventType": "offline_sale.v1",
          "schemaVersion": 1,
          "clientOccurredAtUtc": "2026-11-01T10:00:00.123Z",
          "clientLocalDate": "2026-11-01",
          "clientTimeZoneId": "America/Lima",
          "payload": "{\"totalAmountSnapshot\":2125e-3}",
          "payloadHash": "synthetic-original-hash"
        }
        """;

    [Fact]
    public void SameEnvelopeWithDifferentPropertyOrderIsUnchanged()
    {
        using var original = JsonDocument.Parse(Envelope);
        var reversed = original.RootElement.EnumerateObject().Reverse().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
        var observed = JsonSerializer.SerializeToElement(reversed);
        Assert.NotEqual(original.RootElement.GetRawText(), observed.GetRawText());
        CashPilotTests.AssertUnchangedOfflineEnvelope(original.RootElement, observed);
    }

    [Theory]
    [InlineData("eventId", "\"019a0162-0000-7000-8000-000000000003\"")]
    [InlineData("deviceId", "\"019a0162-0000-7000-8000-000000000003\"")]
    [InlineData("eventType", "\"offline_sale.v2\"")]
    [InlineData("schemaVersion", "2")]
    [InlineData("clientOccurredAtUtc", "\"2026-11-01T10:00:00.124Z\"")]
    [InlineData("clientLocalDate", "\"2026-11-02\"")]
    [InlineData("clientTimeZoneId", "\"UTC\"")]
    [InlineData("payload", "\"{\\\"totalAmountSnapshot\\\":2.125}\"")]
    [InlineData("payloadHash", "\"synthetic-changed-hash\"")]
    [InlineData("other", "null")]
    public void RejectsAnyChangedOrAdditionalField(string field, string changed)
    {
        using var original = JsonDocument.Parse(Envelope);
        var observed = JsonNode.Parse(Envelope)!.AsObject();
        observed[field] = JsonNode.Parse(changed);
        Assert.Throws<TrueException>(() => CashPilotTests.AssertUnchangedOfflineEnvelope(original.RootElement, JsonSerializer.SerializeToElement(observed)));
    }

    [Fact]
    public void RejectsMissingField()
    {
        using var original = JsonDocument.Parse(Envelope);
        var observed = JsonNode.Parse(Envelope)!.AsObject();
        Assert.True(observed.Remove("deviceId"));
        Assert.Throws<TrueException>(() => CashPilotTests.AssertUnchangedOfflineEnvelope(original.RootElement, JsonSerializer.SerializeToElement(observed)));
    }
}
