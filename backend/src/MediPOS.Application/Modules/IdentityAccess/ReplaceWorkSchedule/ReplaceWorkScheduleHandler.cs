using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.IdentityAccess.ReplaceWorkSchedule;

public sealed record WorkWindow(DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool EndsNextDay = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? BranchId = null)
{
    internal WorkWindow Bind(IReadOnlyList<Guid> assigned)
    {
        var branch = BranchId ?? (assigned.Count == 1 ? assigned[0] : Guid.Empty);
        if (branch == Guid.Empty || !assigned.Contains(branch))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        return this with { BranchId = branch };
    }
}
// ActorId is supplied by the authenticated server caller, never a freely bound HTTP field.
public sealed record ReplaceWorkScheduleCommand(Guid TenantId, Guid MembershipId, IReadOnlyList<WorkWindow> Windows, Guid ActorId,
    IReadOnlyList<Guid>? BranchIds = null);

public sealed class ReplaceWorkScheduleHandler(IIdentityAccessStore store, ITenantLicenseProvisioning provisioning, TimeProvider timeProvider,
    ITenantOperationAuthorizer authorization, IBranchesStore? branches = null)
{
    public async Task HandleAsync(ReplaceWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        AuditTrail.RequireActor(command.ActorId);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        ArgumentNullException.ThrowIfNull(command.Windows);
        var requested = command.Windows.ToArray();
        if (requested.Any(window => window is null) || requested.Distinct().Count() != requested.Length)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await using var scope = await provisioning.BeginAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (scope.TenantId != command.TenantId)
            throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        var membership = await store.FindMembershipAsync(command.TenantId, command.MembershipId, cancellationToken).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.MembershipNotFound);
        if (!membership.IsActive)
            throw new ApplicationErrorException(ApplicationErrors.MembershipInactive);
        var beforeIds = await store.FindBranchAssignmentsAsync(command.TenantId, membership.Id, cancellationToken).ConfigureAwait(false);
        var assigned = command.BranchIds ?? beforeIds;
        var assignments = new List<MembershipBranch>();
        if (command.BranchIds is not null)
        {
            if (membership.Role == TenantRole.Owner || branches is null || assigned.Count > 5 || requested.Length > 50 ||
                assigned.Distinct().Count() != assigned.Count || assigned.Contains(Guid.Empty) || requested.Any(window => window.BranchId is null))
                throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
            foreach (var id in assigned)
            {
                var branch = await branches.FindBranchAsync(command.TenantId, id, cancellationToken).ConfigureAwait(false);
                if (branch is not { IsActive: true } || branch.TenantId != command.TenantId)
                    throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);
                assignments.Add(MembershipBranch.Create(command.TenantId, membership.Id, membership.TenantId, branch.Id, branch.TenantId));
            }
        }
        if (membership.Role != TenantRole.Owner)
        {
            requested = requested.Select(window => window.Bind(assigned)).ToArray();
            if (command.BranchIds is null && branches is not null)
                foreach (var id in requested.Select(window => window.BranchId!.Value).Distinct())
                    if (await branches.FindBranchAsync(command.TenantId, id, cancellationToken).ConfigureAwait(false) is not { IsActive: true })
                        throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);
        }
        else if (requested.Any(window => window.BranchId is not null))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        WorkSchedule[] schedule;
        try
        {
            schedule = requested.Select(window => WorkSchedule.Create(command.TenantId, membership.Id, membership.TenantId,
                window.DayOfWeek, window.StartTime, window.EndTime, window.EndsNextDay, window.BranchId)).ToArray();
        }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        var existing = await store.FindWorkScheduleAsync(command.TenantId, membership.Id, cancellationToken).ConfigureAwait(false);
        var before = AuditTrail.WorkSchedule(existing);
        var after = AuditTrail.WorkSchedule(schedule);
        var beforeBranches = AuditTrail.BranchAssignments(beforeIds);
        var afterBranches = AuditTrail.BranchAssignments(assigned);
        if (command.BranchIds is not null && beforeBranches != afterBranches)
        {
            var audit = AuditTrail.Record(command.TenantId, command.ActorId, AuditAction.MembershipBranchesReplaced,
                membership.Id, timeProvider.GetUtcNow(), beforeBranches, afterBranches);
            await store.ReplaceBranchesAsync(command.TenantId, membership.Id, assignments, audit, cancellationToken).ConfigureAwait(false);
        }
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            if (WorkSchedule.HasOverlap(schedule))
                throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
            var audit = AuditTrail.Record(command.TenantId, command.ActorId, AuditAction.MembershipScheduleReplaced, membership.Id,
                timeProvider.GetUtcNow(), before, after);
            await store.ReplaceScheduleAsync(command.TenantId, membership.Id, schedule, audit, cancellationToken).ConfigureAwait(false);
        }
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        await scope.CompleteAsync(cancellationToken).ConfigureAwait(false);
    }
}
