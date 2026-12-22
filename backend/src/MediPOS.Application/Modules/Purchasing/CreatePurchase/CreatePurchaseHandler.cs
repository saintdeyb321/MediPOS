using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.Branches;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.Purchasing;

namespace MediPOS.Application.Modules.Purchasing.CreatePurchase;

public sealed record PurchaseTermsInput(DateOnly CommercialDate, string PaymentCondition, DateOnly? DueDate,
    decimal DocumentaryTotal, PurchaseDocument? Document = null);

public sealed record CreatePurchaseCommand(Guid TenantId, Guid BranchId, Guid? SupplierId, string? DocumentReference, Guid ActorId,
    PurchaseTermsInput? Terms = null);

public sealed class CreatePurchaseHandler(IPurchasingStore store, IBranchesStore branches,
    ITenantLicenseProvisioning provisioning, TimeProvider clock, ITenantOperationAuthorizer authorization)
{
    public async Task<PurchaseDetails> HandleAsync(CreatePurchaseCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        AuditTrail.RequireActor(command.ActorId);
        await authorization.RequireAsync(command.TenantId, command.BranchId, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (command.BranchId == Guid.Empty || command.SupplierId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await using var scope = await PurchasingValidation.BeginAsync(command.TenantId, provisioning, clock, cancellationToken).ConfigureAwait(false);
        await authorization.RequireAsync(command.TenantId, command.BranchId, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        var purchase = await PurchasingValidation.CreateDraftAsync(command.TenantId, command.BranchId, command.SupplierId,
            command.DocumentReference, command.ActorId, branches, store, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (command.Terms is { } terms)
        {
            var branch = await branches.FindBranchAsync(command.TenantId, command.BranchId, cancellationToken).ConfigureAwait(false)
                ?? throw new ApplicationErrorException(ApplicationErrors.BranchNotFound);
            var buyer = await branches.FindLegalEntityAsync(command.TenantId, branch.LegalEntityId, cancellationToken).ConfigureAwait(false);
            var supplier = command.SupplierId.HasValue
                ? await store.FindSupplierAsync(command.TenantId, command.SupplierId.Value, cancellationToken).ConfigureAwait(false) : null;
            try
            {
                purchase.SetCommercialTerms(terms.CommercialDate, supplier, buyer?.Ruc, terms.Document, "manual",
                    terms.PaymentCondition, terms.DueDate, terms.DocumentaryTotal);
            }
            catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
            if (purchase.DocumentType is not null && await store.DocumentExistsAsync(purchase, cancellationToken).ConfigureAwait(false))
                throw new ApplicationErrorException(PurchasingErrors.DocumentExists);
        }
        await store.AddPurchaseAsync(purchase, cancellationToken).ConfigureAwait(false);
        await authorization.RequireAsync(command.TenantId, command.BranchId, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        await scope.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return PurchaseDetails.From(purchase);
    }
}
