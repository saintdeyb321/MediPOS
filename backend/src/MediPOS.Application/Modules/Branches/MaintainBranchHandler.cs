using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;

namespace MediPOS.Application.Modules.Branches;

public sealed record MaintainBranchCommand(Guid TenantId, Guid BranchId, Guid ActorId, string Name, bool IsActive, int ExpectedRevision);

public sealed class MaintainBranchHandler(IBranchesStore store, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public async Task<BranchDetails> HandleAsync(MaintainBranchCommand command, CancellationToken token)
    {
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token);
        if (string.IsNullOrWhiteSpace(command.Name) || command.Name.Trim().Length > 256 || command.ExpectedRevision < 0)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await using var scope = await provisioning.BeginAsync(command.TenantId, token)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        if (scope.TenantId != command.TenantId) throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token);
        var now = clock.GetUtcNow();
        if (!scope.AllowsOperation(now)) throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        var branch = await store.LockBranchAsync(command.TenantId, command.BranchId, token)
            ?? throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);
        if (branch.Revision != command.ExpectedRevision)
            throw Conflict("branch.changed", "The branch was edited by another session.");
        if (branch.IsActive && !command.IsActive)
        {
            if (branch.IsMainHub) throw Conflict("branch.main_hub_required", "Select another main hub first.");
            if (!await store.HasAnotherActiveBranchAsync(command.TenantId, command.BranchId, token))
                throw Conflict("branch.last_active", "At least one branch must remain active.");
            if (await store.HasPendingBranchOperationsAsync(command.TenantId, command.BranchId, token))
                throw Conflict("branch.operations_pending", "The branch has pending operations.");
        }
        var name = command.Name.Trim();
        if (branch.Name != name || branch.IsActive != command.IsActive)
        {
            var before = AuditTrail.BranchState(branch);
            branch.Maintain(name, command.IsActive);
            await store.SaveBranchAsync(branch, AuditTrail.Record(command.TenantId, command.ActorId, AuditAction.BranchMaintained,
                command.BranchId, now, before, AuditTrail.BranchState(branch)), token);
        }
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token);
        await scope.CompleteAsync(token);
        return BranchDetails.From(branch);
    }

    private static ApplicationErrorException Conflict(string code, string message) => new(new(code, ErrorCategory.Conflict, message));
}
