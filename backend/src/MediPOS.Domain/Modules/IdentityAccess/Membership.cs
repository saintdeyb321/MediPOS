namespace MediPOS.Domain.Modules.IdentityAccess;

public sealed class Membership
{
    private Membership() { }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public Guid UserId { get; private set; }
    public TenantRole Role { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DeactivatedAt { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }
    public string? GivenNames { get; private set; }
    public string? FamilyNames { get; private set; }

    public static Membership Create(Guid tenantId, Guid userId, TenantRole role, DateTimeOffset createdAt)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("A tenant identifier is required.", nameof(tenantId));
        if (userId == Guid.Empty)
            throw new ArgumentException("A user identifier is required.", nameof(userId));
        if (!Enum.IsDefined(role))
            throw new ArgumentOutOfRangeException(nameof(role));

        return new Membership
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            Role = role,
            IsActive = true,
            CreatedAt = createdAt.ToUniversalTime(),
        };
    }

    // Run only within the tenant provisioning scope, after reading current counts.
    public static void EnsureCreationAllowed(TenantRole role, bool hasActiveMembership, int activeOwnerCount)
    {
        if (!Enum.IsDefined(role))
            throw new ArgumentOutOfRangeException(nameof(role));
        if (hasActiveMembership)
            throw new InvalidOperationException("An active membership already exists for this user and tenant.");
        if (role == TenantRole.Owner && activeOwnerCount >= 2)
            throw new InvalidOperationException("The tenant already has two active Owners.");
    }

    public void Deactivate(DateTimeOffset at)
    {
        if (!IsActive)
            return;
        var utc = at.ToUniversalTime();
        if (utc < CreatedAt)
            throw new ArgumentOutOfRangeException(nameof(at), "Deactivation cannot precede creation.");
        IsActive = false;
        DeactivatedAt = utc;
    }

    public static string NormalizeWorkerName(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var normalized = value.Trim();
        if (normalized.Length > 100 || normalized.Any(char.IsControl))
            throw new ArgumentException("Worker name must be at most 100 characters without control characters.", nameof(value));
        return normalized;
    }

    public void UpdateWorkerProfile(string givenNames, string familyNames, TenantRole role)
    {
        if (ArchivedAt.HasValue || Role == TenantRole.Owner || role is not (TenantRole.Cashier or TenantRole.Pharmacist))
            throw new InvalidOperationException("Only worker roles can be edited here.");
        var given = NormalizeWorkerName(givenNames);
        var family = NormalizeWorkerName(familyNames);
        GivenNames = given;
        FamilyNames = family;
        Role = role;
    }

    public void ReactivateWorker()
    {
        if (Role == TenantRole.Owner || ArchivedAt.HasValue) throw new InvalidOperationException("This membership cannot be reactivated.");
        IsActive = true;
        DeactivatedAt = null;
    }

    public void ArchiveWorker(DateTimeOffset at)
    {
        if (Role == TenantRole.Owner) throw new InvalidOperationException("Owner retirement is not a worker operation.");
        if (ArchivedAt.HasValue) return;
        var utc = at.ToUniversalTime();
        if (utc < CreatedAt || utc < DeactivatedAt) throw new ArgumentOutOfRangeException(nameof(at));
        Deactivate(utc);
        ArchivedAt = utc;
    }

    // The caller must read the count while holding the tenant provisioning lock.
    public void EnsureDeactivationAllowed(int activeOwnerCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(activeOwnerCount);
        if (IsActive && Role == TenantRole.Owner && activeOwnerCount <= 1)
            throw new InvalidOperationException("The last active Owner cannot be deactivated.");
    }
}
