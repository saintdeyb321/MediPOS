using MediPOS.SharedKernel;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;

namespace MediPOS.Application.Modules.Catalog.UpdateBusinessProductPrices;

// TenantId and ActorId are authenticated server context, never freely trusted HTTP fields.
public sealed record UpdateBusinessProductPricesCommand(Guid TenantId, Guid ProductId, decimal RetailPrice, decimal? WholesalePrice, Guid ActorId,
    bool PreserveWholesale = false, Guid? SourcePurchaseLineId = null, uint? ExpectedVersion = null);

public sealed class UpdateBusinessProductPricesHandler(IBusinessProductStore store, ITenantLicenseProvisioning provisioning, TimeProvider timeProvider, ITenantOperationAuthorizer authorization)
{
    public async Task<BusinessProductDetails> HandleAsync(UpdateBusinessProductPricesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        AuditTrail.RequireActor(command.ActorId);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (!ExactMoney.IsCentAmount(command.RetailPrice) || !ExactMoney.IsCentAmount(command.WholesalePrice ?? 0))
            throw new ApplicationErrorException(CatalogErrors.PricePrecision);
        if (command.TenantId == Guid.Empty || command.ProductId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await using var scope = await provisioning.BeginAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (scope.TenantId != command.TenantId)
            throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        var now = timeProvider.GetUtcNow();
        if (!scope.AllowsOperation(now))
            throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        var product = (command.ExpectedVersion.HasValue
            ? await store.FindForUpdateAsync(command.TenantId, command.ProductId, cancellationToken).ConfigureAwait(false)
            : await store.FindAsync(command.TenantId, command.ProductId, cancellationToken).ConfigureAwait(false))
            ?? throw new ApplicationErrorException(CatalogErrors.BusinessProductNotFound);
        if (command.ExpectedVersion is { } expected && store.ReadLockedVersion(product) != expected)
            throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
        if (product.TenantId != command.TenantId)
            throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        var before = CatalogAudit.Prices(product);
        bool changed;
        try { changed = product.UpdatePrices(command.RetailPrice, command.PreserveWholesale ? product.WholesalePrice : command.WholesalePrice); }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        if (changed)
        {
            var audit = AuditTrail.Record(command.TenantId, command.ActorId, AuditAction.BusinessProductPriceChanged, product.Id, now,
                before, CatalogAudit.Prices(product, command.SourcePurchaseLineId));
            await store.SaveAsync(product, audit, cancellationToken).ConfigureAwait(false);
        }
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        await scope.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return BusinessProductDetails.From(product);
    }
}
