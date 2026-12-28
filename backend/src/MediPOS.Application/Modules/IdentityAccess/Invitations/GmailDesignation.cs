using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.IdentityAccess.Authentication;
using MediPOS.Application.Modules.IdentityAccess.CreateMembership;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.IdentityAccess.Invitations;

public sealed record GmailDesignationRow(Guid Id, Guid TenantId, Guid IssuerId, Guid IntentionId, string Email, string Role,
    Guid[] Branches, string Windows, string Status, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, Guid? MembershipId,
    string? GivenNames = null, string? FamilyNames = null, Guid? ReplacesId = null);
public sealed record GmailDesignationDetails(Guid Id, Guid TenantId, Guid IntentionId, string Email, string Role, Guid[] Branches,
    WorkWindow[] Windows, string Status, DateTimeOffset? ExpiresAt, string? GivenNames, string? FamilyNames, Guid? ReplacesId = null);
public sealed record IssueGmailDesignation(Guid IntentionId, string Email, TenantRole Role, Guid[] Branches, WorkWindow[] Windows,
    string? GivenNames = null, string? FamilyNames = null);

public interface IGmailDesignationStore
{
    Task SetIdentityAsync(Guid actor, string? subject, CancellationToken token);
    Task<Guid[]> DiscoverAsync(Guid actor, string subject, string email, DateTimeOffset now, CancellationToken token);
    Task<IReadOnlyList<GmailDesignationRow>> ListAsync(Guid tenant, Guid actor, Guid? intention, Guid? id, int offset, int limit, CancellationToken token);
    Task<GmailDesignationRow?> ReadAsync(Guid tenant, Guid id, CancellationToken token);
    Task<GmailDesignationRow?> FindIntentionAsync(Guid tenant, Guid issuer, Guid intention, CancellationToken token);
    Task<GmailDesignationRow?> FindPendingAsync(Guid tenant, string email, CancellationToken token);
    Task<IReadOnlyList<GmailDesignationRow>> ReadManyAsync(Guid tenant, Guid[] ids, CancellationToken token) => throw new NotSupportedException();
    Task CreateAsync(GmailDesignationRow row, AuditLog audit, CancellationToken token);
    Task FinishAsync(GmailDesignationRow row, Guid? membership, DateTimeOffset now, AuditLog audit, CancellationToken token);
}

