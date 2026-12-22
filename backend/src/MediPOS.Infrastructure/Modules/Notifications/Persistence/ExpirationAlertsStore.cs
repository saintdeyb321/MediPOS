using MediPOS.Application.Modules.Inventory;
using MediPOS.Application.Modules.Notifications;
using MediPOS.Application.Modules.Reporting.Operational;
using MediPOS.Domain.Modules.Notifications;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MediPOS.Infrastructure.Modules.Notifications.Persistence;

internal sealed class ExpirationAlertsStore(MediPosDbContext context, TimeProvider clock) : IExpirationAlertsStore
{
    public async Task<IExpirationAlertsBatch?> BeginAsync(Guid tenantId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
        try
        {
            // Serialize only notification observations for a tenant. This takes no inventory or cash lock.
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                SELECT pg_advisory_xact_lock(hashtextextended('medipos.notification-risk/' || {tenantId}::text, 0))
                """, token).ConfigureAwait(false);
            var license = await context.Licenses.AsNoTracking().SingleOrDefaultAsync(token).ConfigureAwait(false);
            if (license is null || !license.AllowsOperation(clock.GetUtcNow())) { await transaction.DisposeAsync().ConfigureAwait(false); return null; }
            return new Batch(context, transaction, tenantId);
        }
        catch { await transaction.DisposeAsync().ConfigureAwait(false); throw; }
    }
    private sealed class Batch(MediPosDbContext context, IDbContextTransaction transaction, Guid tenantId) : IExpirationAlertsBatch
    {
        private IQueryable<InventoryExpirationLot> Expiring(DateOnly today) =>
            InventoryExpirationQueries.InRange(context.InventoryLots.AsNoTracking(),
                context.BusinessProducts.AsNoTracking().Where(value => value.IsActive),
                tenantId, null, DateOnly.MinValue, InventoryCalendar.ExpirationHorizon(today));

        private IQueryable<OwnerStockRiskRow> StockRisk(DateOnly today) =>
            OperationalInventoryQueries.Risk(context.Branches.AsNoTracking(), context.BusinessProducts.AsNoTracking(),
                context.InventoryLots.AsNoTracking(), context.BranchProductStockThresholds.AsNoTracking(),
                new(new(tenantId, null, today), null, true, 0, 0));

        public async Task ResolveAsync(DateOnly today, DateTimeOffset observedAt, CancellationToken token)
        {
            var expiry = Expiring(today);
            var stock = StockRisk(today);
            var open = context.Notifications.Where(row => row.TenantId == tenantId && row.ResolvedAt == null && row.CreatedAt <= observedAt);
            await open.Where(row => row.Type == Notification.LotExpiring30Days &&
                    !expiry.Any(lot => lot.InventoryLotId == row.InventoryLotId && lot.BranchId == row.BranchId &&
                        lot.ExpirationDate == row.ExpirationDate))
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.ResolvedAt, observedAt), token).ConfigureAwait(false);
            await open.Where(row => row.Type == Notification.BranchStockCritical &&
                    !stock.Any(risk => risk.BusinessProductId == row.BusinessProductId && risk.BranchId == row.BranchId))
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.ResolvedAt, observedAt), token).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<OwnerStockRiskRow>> ReadStockAsync(StockAlertCursor? after, DateOnly today, int limit, CancellationToken token)
        {
            var stock = StockRisk(today);
            if (after is { } cursor)
                stock = stock.Where(row => row.BusinessProductId.CompareTo(cursor.BusinessProductId) > 0 ||
                    row.BusinessProductId == cursor.BusinessProductId && row.BranchId.CompareTo(cursor.BranchId) > 0);
            return await stock.OrderBy(row => row.BusinessProductId).ThenBy(row => row.BranchId)
                .Take(limit).ToListAsync(token).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<InventoryExpirationLot>> ReadAsync(Guid? afterLotId, DateOnly today, int limit, CancellationToken token) =>
            await Expiring(today).Where(value => !afterLotId.HasValue || value.InventoryLotId.CompareTo(afterLotId.Value) > 0)
                .OrderBy(value => value.InventoryLotId).Take(limit).ToListAsync(token).ConfigureAwait(false);

        public Task<int> InsertAsync(Notification notification, CancellationToken token)
        {
            if (notification.TenantId != tenantId) throw new InvalidOperationException("Notification tenant must match the batch.");
            return context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO notifications (id, tenant_id, branch_id, type, inventory_lot_id, business_product_id, title, message, expiration_date, created_at)
                VALUES ({notification.Id}, {notification.TenantId}, {notification.BranchId}, {notification.Type}, {notification.InventoryLotId},
                    {notification.BusinessProductId}, {notification.Title}, {notification.Message}, {notification.ExpirationDate}, {notification.CreatedAt})
                ON CONFLICT DO NOTHING
                """, token);
        }
        public Task CommitAsync(CancellationToken token) => transaction.CommitAsync(token);
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
