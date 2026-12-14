using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;

namespace MediPOS.Application.Modules.Branches;

public sealed class CorrectLegalEntity(IBranchesStore store, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public async Task<LegalEntityDetails> HandleAsync(Guid tenant, Guid id, string name, string expectedName, string expectedRuc,
        Guid actor, CancellationToken token)
    {
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token);
        await using var scope = await provisioning.BeginAsync(tenant, token) ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token);
        var entity = await store.FindLegalEntityAsync(tenant, id, token) ?? throw new ApplicationErrorException(ApplicationErrors.LegalEntityNotFound);
        if (entity.LegalName != expectedName || entity.Ruc != expectedRuc)
            throw new ApplicationErrorException(new("legal_entity.changed", ErrorCategory.Conflict, "Fiscal details have changed."));
        if (await store.HasFiscalHistoryAsync(tenant, id, token))
            throw new ApplicationErrorException(new("legal_entity.linked", ErrorCategory.Conflict, "The fiscal record is referenced by commercial history."));
        var before = AuditTrail.LegalEntityCreated(entity);
        try { entity.CorrectName(name); }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        if (entity.LegalName != expectedName)
        {
            var audit = AuditTrail.Record(tenant, actor, AuditAction.LegalEntityCorrected, id,
                clock.GetUtcNow(), before, AuditTrail.LegalEntityCreated(entity));
            await store.SaveLegalNameAsync(entity, expectedName, audit, token);
        }
        await authorization.RequireAsync(tenant, null, actor, TenantOperation.Administration, token);
        await scope.CompleteAsync(token);
        return LegalEntityDetails.From(entity);
    }
}
