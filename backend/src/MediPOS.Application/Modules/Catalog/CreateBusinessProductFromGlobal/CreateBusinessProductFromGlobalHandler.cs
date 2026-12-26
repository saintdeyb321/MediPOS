using MediPOS.SharedKernel;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Application.Modules.Catalog.CreateBusinessProductFromGlobal;

// TenantId and ActorId come from authenticated server context; internal commands grant no authorization themselves.
public sealed record CreateBusinessProductFromGlobalCommand(Guid TenantId, Guid GlobalProductId, string? InternalCode,
    decimal RetailPrice, decimal? WholesalePrice, Guid ActorId, bool IsActive = true, string? Barcode = null, string? Traceability = null, IReadOnlyList<ProductUnitDefinition>? InitialUnits = null);

public sealed class CreateBusinessProductFromGlobalHandler(
    IGlobalCatalogStore globalStore, IBusinessProductStore store, ITenantLicenseProvisioning provisioning, TimeProvider timeProvider, ITenantOperationAuthorizer authorization, PresentationPricingOptions? pricing = null)
{
    public const string ReceiptKind = "product-adoption-v1";
    public async Task<BusinessProductDetails> HandleAsync(CreateBusinessProductFromGlobalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        AuditTrail.RequireActor(command.ActorId);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (pricing?.Enabled != true && command.InitialUnits?.Any(unit => unit?.RetailPricePerPresentation is not null) == true)
            throw new ApplicationErrorException(CatalogErrors.PresentationPricingDisabled);
        if (!ExactMoney.IsCentAmount(command.RetailPrice) || !ExactMoney.IsCentAmount(command.WholesalePrice ?? 0))
            throw new ApplicationErrorException(CatalogErrors.PricePrecision);
        if (command.TenantId == Guid.Empty || command.GlobalProductId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await using var scope = await provisioning.BeginAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (scope.TenantId != command.TenantId)
            throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        var now = timeProvider.GetUtcNow();
        if (!scope.AllowsOperation(now))
            throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        var global = await globalStore.FindProductAsync(command.GlobalProductId, cancellationToken).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(CatalogErrors.GlobalProductNotFound);
        if (!global.IsActive)
            throw new ApplicationErrorException(CatalogErrors.GlobalProductInactive);
        if (global.ProductType == ProductType.Medicine && global.MedicineProfile?.Data.IsNormalized != true)
            throw new ApplicationErrorException(CatalogErrors.PharmaNormalizationRequired);
        BusinessProduct product;
        try
        {
            var code = command.InternalCode ?? BusinessSku.Generate();
            product = BusinessProduct.FromGlobal(command.TenantId, global, code,
                command.RetailPrice, command.WholesalePrice, now, command.IsActive, command.Barcode, command.Traceability);
        }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        if (await store.InternalCodeExistsAsync(command.TenantId, product.InternalCode, cancellationToken).ConfigureAwait(false))
            throw new ApplicationErrorException(CatalogErrors.InternalCodeDuplicate);
        var audit = AuditTrail.Record(command.TenantId, command.ActorId, AuditAction.BusinessProductCreated, product.Id, now,
            null, CatalogAudit.Created(product));
        if (command.InitialUnits is null) await store.AddAsync(product, audit, cancellationToken).ConfigureAwait(false);
        else
        {
            IReadOnlyList<ProductUnit> units;
            try { units = ProductUnitConfiguration.Create(command.TenantId, product, command.InitialUnits); }
            catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
            await store.AddWithUnitsAsync(product, units, audit, cancellationToken).ConfigureAwait(false);
        }
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        await scope.CompleteAsync(cancellationToken).ConfigureAwait(false);
        return BusinessProductDetails.From(product);
    }
}
