using MediPOS.Application.Modules.Inventory;
using MediPOS.Application.Modules.Reporting.Operational;
using MediPOS.Domain.Modules.Notifications;

namespace MediPOS.Application.Modules.Notifications;

// System-only ports: not registered as authenticated HTTP use cases and never accept client authority.
public interface IExpirationAlertsSystem
{
    Task<IReadOnlyList<Guid>> ReadTenantBatchAsync(Guid? afterTenantId, int limit, CancellationToken token);
    Task<int> ProcessTenantAsync(Guid tenantId, DateOnly today, int lotBatchSize, CancellationToken token);
    void TenantFailed(Guid tenantId, Exception exception);
    void RunCompleted(int processedTenants, int failedTenants, int insertedNotifications);
}
public readonly record struct StockAlertCursor(Guid BusinessProductId, Guid BranchId);

public interface IExpirationAlertsBatch : IAsyncDisposable
{
    Task ResolveAsync(DateOnly today, DateTimeOffset observedAt, CancellationToken token);
    Task<IReadOnlyList<OwnerStockRiskRow>> ReadStockAsync(StockAlertCursor? after, DateOnly today, int limit, CancellationToken token);
    Task<IReadOnlyList<InventoryExpirationLot>> ReadAsync(Guid? afterLotId, DateOnly today, int limit, CancellationToken token);
    Task<int> InsertAsync(Notification notification, CancellationToken token);
    Task CommitAsync(CancellationToken token);
}
public interface IExpirationAlertsStore
{
    // A null batch means the current tenant license does not allow operation at server time.
    Task<IExpirationAlertsBatch?> BeginAsync(Guid tenantId, CancellationToken token);
}
public sealed class GenerateTenantExpirationAlerts(IExpirationAlertsStore store, TimeProvider clock)
{
    public async Task<int> HandleAsync(Guid tenantId, DateOnly today, int batchSize, CancellationToken token)
    {
        if (tenantId == Guid.Empty || batchSize is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(batchSize));
        var inserted = await ScanExpiryAsync(tenantId, today, batchSize, token).ConfigureAwait(false);
        return inserted + await ScanStockAsync(tenantId, today, batchSize, token).ConfigureAwait(false);
    }

    private async Task<int> ScanExpiryAsync(Guid tenantId, DateOnly today, int batchSize, CancellationToken token)
    {
        Guid? after = null;
        var inserted = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            await using var batch = await store.BeginAsync(tenantId, token).ConfigureAwait(false);
            if (batch is null) return inserted;
            if (InventoryCalendar.Today(clock) != today) return inserted;
            if (!after.HasValue)
                await batch.ResolveAsync(today, clock.GetUtcNow(), token).ConfigureAwait(false);
            var lots = await batch.ReadAsync(after, today, batchSize, token).ConfigureAwait(false);
            foreach (var lot in lots)
            {
                if (lot.TenantId != tenantId || lot.QuantityAvailableBase <= 0 || lot.ExpirationDate > InventoryCalendar.ExpirationHorizon(today))
                    throw new InvalidOperationException("Expiration scan returned an ineligible or foreign lot.");
                inserted += await batch.InsertAsync(Notification.ExpiringLot(tenantId, lot.BranchId, lot.InventoryLotId,
                    lot.BusinessProductId, lot.ExpirationDate, clock.GetUtcNow()), token).ConfigureAwait(false);
            }
            await batch.CommitAsync(token).ConfigureAwait(false);
            if (lots.Count < batchSize) return inserted;
            after = lots[^1].InventoryLotId;
        }
    }

    private async Task<int> ScanStockAsync(Guid tenantId, DateOnly today, int batchSize, CancellationToken token)
    {
        StockAlertCursor? after = null;
        var inserted = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            await using var batch = await store.BeginAsync(tenantId, token).ConfigureAwait(false);
            if (batch is null || InventoryCalendar.Today(clock) != today) return inserted;
            var risks = await batch.ReadStockAsync(after, today, batchSize, token).ConfigureAwait(false);
            foreach (var risk in risks)
            {
                if (!risk.IsCritical || !risk.MinimumStockBase.HasValue)
                    throw new InvalidOperationException("Stock scan returned an ineligible observation.");
                inserted += await batch.InsertAsync(Notification.CriticalStock(tenantId, risk.BranchId,
                    risk.BusinessProductId, clock.GetUtcNow()), token).ConfigureAwait(false);
            }
            if (risks.Count == 0) return inserted;
            await batch.CommitAsync(token).ConfigureAwait(false);
            if (risks.Count < batchSize) return inserted;
            after = new(risks[^1].BusinessProductId, risks[^1].BranchId);
        }
    }
}
public sealed record ExpirationAlertsRunResult(int ProcessedTenants, int FailedTenants, int InsertedNotifications);
public sealed class RunExpirationAlertsJob(IExpirationAlertsSystem system, TimeProvider clock)
{
    public async Task<ExpirationAlertsRunResult> HandleAsync(CancellationToken token)
    {
        using var observation = MediPOS.SharedKernel.OperationalTelemetry.Begin(MediPOS.SharedKernel.ObservedOperation.ExpirationAlerts);
        try
        {
            var result = await ExecuteAsync(token).ConfigureAwait(false);
            observation.Complete(result.FailedTenants > 0 ? MediPOS.SharedKernel.OperationOutcome.PartialFailure : MediPOS.SharedKernel.OperationOutcome.Completed);
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { observation.Complete(MediPOS.SharedKernel.OperationOutcome.Cancelled); throw; }
    }

    private async Task<ExpirationAlertsRunResult> ExecuteAsync(CancellationToken token)
    {
        var today = InventoryCalendar.Today(clock);
        Guid? after = null; var processed = 0; var failed = 0; var inserted = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var tenants = await system.ReadTenantBatchAsync(after, 100, token).ConfigureAwait(false);
            foreach (var tenant in tenants)
            {
                try
                {
                    var notifications = await system.ProcessTenantAsync(tenant, today, 100, token).ConfigureAwait(false);
                    inserted += notifications;
                    MediPOS.SharedKernel.OperationalTelemetry.ExpirationResults(notifications, 0);
                    processed++;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception error)
                {
                    failed++; MediPOS.SharedKernel.OperationalTelemetry.ExpirationResults(0, 1);
                    system.TenantFailed(tenant, error);
                }
            }
            if (tenants.Count < 100) break;
            after = tenants[^1];
        }
        system.RunCompleted(processed, failed, inserted);
        return new(processed, failed, inserted);
    }
}