public sealed class GmailDesignation(IGmailDesignationStore store, IIdentityAccessStore identities, IBranchesStore branches,
    ITenantLicenseProvisioning provisioning, ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public static string? Normalize(string? value) =>
        GoogleEmailAddress.Normalize(value) is { } email && email.EndsWith("@gmail.com", StringComparison.Ordinal) ? email : null;

    public static string? ClaimEmail(VerifiedGoogleIdentity identity) =>
        identity.EmailVerified && !string.IsNullOrWhiteSpace(identity.Subject) ? Normalize(identity.Email) : null;

    public async Task<IReadOnlyList<GmailDesignationDetails>> ListAsync(Guid tenant, Guid actor, Guid? intention, Guid? id, int offset, int limit, CancellationToken token)
    {
        if (offset is < 0 or > 10000 || limit is < 1 or > 100) Invalid();
        await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        var rows = await store.ListAsync(tenant, actor, intention, id, offset, limit, token).ConfigureAwait(false);
        await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        return rows.Select(Details).ToArray();
    }

    public async Task<GmailDesignationDetails> IssueAsync(Guid tenant, Guid actor, IssueGmailDesignation input, CancellationToken token, Guid? replaces = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var email = Normalize(input.Email);
        if (email is null || input.IntentionId == Guid.Empty || input.Role is not (TenantRole.Cashier or TenantRole.Pharmacist) ||
            input.Branches is not { Length: >= 1 and <= 5 } || input.Branches.Contains(Guid.Empty) ||
            input.Branches.Distinct().Count() != input.Branches.Length || input.Windows is not { Length: >= 1 and <= 50 } ||
            input.Windows.Any(window => window is null) || input.Windows.Distinct().Count() != input.Windows.Length)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var windows = input.Windows.OrderBy(w => w.DayOfWeek).ThenBy(w => w.StartTime).ThenBy(w => w.EndTime).ToArray();
        WorkSchedule[] schedule;
        string? given = null, family = null;
        try
        {
            schedule = Schedule(tenant, input.IntentionId, windows);
            if (input.GivenNames is not null || input.FamilyNames is not null)
            {
                given = Membership.NormalizeWorkerName(input.GivenNames ?? "");
                family = Membership.NormalizeWorkerName(input.FamilyNames ?? "");
            }
        }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        var branchIds = input.Branches.Order().ToArray();
        var role = TenantRoleCodes.ToCode(input.Role);
        var serialized = JsonSerializer.Serialize(windows);
        await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        await using var scope = await BeginAsync(tenant, token).ConfigureAwait(false);
        var access = await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        await store.SetIdentityAsync(actor, null, token).ConfigureAwait(false);
        var original = await store.FindIntentionAsync(tenant, access.MembershipId, input.IntentionId, token).ConfigureAwait(false);
        if (original is not null)
        {
            if (original.Email != email || original.Role != role || !original.Branches.SequenceEqual(branchIds) || original.Windows != serialized ||
                original.GivenNames != given || original.FamilyNames != family || original.ReplacesId != replaces)
                throw new ApplicationErrorException(InvitationErrors.IntentionConflict);
            await scope.CompleteAsync(token).ConfigureAwait(false);
            return Details(original);
        }

        windows = windows.Select(window => window.Bind(branchIds)).ToArray();
        schedule = Schedule(tenant, input.IntentionId, windows);
        if (WorkSchedule.HasOverlap(schedule) || branchIds.Any(id => !windows.Any(window => window.BranchId == id))) Invalid();

        foreach (var id in branchIds)
            if (await branches.FindBranchAsync(tenant, id, token).ConfigureAwait(false) is not { IsActive: true })
                throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);

        var now = clock.GetUtcNow();
        if (replaces is { } previousId)
        {
            var previous = await store.ReadAsync(tenant, previousId, token) ?? throw new ApplicationErrorException(InvitationErrors.Unavailable);
            if (previous.Status != "pending") throw new ApplicationErrorException(InvitationErrors.Conflict);
            var revoked = previous with { Status = "revoked" };
            await store.FinishAsync(revoked, null, now, Audit(revoked, actor, AuditAction.EmployeeInvitationRevoked, now), token);
        }
        if (await store.FindPendingAsync(tenant, email, token).ConfigureAwait(false) is not null)
            throw new ApplicationErrorException(InvitationErrors.Conflict);
        var row = new GmailDesignationRow(Guid.CreateVersion7(), tenant, access.MembershipId, input.IntentionId, email, role,
            branchIds, serialized, "pending", now, given is null ? now.AddDays(7) : null, null, given, family, replaces);
        await store.CreateAsync(row, Audit(row, actor, AuditAction.EmployeeInvitationCreated, now), token).ConfigureAwait(false);
        await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        RequireLicense(scope);
        await scope.CompleteAsync(token).ConfigureAwait(false);
        return Details(row);
    }

    public async Task<GmailDesignationDetails> RevokeAsync(Guid tenant, Guid actor, Guid id, CancellationToken token)
    {
        await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        await using var scope = await BeginAsync(tenant, token).ConfigureAwait(false);
        await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        await store.SetIdentityAsync(actor, null, token).ConfigureAwait(false);
        var row = await store.ReadAsync(tenant, id, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(InvitationErrors.Unavailable);
        if (row.Status == "claimed") throw new ApplicationErrorException(InvitationErrors.Conflict);
        if (row.Status == "pending")
        {
            row = row with { Status = "revoked" };
            var now = clock.GetUtcNow();
            await store.FinishAsync(row, null, now, Audit(row, actor, AuditAction.EmployeeInvitationRevoked, now), token).ConfigureAwait(false);
        }
        await AuthorizeAsync(tenant, actor, token).ConfigureAwait(false);
        RequireLicense(scope);
        await scope.CompleteAsync(token).ConfigureAwait(false);
        return Details(row);
    }

    // Called from the verified OIDC callback only. Discovery has no tenant authority.
    public Task<Guid[]> DiscoverAsync(Guid userId, VerifiedGoogleIdentity identity, CancellationToken token) =>
        userId != Guid.Empty && ClaimEmail(identity) is { } email
            ? store.DiscoverAsync(userId, identity.Subject, email, clock.GetUtcNow(), token) : Task.FromResult(Array.Empty<Guid>());

    // Each tenant uses a fresh scope. The license lock serializes issue/revoke/redeem and membership changes.
    public async Task ClaimAsync(Guid tenant, Guid userId, VerifiedGoogleIdentity identity, CancellationToken token)
    {
        if (userId != Guid.Empty && ClaimEmail(identity) is { } email)
            await ClaimAsync(tenant, identity.Subject, email, _ => Task.FromResult(userId), token).ConfigureAwait(false);
    }

    public Task<Guid?> RegisterAndClaimAsync(Guid tenant, User candidate, CancellationToken token) =>
        candidate.GoogleEmailVerified && Normalize(candidate.Email) is { } email
            ? ClaimAsync(tenant, candidate.GoogleSubject, email, async ct => (await identities.UpsertGoogleUserAsync(candidate, ct).ConfigureAwait(false)).Id, token)
            : Task.FromResult<Guid?>(null);

    private async Task<Guid?> ClaimAsync(Guid tenant, string subject, string email, Func<CancellationToken, Task<Guid>> bindIdentity, CancellationToken token)
    {
        await using var scope = await provisioning.BeginAsync(tenant, token).ConfigureAwait(false);
        if (scope is null || scope.TenantId != tenant || !scope.AllowsOperation(clock.GetUtcNow())) return null;
        var userId = await bindIdentity(token).ConfigureAwait(false);
        await store.SetIdentityAsync(userId, subject, token).ConfigureAwait(false);
        var row = await store.FindPendingAsync(tenant, email, token).ConfigureAwait(false);
        if (row is null || row.ExpiresAt <= clock.GetUtcNow()) return null;
        var issuer = await identities.FindMembershipAsync(tenant, row.IssuerId, token).ConfigureAwait(false);
        if (issuer is not { IsActive: true, Role: TenantRole.Owner } ||
            await identities.HasActiveMembershipAsync(tenant, userId, token).ConfigureAwait(false)) return null;
        foreach (var id in row.Branches)
        {
            var branch = await branches.FindBranchAsync(tenant, id, token).ConfigureAwait(false);
            if (branch is not { IsActive: true } || branch.TenantId != tenant) return null;
        }

        WorkWindow[] windows;
        try { windows = ReadWindows(row).Select(window => window.Bind(row.Branches)).ToArray(); }
        catch (ApplicationErrorException exception) when (exception.Error == ApplicationErrors.InvalidRequest) { return null; }
        if (WorkSchedule.HasOverlap(Schedule(tenant, row.Id, windows))) return null;
        var now = clock.GetUtcNow();
        var membership = await MembershipProvisioning.CreateAsync(identities,
            new(tenant, userId, TenantRoleCodes.FromCode(row.Role), userId, row.GivenNames, row.FamilyNames), now, token).ConfigureAwait(false);
        await identities.ReplaceBranchesAsync(tenant, membership.Id, row.Branches.Select(branch => MembershipBranch.Create(tenant, membership.Id, tenant, branch, tenant)).ToArray(),
            AuditTrail.Record(tenant, userId, AuditAction.MembershipBranchesReplaced, membership.Id, now, null, AuditTrail.BranchAssignments(row.Branches)), token).ConfigureAwait(false);
        var schedule = Schedule(tenant, membership.Id, windows);
        try
        {
            await identities.ReplaceScheduleAsync(tenant, membership.Id, schedule,
                AuditTrail.Record(tenant, userId, AuditAction.MembershipScheduleReplaced, membership.Id, now, null, AuditTrail.WorkSchedule(schedule)), token).ConfigureAwait(false);
        }
        catch (ApplicationErrorException exception) when (exception.Error == ApplicationErrors.WorkScheduleConflict)
        {
            return null; // Leave the designation pending and roll back all provisioning for this tenant.
        }
        var completed = clock.GetUtcNow();
        if (completed >= row.ExpiresAt || !scope.AllowsOperation(completed)) return null;
        row = row with { Status = "claimed", MembershipId = membership.Id };
        await store.FinishAsync(row, membership.Id, completed, Audit(row, userId, AuditAction.EmployeeInvitationApproved, completed), token).ConfigureAwait(false);
        var atCommit = clock.GetUtcNow();
        if (atCommit >= row.ExpiresAt || !scope.AllowsOperation(atCommit)) return null;
        await scope.CompleteAsync(token).ConfigureAwait(false);
        return userId;
    }

    private async Task<ITenantLicenseProvisioningScope> BeginAsync(Guid tenant, CancellationToken token)
    {
        var scope = await provisioning.BeginAsync(tenant, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        if (scope.TenantId == tenant) return scope;
        await scope.DisposeAsync().ConfigureAwait(false);
        throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
    }

    private void RequireLicense(ITenantLicenseProvisioningScope scope)
    {
        if (!scope.AllowsOperation(clock.GetUtcNow())) throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
    }

    private Task<AccessContext> AuthorizeAsync(Guid tenant, Guid actor, CancellationToken token) =>
        authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token);

    private static WorkSchedule[] Schedule(Guid tenant, Guid member, WorkWindow[] windows) => windows
        .Select(w => WorkSchedule.Create(tenant, member, tenant, w.DayOfWeek, w.StartTime, w.EndTime, w.EndsNextDay, w.BranchId)).ToArray();
    private static WorkWindow[] ReadWindows(GmailDesignationRow row) =>
        JsonSerializer.Deserialize<WorkWindow[]>(row.Windows) ?? throw new InvalidOperationException("Missing employee work windows.");
    private GmailDesignationDetails Details(GmailDesignationRow row) => Details(row, clock.GetUtcNow());
    public static GmailDesignationDetails Details(GmailDesignationRow row, DateTimeOffset at) => new(row.Id, row.TenantId, row.IntentionId, row.Email, row.Role, row.Branches,
        ReadWindows(row), row.Status == "pending" && row.ExpiresAt <= at ? "expired" : row.Status, row.ExpiresAt,
        row.GivenNames, row.FamilyNames, row.ReplacesId);
    private static AuditLog Audit(GmailDesignationRow row, Guid actor, AuditAction action, DateTimeOffset now) =>
        AuditTrail.Record(row.TenantId, actor, action, row.Id, now, null, JsonSerializer.Serialize(new
        { mode = "verified_google", row.Status, row.Role, row.IssuerId, row.MembershipId, row.ExpiresAt, row.ReplacesId }));
    private static void Invalid() => throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
}
