using System.Diagnostics;
using System.Globalization;
using MediPOS.Api.Errors;
using MediPOS.Application.Modules.Catalog.OfficialCuration;
using MediPOS.Application.Modules.Catalog.OfficialImport;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Domain.Modules.Catalog.OfficialImport;
using MediPOS.Infrastructure.Modules.Catalog.OfficialCuration;
using MediPOS.Infrastructure.Modules.Catalog.OfficialImport;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace MediPOS.Api.Platform;

internal sealed record ApprovedOfficialInput(OfficialCatalogSource Source, string Version, string Sha256,
    string? OriginalWorkbookSha256 = null, DateTimeOffset? SourcePublishedAtUtc = null, bool DevReferenceOnly = false);

internal sealed class OfficialCatalogWeb(IReadOnlyList<ApprovedOfficialInput> inputs,
    HashSet<Guid> importers, HashSet<Guid> reviewers, HashSet<Guid> publishers) : IOfficialCatalogSourceRegistry, IOfficialCatalogPublicationSource
{
    internal IReadOnlyList<ApprovedOfficialInput> Inputs { get; } = inputs;
    internal bool CanImport(Guid actor) => importers.Contains(actor);
    internal bool CanReview(Guid actor) => reviewers.Contains(actor);
    internal bool CanPublish(Guid actor) => publishers.Contains(actor);
    public OfficialCatalogSource? FindAuthorizedSource(string sourceCode) => Inputs.FirstOrDefault(input => input.Source.Code == sourceCode)?.Source;
    public bool IsApproved(string sourceCode, string sourceVersion, string checksumSha256, DateTimeOffset? sourcePublishedAtUtc) => Inputs.Any(input =>
        input.Source.Code == sourceCode && input.Version == sourceVersion && input.SourcePublishedAtUtc == sourcePublishedAtUtc &&
        string.Equals(input.Sha256, checksumSha256, StringComparison.OrdinalIgnoreCase));

    internal static bool AddIfEnabled(IServiceCollection services, IConfiguration configuration, bool platformEnabled, bool isolatedDevelopment)
    {
        var section = configuration.GetSection("OfficialCatalogWeb");
        var enabled = section["Enabled"];
        if (enabled is null) return false;
        if (!bool.TryParse(enabled, out var active)) throw Invalid();
        if (!active) return false;
        if (!platformEnabled) throw Invalid();
        var imports = ReadActors("Importers");
        var reviews = ReadActors("Reviewers");
        var publishes = ReadActors("Publishers");
        if (imports.Count + reviews.Count + publishes.Count == 0) throw Invalid();
        var inputs = section.GetSection("ApprovedInputs").GetChildren().Take(65).Select(input =>
        {
            var code = ReadText(input, "SourceCode", 64);
            var hash = ReadText(input, "Sha256", 64);
            var original = input["OriginalWorkbookSha256"];
            var referenceOnly = input["DevReferenceOnly"] switch
            {
                null => false,
                var text when bool.TryParse(text, out var enabled) => enabled,
                _ => throw Invalid(),
            };
            if (!code.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_') ||
                hash.Length != 64 || !hash.All(char.IsAsciiHexDigit) ||
                referenceOnly && (!isolatedDevelopment || code != "digemid_opm" || original is null) ||
                original is not null && (original.Length != 64 || !original.All(char.IsAsciiHexDigit))) throw Invalid();
            return new ApprovedOfficialInput(new(code, ReadText(input, "Institution", 160), ReadText(input, "OfficialReference", 512),
                ReadText(input, "ReuseAuthorization", 512), ReadText(input, "Coverage", 512), ReadText(input, "RecordIdentifierDescription", 512)),
                ReadText(input, "Version", 128), hash.ToLowerInvariant(), original?.ToLowerInvariant(), ReadPublishedAt(input), referenceOnly);
        }).ToArray();
        if (inputs.Length is < 1 or > 64 || inputs.Select(input => (input.Source.Code, input.Version)).Distinct().Count() != inputs.Length ||
            inputs.GroupBy(input => input.Source.Code, StringComparer.Ordinal).Any(group => group.Select(input => input.Source).Distinct().Count() != 1))
            throw Invalid();

        var operational = DatabaseConnection("MediPosDatabase");
        var catalogConnections = new[] { DatabaseConnection("OfficialCatalogDatabase"), DatabaseConnection("OfficialCatalogReviewDatabase"),
            DatabaseConnection("OfficialCatalogPublicationDatabase") };
        if (catalogConnections.Any(connection => connection.SslMode != SslMode.VerifyFull) ||
            catalogConnections.Append(operational).Select(connection => connection.Username).Distinct(StringComparer.Ordinal).Count() != 4)
            throw Invalid();
        if (inputs.Any(input => input.DevReferenceOnly || input.Source.Code.StartsWith("dev_simulation_", StringComparison.OrdinalIgnoreCase)) &&
            (!isolatedDevelopment || catalogConnections.Any(connection => connection.Host != operational.Host ||
                connection.Port != operational.Port || connection.Database != operational.Database ||
                connection.RootCertificate != operational.RootCertificate)))
            throw Invalid();
        if (inputs.Any(input => input.DevReferenceOnly) &&
            (operational is not { Host: "127.0.0.1", Port: 5434, Database: "medipos_dev", SslMode: SslMode.VerifyFull } ||
             string.IsNullOrWhiteSpace(operational.RootCertificate))) throw Invalid();
        var settings = new OfficialCatalogWeb(inputs, imports, reviews, publishes);
        services.AddSingleton(settings);
        services.AddOfficialCatalogAdministration<SessionOfficialCatalog, OfficialCatalogWeb>(configuration);
        services.Replace(ServiceDescriptor.Singleton<IOfficialCatalogSourceRegistry>(settings));
        services.AddSingleton<IOfficialCatalogPublicationSource>(settings);
        services.AddOfficialCatalogCuration<SessionOfficialCatalog>(configuration);
        services.AddScoped<SessionOfficialCatalog>();
        if (inputs.Any(input => input.DevReferenceOnly)) services.AddScoped<DevReferenceCatalogPage>();
        services.Replace(ServiceDescriptor.Scoped<IOfficialCatalogAdministration>(provider => provider.GetRequiredService<SessionOfficialCatalog>()));
        services.Replace(ServiceDescriptor.Scoped<IOfficialCatalogCurationAdministration>(provider => provider.GetRequiredService<SessionOfficialCatalog>()));
        return true;

        HashSet<Guid> ReadActors(string key)
        {
            var values = section.GetSection(key).GetChildren().Take(33).ToArray();
            if (values.Length > 32 || section[key] is not null) throw Invalid();
            var ids = new HashSet<Guid>();
            foreach (var entry in values)
                if (entry.Value is not { Length: 36 } value || !Guid.TryParseExact(value, "D", out var id) ||
                    id == Guid.Empty || !ids.Add(id) || entry.GetChildren().Any()) throw Invalid();
            return ids;
        }

        NpgsqlConnectionStringBuilder DatabaseConnection(string key)
        {
            var connection = configuration.GetConnectionString(key);
            if (string.IsNullOrWhiteSpace(connection)) throw Invalid();
            try
            {
                var parsed = new NpgsqlConnectionStringBuilder(connection);
                return string.IsNullOrWhiteSpace(parsed.Username) ? throw Invalid() : parsed;
            }
            catch (ArgumentException) { throw Invalid(); }
        }
    }

    private static DateTimeOffset? ReadPublishedAt(IConfiguration input)
    {
        const string key = "SourcePublishedAtUtc";
        if (input.GetSection(key).GetChildren().Any()) throw Invalid();
        if (input[key] is not { } value) return null;
        if (!DateTimeOffset.TryParseExact(value, ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFF'Z'"],
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant) || instant == default)
            throw Invalid();
        return instant;
    }

    private static string ReadText(IConfiguration section, string key, int limit)
    {
        var value = section[key]?.Trim();
        return value is { Length: > 0 } && value.Length <= limit && !value.Any(char.IsControl) ? value : throw Invalid();
    }

    private static InvalidOperationException Invalid() =>
        new("Official catalog web requires platform admission, bounded internal scopes, approved file versions and independent database credentials with TLS VerifyFull.");
}

