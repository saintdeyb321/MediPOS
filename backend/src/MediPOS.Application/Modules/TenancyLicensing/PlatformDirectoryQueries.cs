using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.Authentication;

namespace MediPOS.Application.Modules.TenancyLicensing;

public sealed record PlatformTenantSummary(Guid TenantId, string TradingName, DateTimeOffset CreatedAt, PlatformTenantAdministration? Administration = null);
public sealed record PlatformTenantAdministration(string LicenseStatus, DateTimeOffset ExpiresAt, int MaxBranches, string OwnerStatus,
    string? OwnerEmail, string? OwnerName, DateTimeOffset? StartsAt = null, DateTimeOffset? OwnerAssignedAt = null, string? Validity = null);
public sealed record PlatformTenantPage(IReadOnlyList<PlatformTenantSummary> Items, Guid? NextAfterTenantId,
    DateTimeOffset? EvaluatedAt = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TotalTenants = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PlatformOverview? Overview = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ExpandedSearch = false,
    bool ScopeAvailable = true);
public sealed record PlatformOverview(long TotalTenants, long CurrentLicenses, long ExpiringLicenses,
    long ExpiredLicenses, long PendingOwners, long TenantsWithActiveOwner);
public sealed record PlatformTenantDetails(PlatformTenantSummary Tenant, LicenseDetails License, Guid? InitialOwnerUserId);
public sealed record PlatformGoogleIdentity(Guid UserId, string DisplayName, string Email);

// Exact identity lookup only; never a global customer, employee or commercial-data directory.
public interface IPlatformDirectoryReader
{
    Task<PlatformTenantPage> TenantsAsync(Guid? afterTenantId, int limit, CancellationToken token, string? search = null, bool overview = false, string? scope = null);
    Task<PlatformTenantDetails?> TenantAsync(Guid tenantId, CancellationToken token);
    Task<PlatformGoogleIdentity?> GoogleIdentityAsync(Guid userId, CancellationToken token);
    Task<LicenseDetails?> CreationResultAsync(Guid actorId, Guid requestKey, CancellationToken token);
}

public sealed class PlatformDirectoryQueries(IPlatformDirectoryReader reader, IPlatformAdministration administration)
{
    public async Task<PlatformTenantPage> TenantsAsync(Guid? afterTenantId, int limit, CancellationToken token, string? search = null, bool overview = false, string? scope = null)
    {
        await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        if (afterTenantId == Guid.Empty || limit is < 1 or > 100 ||
            search is not null && (search.Length > 128 || string.IsNullOrWhiteSpace(search) || search.Any(char.IsControl)) ||
            scope is not (null or "owners" or "licenses") ||
            overview && (afterTenantId.HasValue || search is not null || scope is not null))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var page = await reader.TenantsAsync(afterTenantId, limit, token, search?.Trim(), overview, scope).ConfigureAwait(false);
        await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        return page;
    }

    public async Task<PlatformTenantDetails> TenantAsync(Guid tenantId, CancellationToken token)
    {
        await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        if (tenantId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var result = await reader.TenantAsync(tenantId, token).ConfigureAwait(false);
        await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        return result ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
    }

    public async Task<PlatformGoogleIdentity> GoogleIdentityAsync(Guid userId, CancellationToken token)
    {
        await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        if (userId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var result = await reader.GoogleIdentityAsync(userId, token).ConfigureAwait(false);
        await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        return result ?? throw new ApplicationErrorException(new("platform.identity_not_found", ErrorCategory.NotFound, "A previously registered Google identity is required."));
    }

    public async Task<LicenseDetails> CreationResultAsync(Guid requestKey, CancellationToken token)
    {
        var actor = await PlatformAdministrationAccess.RequireAsync(administration, null, token).ConfigureAwait(false);
        if (requestKey == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var result = await reader.CreationResultAsync(actor, requestKey, token).ConfigureAwait(false);
        await PlatformAdministrationAccess.RequireAsync(administration, actor, token).ConfigureAwait(false);
        return result ?? throw new ApplicationErrorException(new("platform.request_not_found", ErrorCategory.NotFound, "No committed result is visible; do not assume that a pending request failed."));
    }
}
