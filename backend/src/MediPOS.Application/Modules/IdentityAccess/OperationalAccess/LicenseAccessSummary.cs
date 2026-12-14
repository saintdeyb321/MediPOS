using MediPOS.Domain.Modules.TenancyLicensing;

namespace MediPOS.Application.Modules.IdentityAccess.OperationalAccess;

public enum LicenseAccessState { Current, Expiring, Expired, Suspended, Scheduled, Restricted }

public sealed record LicenseAccessSummary(LicenseAccessState State, DateTimeOffset? StartsAt,
    DateTimeOffset? ExpiresAt, int? DaysUntilExpiry)
{
    public static LicenseAccessSummary From(LicenseStatus? status, DateTimeOffset? startsAt, DateTimeOffset? expiresAt, DateTimeOffset at)
    {
        if (status is null || startsAt is null || expiresAt is null)
            return new(LicenseAccessState.Restricted, null, null, null);
        if (status == LicenseStatus.Suspended)
            return new(LicenseAccessState.Suspended, startsAt, expiresAt, null);

        var validity = License.ValidityAt(status.Value, startsAt.Value, expiresAt.Value, at);
        var days = validity == LicenseValidity.Current ? (int?)Math.Ceiling((expiresAt.Value - at).TotalDays) : null;
        var state = validity switch
        {
            LicenseValidity.Current when days is >= 1 and <= 7 => LicenseAccessState.Expiring,
            LicenseValidity.Current => LicenseAccessState.Current,
            LicenseValidity.Expired => LicenseAccessState.Expired,
            LicenseValidity.Scheduled => LicenseAccessState.Scheduled,
            _ => LicenseAccessState.Restricted,
        };
        return new(state, startsAt, expiresAt, state == LicenseAccessState.Expiring ? days : null);
    }
}
