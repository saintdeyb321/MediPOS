using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Inventory.GetExpiringLots;

namespace MediPOS.Application.Modules.Inventory;

public sealed record ProductStockDetails(Guid BusinessProductId, decimal QuantityAvailableBase, string? ProductName = null,
    decimal? PhysicalQuantityBase = null);
public sealed record LotStockDetails(Guid InventoryLotId, Guid BusinessProductId, string? BatchNumber, DateOnly? ExpirationDate, decimal QuantityAvailableBase,
    string? ProductName = null, decimal ReservedQuantityBase = 0, bool IsSellable = true, string? InternalLotCode = null, bool IsExpired = false)
{
    public decimal SellableQuantityBase => IsSellable ? QuantityAvailableBase - ReservedQuantityBase : 0m;
}
public sealed record OpeningSummary(Guid Id, Guid BranchId, string Reference, DateTimeOffset CreatedAt);
public sealed record OpeningLineDetails(Guid Id, string ProductName, decimal QuantityBase, decimal UnitCostBase, string? BatchNumber, DateOnly? ExpirationDate);
public sealed record OpeningDetails(OpeningSummary Document, IReadOnlyList<OpeningLineDetails> Lines);
public sealed record BranchAvailability(Guid BranchId, string BranchName, decimal PhysicalStockBase, decimal SellableStockBase);
public sealed record ProductAvailability(Guid BusinessProductId, string ProductName, decimal PhysicalStockBase, decimal SellableStockBase,
    IReadOnlyList<BranchAvailability> Branches, string InternalCode, decimal? RetailPrice = null, string? ProductType = null);
public sealed record InventoryAvailability(Guid TenantId, Guid? BranchId, IReadOnlyList<ProductAvailability> Products);
public sealed record InventoryMovement(Guid Id, Guid BranchId, string BranchName, Guid BusinessProductId, string ProductName,
    string Kind, decimal QuantityDeltaBase, DateTimeOffset OccurredAt);
