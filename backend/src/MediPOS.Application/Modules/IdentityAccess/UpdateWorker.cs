using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.IdentityAccess;

public sealed record UpdateWorkerCommand(Guid TenantId, Guid MembershipId, Guid ActorId,
    string GivenNames, string FamilyNames, TenantRole Role, bool Reactivate);

public sealed class UpdateWorker(IIdentityAccessStore identities, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorizer, TimeProvider clock)
{
    public async Task HandleAsync(UpdateWorkerCommand request, CancellationToken token)
    {
        await AuthorizeAsync(request, token).ConfigureAwait(false);
        await using var scope = await provisioning.BeginAsync(request.TenantId, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        if (scope.TenantId != request.TenantId) throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        await AuthorizeAsync(request, token).ConfigureAwait(false);
        var employee = await identities.FindMembershipAsync(request.TenantId, request.MembershipId, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.MembershipNotFound);
        if (employee.Role == TenantRole.Owner || employee.UserId == request.ActorId || request.Role == TenantRole.Owner)
            throw new ApplicationErrorException(new("access.role_denied", ErrorCategory.Forbidden, "Only another non-Owner worker can be managed here."));
        if (employee.ArchivedAt.HasValue) throw new ApplicationErrorException(ApplicationErrors.MembershipNotFound);

        var before = Snapshot(employee);
        var previousNames = (employee.GivenNames, employee.FamilyNames);
        try { employee.UpdateWorkerProfile(request.GivenNames, request.FamilyNames, request.Role); }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        if (request.Reactivate && !employee.IsActive)
        {
            if (await identities.HasActiveMembershipAsync(request.TenantId, employee.UserId, token).ConfigureAwait(false))
                throw new ApplicationErrorException(ApplicationErrors.MembershipDuplicate);
            if (WorkSchedule.HasOverlap(await identities.FindWorkScheduleAsync(request.TenantId, employee.Id, token).ConfigureAwait(false)))
                throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
            employee.ReactivateWorker();
        }
        var after = Snapshot(employee);
        if (before != after || previousNames != (employee.GivenNames, employee.FamilyNames))
        {
            var audit = AuditTrail.Record(request.TenantId, request.ActorId, AuditAction.MembershipWorkerUpdated, employee.Id,
                clock.GetUtcNow(), before, after);
            await identities.SaveWorkerAsync(employee, audit, token).ConfigureAwait(false);
        }
        await AuthorizeAsync(request, token).ConfigureAwait(false);
        if (!scope.AllowsOperation(clock.GetUtcNow())) throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        await scope.CompleteAsync(token).ConfigureAwait(false);
    }

    public async Task ArchiveAsync(Guid tenantId, Guid membershipId, Guid actorId, CancellationToken token)
    {
        await authorizer.RequireAsync(tenantId, null, actorId, TenantOperation.Administration, token);
        await using var scope = await provisioning.BeginAsync(tenantId, token) ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorizer.RequireAsync(tenantId, null, actorId, TenantOperation.Administration, token);
        var worker = await identities.FindMembershipAsync(tenantId, membershipId, token) ?? throw new ApplicationErrorException(ApplicationErrors.MembershipNotFound);
        if (worker.Role == TenantRole.Owner || worker.UserId == actorId)
            throw new ApplicationErrorException(new("access.role_denied", ErrorCategory.Forbidden, "Only another worker can be archived."));
        if (!worker.ArchivedAt.HasValue)
        {
            var at = clock.GetUtcNow();
            var before = Snapshot(worker);
            worker.ArchiveWorker(at);
            var audit = AuditTrail.Record(tenantId, actorId, AuditAction.MembershipWorkerUpdated, worker.Id, at, before, Snapshot(worker));
            await identities.SaveWorkerAsync(worker, audit, token);
        }
        await authorizer.RequireAsync(tenantId, null, actorId, TenantOperation.Administration, token);
        await scope.CompleteAsync(token);
    }

    private Task<AccessContext> AuthorizeAsync(UpdateWorkerCommand request, CancellationToken token) =>
        authorizer.RequireAsync(request.TenantId, null, request.ActorId, TenantOperation.Administration, token);

    // Record the change and access state without putting personal names in audit exports.
    private static string Snapshot(Membership membership) => JsonSerializer.Serialize(new
    {
        role = TenantRoleCodes.ToCode(membership.Role), membership.IsActive, membership.DeactivatedAt, membership.ArchivedAt,
        namesConfigured = membership.GivenNames is not null && membership.FamilyNames is not null,
    });
}