internal sealed class SessionOfficialCatalog(IPlatformAdministration platform, IHttpContextAccessor accessor, OfficialCatalogWeb settings)
    : IOfficialCatalogCurationAdministration
{
    private bool ReadRequest => accessor.HttpContext is { } context && HttpMethods.IsGet(context.Request.Method);
    public Task<OfficialCatalogActor?> GetAuthorizedActorAsync(CancellationToken token) =>
        Authorize(id => settings.CanImport(id) || ReadRequest && (settings.CanReview(id) || settings.CanPublish(id)), token);
    public Task<OfficialCatalogActor?> GetAuthorizedReviewerAsync(CancellationToken token) =>
        Authorize(id => settings.CanReview(id) || ReadRequest && settings.CanPublish(id), token);
    public Task<OfficialCatalogActor?> GetAuthorizedPublisherAsync(CancellationToken token) =>
        Authorize(settings.CanPublish, token);

    internal async Task<Guid> RequireMemberAsync(CancellationToken token)
    {
        var actor = await GetAuthorizedActorAsync(token);
        return actor?.ActorId ?? throw new HttpBoundaryException(403, "official_catalog.platform_denied");
    }

    private async Task<OfficialCatalogActor?> Authorize(Func<Guid, bool> permits, CancellationToken token)
    {
        var id = await platform.GetAuthorizedActorAsync(token);
        return id is { } actor && permits(actor) && Activity.Current?.TraceId.ToHexString() is { Length: 32 } correlation
            ? new(actor, correlation) : null;
    }
}
