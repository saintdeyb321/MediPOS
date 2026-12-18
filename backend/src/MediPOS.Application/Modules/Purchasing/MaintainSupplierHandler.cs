using System.Text.Json;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Purchasing.CreateSupplier;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Purchasing;

namespace MediPOS.Application.Modules.Purchasing;

public sealed record MaintainSupplierCommand(Guid TenantId, Guid SupplierId, Guid ActorId, string Name, string? Ruc,
    string? Contact, bool IsActive, int ExpectedRevision);

public sealed class MaintainSupplierHandler(IPurchasingStore store, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public async Task<SupplierDetails> HandleAsync(MaintainSupplierCommand command, CancellationToken token)
    {
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token);
        if (command.SupplierId == Guid.Empty || command.ExpectedRevision < 0)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        // Share the tenant license lock with supplier creation and purchase posting.
        await using var scope = await PurchasingValidation.BeginAsync(command.TenantId, provisioning, clock, token);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token);
        var supplier = await store.ReadSupplierForMaintenanceAsync(command.TenantId, command.SupplierId, token)
            ?? throw new ApplicationErrorException(PurchasingErrors.SupplierNotFound);
        if (supplier.Revision != command.ExpectedRevision)
            throw new ApplicationErrorException(new("purchasing.supplier_changed", ErrorCategory.Conflict, "The supplier was edited by another session."));

        var ruc = string.IsNullOrWhiteSpace(command.Ruc) ? null : command.Ruc.Trim();
        if (supplier.Ruc != ruc)
        {
            if (ruc is not null && (ruc.Length != 11 || !ruc.All(char.IsAsciiDigit)))
                throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
            if (await store.HasSupplierDocumentHistoryAsync(supplier, token))
                throw new ApplicationErrorException(new("purchasing.supplier_ruc_locked", ErrorCategory.Conflict, "The supplier RUC is linked to commercial documents."));
        }
        if ((supplier.Ruc != ruc || !supplier.IsActive && command.IsActive) && ruc is { Length: 11 } && ruc.All(char.IsAsciiDigit) &&
            (await store.FindSuppliersByRucAsync(command.TenantId, ruc, token)).Any(row => row.Id != supplier.Id))
            throw new ApplicationErrorException(PurchasingErrors.SupplierIdentityConflict);

        var before = Snapshot(supplier);
        var contactChanged = supplier.Contact != (string.IsNullOrWhiteSpace(command.Contact) ? null : command.Contact.Trim());
        bool changed;
        try { changed = supplier.Maintain(command.Name, ruc, command.Contact, command.IsActive); }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        if (changed)
            await store.SaveSupplierAsync(supplier, AuditTrail.Record(command.TenantId, command.ActorId, AuditAction.SupplierMaintained,
                supplier.Id, clock.GetUtcNow(), before, Snapshot(supplier, contactChanged)), token);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token);
        await scope.CompleteAsync(token);
        return SupplierDetails.From(supplier);
    }

    private static string Snapshot(Supplier supplier, bool contactChanged = false) => JsonSerializer.Serialize(new
        { supplier.Name, supplier.Ruc, supplier.IsActive, supplier.Revision, hasContact = supplier.Contact is not null, contactChanged });
}