public interface IInventoryDirectoryReader
{
    Task<IReadOnlyList<ProductStockDetails>> StockAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token);
    Task<IReadOnlyList<LotStockDetails>> LotsAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token);
    Task<IReadOnlyList<ExpiringLotSource>> ExpiringAsync(Guid tenantId, Guid branchId, Guid? productId, DateOnly today, int offset, int limit, CancellationToken token);
    Task<IReadOnlyList<ProductAvailability>> AvailabilityAsync(Guid tenantId, Guid? branchId, Guid[] productIds, string search,
        DateOnly today, int offset, int limit, bool activeOnly, CancellationToken token) => throw new NotSupportedException();
    Task<IReadOnlyList<InventoryMovement>> MovementsAsync(Guid tenantId, Guid? branchId, Guid? productId,
        int offset, int limit, CancellationToken token) => throw new NotSupportedException();
    Task<IReadOnlyList<OpeningSummary>> OpeningsAsync(Guid tenantId, Guid branchId, int offset, int limit, CancellationToken token) => throw new NotSupportedException();
    Task<OpeningDetails?> OpeningAsync(Guid tenantId, Guid branchId, Guid id, CancellationToken token) => throw new NotSupportedException();
}
public sealed class InventoryDirectoryQueries(IInventoryDirectoryReader reader, ITenantOperationAuthorizer authorization, TimeProvider clock)
{
    public async Task<IReadOnlyList<OpeningSummary>> OpeningsAsync(Guid tenantId, Guid branchId, int offset, int limit, CancellationToken token)
    {
        if (offset is < 0 or > 10_000 || limit is < 1 or > 50) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Administration, token);
        var result = await reader.OpeningsAsync(tenantId, branchId, offset, limit, token);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Administration, token);
        return result;
    }

    public async Task<OpeningDetails> OpeningAsync(Guid tenantId, Guid branchId, Guid id, CancellationToken token)
    {
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Administration, token);
        var result = await reader.OpeningAsync(tenantId, branchId, id, token);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Administration, token);
        return result ?? throw new ApplicationErrorException(new("inventory.opening_not_found", ErrorCategory.NotFound, "Opening was not found."));
    }

    public async Task<IReadOnlyList<InventoryMovement>> MovementsAsync(Guid tenantId, Guid? branchId, Guid? productId,
        int offset, int limit, CancellationToken token)
    {
        if (branchId == Guid.Empty || productId == Guid.Empty || offset is < 0 or > 10_000 || limit is < 1 or > 100)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Administration, token);
        var result = await reader.MovementsAsync(tenantId, branchId, productId, offset, limit, token);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Administration, token);
        return result;
    }
    public async Task<InventoryAvailability> AvailabilityAsync(Guid tenantId, Guid? branchId, Guid[] productIds, string search,
        int offset, int limit, bool activeOnly, CancellationToken token)
    {
        if (branchId == Guid.Empty || productIds.Length > 50 || productIds.Contains(Guid.Empty) ||
            productIds.Length != productIds.Distinct().Count() || search.Length > 128 || search.Any(char.IsControl) ||
            offset is < 0 or > 10_000 || limit is < 1 or > 50 || productIds.Length > 0 && (offset != 0 || search.Length != 0))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var operation = branchId.HasValue && activeOnly && productIds.Length > 0
            ? TenantOperation.Inventory : TenantOperation.Administration;
        await authorization.RequireAsync(tenantId, branchId, null, operation, token).ConfigureAwait(false);
        var rows = await reader.AvailabilityAsync(tenantId, branchId, productIds, search.Trim(), InventoryCalendar.Today(clock),
            offset, limit, activeOnly, token).ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, branchId, null, operation, token).ConfigureAwait(false);
        return new(tenantId, branchId, rows);
    }
    public Task<IReadOnlyList<ProductStockDetails>> StockAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token) =>
        ReadAsync(tenantId, branchId, productId, offset, limit, () => reader.StockAsync(tenantId, branchId, productId, offset, limit, token), token);
    public Task<IReadOnlyList<LotStockDetails>> LotsAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token) =>
        ReadAsync(tenantId, branchId, productId, offset, limit, () => reader.LotsAsync(tenantId, branchId, productId, offset, limit, token), token);
    public async Task<IReadOnlyList<ExpiringLotDetails>> ExpiringAsync(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, CancellationToken token)
    {
        var today = InventoryCalendar.Today(clock);
        var sources = await ReadAsync(tenantId, branchId, productId, offset, limit, () => reader.ExpiringAsync(tenantId, branchId, productId, today, offset, limit, token), token).ConfigureAwait(false);
        if (sources.Any(source => source.TenantId != tenantId || source.BranchId != branchId)) throw new ApplicationErrorException(ApplicationErrors.TenantScopeConflict);
        // Current role determines cost visibility; an Owner demoted during the read cannot receive costs.
        var current = await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Inventory, token).ConfigureAwait(false);
        try { return sources.Where(source => InventoryCalendar.IsExpiring(source.ExpirationDate, source.QuantityAvailableBase, today)).Select(source => ExpiringLotDetails.From(source, current.Role)).ToArray(); }
        catch (ArithmeticException) { throw new ApplicationErrorException(InventoryErrors.ValuationOutOfRange); }
    }
    private async Task<T> ReadAsync<T>(Guid tenantId, Guid branchId, Guid? productId, int offset, int limit, Func<Task<T>> read, CancellationToken token)
    {
        if (productId == Guid.Empty || offset is < 0 or > 10_000 || limit is < 1 or > 100) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Inventory, token).ConfigureAwait(false);
        var result = await read().ConfigureAwait(false);
        await authorization.RequireAsync(tenantId, branchId, null, TenantOperation.Inventory, token).ConfigureAwait(false);
        return result;
    }
}
