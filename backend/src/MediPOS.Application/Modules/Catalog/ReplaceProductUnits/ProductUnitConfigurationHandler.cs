using System.Text.Json;
using System.Text.Json.Serialization;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.AuditSupport;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.TenancyLicensing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.SharedKernel;

namespace MediPOS.Application.Modules.Catalog.ReplaceProductUnits;

public sealed record ProductUnitState(uint Version, IReadOnlyList<ProductUnit> Units, ProductType? ProductType = null);
public sealed record ProductUnitConfigurationDetails(uint Version, IReadOnlyList<ProductUnitDetails> Units)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PresentationPricingEnabled { get; init; }

    public static ProductUnitConfigurationDetails From(ProductUnitState value, bool enablePricing = false) =>
        new(value.Version, value.Units.Select(unit => enablePricing
            ? ProductUnitDetails.From(unit) with { PresentationPrice = PresentationPriceView.From(unit, value.Version) }
            : ProductUnitDetails.From(unit)).ToArray())
        { PresentationPricingEnabled = enablePricing };
}
public sealed record ProductUnitPriceChange(Guid UnitId, PresentationSalePrices Prices);
public sealed record ConfigureProductUnitsCommand(Guid TenantId, Guid ProductId, uint ExpectedVersion, IReadOnlyList<ProductUnitChange> Units,
    Guid ActorId, IReadOnlyList<ProductUnitPriceChange>? PresentationPrices = null);
public interface IProductUnitConfigurationStore
{
    Task<ProductUnitState?> ReadAsync(Guid tenantId, Guid productId, CancellationToken token);
    Task<ProductUnitState?> LockAsync(Guid tenantId, Guid productId, CancellationToken token);
    Task<ProductUnitState> SaveAsync(Guid tenantId, Guid productId, uint expectedVersion, IReadOnlyList<ProductUnit> units, AuditLog audit, CancellationToken token);
}

public sealed class ProductUnitConfigurationHandler(IProductUnitConfigurationStore store, ITenantLicenseProvisioning provisioning,
    ITenantOperationAuthorizer authorization, TimeProvider clock, PresentationPricingOptions? pricing = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public async Task<ProductUnitConfigurationDetails> ReadAsync(Guid tenantId, Guid productId, CancellationToken token)
    {
        if (productId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        var state = await store.ReadAsync(tenantId, productId, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(CatalogErrors.BusinessProductNotFound);
        await authorization.RequireAsync(tenantId, null, null, TenantOperation.Administration, token).ConfigureAwait(false);
        return ProductUnitConfigurationDetails.From(state, pricing?.Enabled == true);
    }

    public async Task<ProductUnitConfigurationDetails> HandleAsync(ConfigureProductUnitsCommand command, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(command);
        AuditTrail.RequireActor(command.ActorId);
        if (command.TenantId == Guid.Empty || command.ProductId == Guid.Empty || command.Units is null || command.ExpectedVersion == 0)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token).ConfigureAwait(false);
        if (pricing?.Enabled != true && command.Units.Any(unit => unit?.RetailPricePerPresentation is not null))
            throw new ApplicationErrorException(CatalogErrors.PresentationPricingDisabled);
        await using var scope = await provisioning.BeginAsync(command.TenantId, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(ApplicationErrors.LicenseNotFound);
        if (scope.TenantId != command.TenantId) throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token).ConfigureAwait(false);
        if (!scope.AllowsOperation(clock.GetUtcNow())) throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        var before = await store.LockAsync(command.TenantId, command.ProductId, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(CatalogErrors.BusinessProductNotFound);
        if (before.Version != command.ExpectedVersion) throw new ApplicationErrorException(CatalogErrors.ConcurrentChange);
        IReadOnlyList<ProductUnit> desired;
        try
        {
            desired = ProductUnitConfiguration.Edit(command.TenantId, command.ProductId, before.Units, command.Units, before.ProductType);
            if (command.PresentationPrices is { Count: > 0 } prices)
            {
                if (prices.Count > desired.Count || prices.Any(price => price is null || price.Prices is null ||
                    !desired.Any(unit => unit.Id == price.UnitId && unit.IsActive)))
                    throw new ArgumentException("Price changes must refer to active presentations of the selected item.");
                var priceById = prices.ToDictionary(price => price.UnitId);
                if (prices.Any(price => !ExactMoney.IsCentAmount(price.Prices.Retail ?? 0) || !ExactMoney.IsCentAmount(price.Prices.Wholesale ?? 0)))
                    throw new ApplicationErrorException(CatalogErrors.PricePrecision);
                desired = desired.Select(unit => priceById.TryGetValue(unit.Id, out var price) ? unit.WithSalePrices(price.Prices) : unit).ToArray();
            }
        }
        catch (ArgumentException) { throw new ApplicationErrorException(ApplicationErrors.InvalidRequest); }
        var beforeJson = Snapshot(before.Units);
        var afterJson = Snapshot(desired);
        var result = before;
        if (!string.Equals(beforeJson, afterJson, StringComparison.Ordinal))
        {
            var audit = AuditTrail.Record(command.TenantId, command.ActorId, AuditAction.BusinessProductUnitsChanged,
                command.ProductId, clock.GetUtcNow(), beforeJson, afterJson);
            result = await store.SaveAsync(command.TenantId, command.ProductId, command.ExpectedVersion, desired, audit, token).ConfigureAwait(false);
        }
        await authorization.RequireAsync(command.TenantId, null, command.ActorId, TenantOperation.Administration, token).ConfigureAwait(false);
        if (!scope.AllowsOperation(clock.GetUtcNow())) throw new ApplicationErrorException(ApplicationErrors.LicenseDenied);
        await scope.CompleteAsync(token).ConfigureAwait(false);
        return ProductUnitConfigurationDetails.From(result, pricing?.Enabled == true);
    }

    private static string Snapshot(IEnumerable<ProductUnit> units)
    {
        var ordered = units.OrderBy(value => value.Id).ToArray();
        var details = ordered.Select(ProductUnitDetails.From);
        var prices = ordered.Where(unit => unit.RetailPricePerPresentation.HasValue || unit.WholesalePriceMode != WholesalePresentationPrice.Legacy)
            .Select(unit => new { unit.Id, Prices = unit.SalePrices() }).ToArray();
        return prices.Length == 0 ? JsonSerializer.Serialize(new { units = details }, Json) :
            JsonSerializer.Serialize(new { units = details, presentationPrices = prices }, Json);
    }
}
