using MediPOS.SharedKernel;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;

namespace MediPOS.Application.Modules.Catalog.CreateLocalBusinessProduct;

// TenantId and ActorId must be supplied by the authenticated server caller.
public sealed record CreateLocalBusinessProductCommand(Guid TenantId, string? InternalCode, ProductType ProductType,
    string Name, Guid CategoryId, string BrandOrLaboratory, string? Barcode, MedicineInput? Medicine,
    decimal RetailPrice, decimal? WholesalePrice, Guid ActorId, bool IsActive = true, string? Traceability = null,
    IReadOnlyList<ProductUnitDefinition>? InitialUnits = null, bool StockIntake = false);

public sealed class CreateLocalBusinessProductHandler(
    IGlobalCatalogStore globalStore, IBusinessProductStore store, ITenantLicenseProvisioning provisioning, TimeProvider timeProvider, ITenantOperationAuthorizer authorization, PresentationPricingOptions? pricing = null)
{
    public const string ReceiptKind = "product-local-v1";
    public async Task<BusinessProductDetails> HandleAsync(CreateLocalBusinessProductCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        AuditTrail.RequireActor(command.ActorId);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (pricing?.Enabled != true && command.InitialUnits?.Any(unit => unit?.RetailPricePerPresentation is not null) == true)
            throw new ApplicationErrorException(CatalogErrors.PresentationPricingDisabled);
        if (!ExactMoney.IsCentAmount(command.RetailPrice) || !ExactMoney.IsCentAmount(command.WholesalePrice ?? 0))
            throw new ApplicationErrorException(CatalogErrors.PricePrecision);
        if (command.TenantId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await using var scope = await provisioning.BeginAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, cancellationToken).ConfigureAwait(false);
        if (scope.TenantId != command.TenantId)
            throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        var now = timeProvider.GetUtcNow();
        if (!scope.AllowsOperation(now))
            throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        BusinessProduct product;
        try
        {
            product = BusinessProduct.CreateLocal(command.TenantId, command.InternalCode ?? BusinessSku.Generate(), command.ProductType, command.Name,
            command.CategoryId, command.BrandOrLaboratory, command.Barcode, command.Medicine?.ToData(),
            command.RetailPrice, command.WholesalePrice, now, command.IsActive, command.Traceability);
        }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        var category = await globalStore.FindCommercialCategoryAsync(command.TenantId, product.CategoryId, cancellationToken).ConfigureAwait(false);
        if (category is not { IsActive: true })
            throw new ApplicationErrorException(CatalogErrors.CategoryNotFound);
        if (category.IsMedicineSystemCategory() != (product.ProductType == ProductType.Medicine))
            throw new ApplicationErrorException(CatalogErrors.CategoryProductTypeMismatch);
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
