using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Branches;

namespace MediPOS.Application.Modules.Branches;

public sealed class CorrectLegalEntity(IBranchesStore store, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public async Task<LegalEntityDetails> HandleAsync(Guid tenant, Guid id, string name, string expectedName, string expectedRuc,
        Guid actor, CancellationToken token, string? ruc = null, IReadOnlyList<Guid>? branchIds = null)
    {
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token);
        await using var scope = await provisioning.BeginAsync(tenant, token) ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token);
        var entity = await store.FindLegalEntityAsync(tenant, id, token) ?? throw new ApplicationErrorException(ApplicationErrors.LegalEntityNotFound);
        if (entity.LegalName != expectedName || entity.Ruc != expectedRuc)
            throw new ApplicationErrorException(new("legal_entity.changed", ErrorCategory.Conflict, "Fiscal details have changed."));
        await ValidateExistingAssignmentsAsync(store, tenant, id, branchIds, token);
        if (await store.HasFiscalHistoryAsync(tenant, id, token))
            throw new ApplicationErrorException(new("legal_entity.linked", ErrorCategory.Conflict, "The fiscal record is referenced by commercial history."));
        var before = AuditTrail.LegalEntityCreated(entity);
        if (ruc is not null && ruc.Trim() != expectedRuc)
        {
            if (!LegalEntity.IsValidRuc(ruc))
                throw new ApplicationErrorException(new("legal_entity.invalid_ruc", ErrorCategory.Validation, "The RUC check digit is invalid."));
            if (await store.RucExistsAsync(tenant, ruc.Trim(), id, token))
                throw new ApplicationErrorException(new("legal_entity.duplicate_ruc", ErrorCategory.Conflict, "The RUC already belongs to this tenant."));
            entity.CorrectRuc(ruc);
        }
        try { entity.CorrectName(name); }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        if (entity.LegalName != expectedName || entity.Ruc != expectedRuc)
        {
            var audit = AuditTrail.Record(tenant, actor, AuditAction.LegalEntityCorrected, id,
                clock.GetUtcNow(), before, AuditTrail.LegalEntityCreated(entity));
            await store.SaveFiscalIdentityAsync(entity, expectedName, expectedRuc, audit, token);
        }
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token);
        await scope.CompleteAsync(token);
        return LegalEntityDetails.From(entity);
    }

    internal static async Task ValidateExistingAssignmentsAsync(IBranchesStore store, Guid tenant, Guid? entityId, IReadOnlyList<Guid>? ids, CancellationToken token)
    {
        if (ids is null) return;
        if (ids.Count > 5 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Count)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        foreach (var id in ids)
        {
            var branch = await store.FindBranchAsync(tenant, id, token) ?? throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);
            if (branch.LegalEntityId != entityId)
                throw new ApplicationErrorException(new("legal_entity.branch_assigned", ErrorCategory.Conflict, "The branch already has a fiscal identity."));
        }
    }
}
