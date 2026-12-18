using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.Purchasing;

namespace MediPOS.Application.Modules.Purchasing.CreateSupplier;

// Suppliers are shared tenant configuration; branch purchasing permission does not grant administration.
public sealed record CreateSupplierCommand(Guid TenantId, string Name, string? Ruc, string? Contact, Guid ActorId, Guid? ContextBranchId = null);
public sealed record SupplierDetails(Guid Id, string Name, string? Ruc, string? Contact, bool IsActive, DateTimeOffset CreatedAt, int Revision = 0)
{
    public static SupplierDetails From(Supplier supplier) => new(supplier.Id, supplier.Name, supplier.Ruc,
        supplier.Contact, supplier.IsActive, supplier.CreatedAt, supplier.Revision);
}

public sealed class CreateSupplierHandler(IPurchasingStore store, ITenantLicenseProvisioning provisioning, TimeProvider clock, ITenantOperationAuthorizer authorization)
{
    public async Task<SupplierDetails> HandleAsync(CreateSupplierCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        AuditTrail.RequireActor(command.ActorId);
        var permission = command.ContextBranchId.HasValue ? TenantOperation.Purchasing : TenantOperation.Administration;
        await authorization.RequireAsync(command.TenantId, command.ContextBranchId, command.ActorId, permission, cancellationToken).ConfigureAwait(false);
        await using var scope = await PurchasingValidation.BeginAsync(command.TenantId, provisioning, clock, cancellationToken).ConfigureAwait(false);
        await authorization.RequireAsync(command.TenantId, command.ContextBranchId, command.ActorId, permission, cancellationToken).ConfigureAwait(false);
        Supplier supplier;
        try { supplier = Supplier.Create(command.TenantId, command.Name, command.Ruc, command.Contact, clock.GetUtcNow()); }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        if (supplier.Ruc is { Length: 11 } ruc && ruc.All(char.IsAsciiDigit))
        {
            // The tenant provisioning scope serializes supplier creation on the license row.
            var matching = await store.FindSuppliersByRucAsync(command.TenantId, ruc, cancellationToken).ConfigureAwait(false);
            if (matching.Count > 0)
            {
                if (matching.Count != 1 || !matching[0].IsActive ||
                    !string.Equals(matching[0].Name, supplier.Name, StringComparison.OrdinalIgnoreCase))
                    throw new ApplicationErrorException(PurchasingErrors.SupplierIdentityConflict);
                supplier = matching[0];
            }
            else await store.AddSupplierAsync(supplier, cancellationToken).ConfigureAwait(false);
        }
        else await store.AddSupplierAsync(supplier, cancellationToken).ConfigureAwait(false);
        await authorization.RequireAsync(command.TenantId, command.ContextBranchId, command.ActorId, permission, cancellationToken).ConfigureAwait(false);
        await scope.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return SupplierDetails.From(supplier);
    }
}
