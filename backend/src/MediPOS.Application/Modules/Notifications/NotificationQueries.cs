using MediPOS.Application.Modules.Inventory;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Notifications;

namespace MediPOS.Application.Modules.Notifications;

public static class NotificationQueries
{
    public static IQueryable<Notification> Visible(IQueryable<Notification> notifications, NotificationScope scope) =>
        notifications.Where(value => value.TenantId == scope.TenantId && (!scope.BranchId.HasValue || value.BranchId == scope.BranchId));

    public static IQueryable<Notification> Unread(IQueryable<Notification> notifications, IQueryable<NotificationReadState> reads, NotificationScope scope) =>
        Visible(notifications, scope).Where(value => !reads.Any(read => read.TenantId == scope.TenantId &&
            read.NotificationId == value.Id && read.MembershipId == scope.MembershipId));

    public static IQueryable<NotificationDetails> Page(IQueryable<Notification> notifications, IQueryable<NotificationReadState> reads,
        IQueryable<InventoryLot> lots, IQueryable<BusinessProduct> products, NotificationScope scope, bool onlyUnread, int offset, int limit)
    {
        var today = scope.TodayLocal;
        var actionable = InventoryExpirationQueries.InRange(lots, products.Where(product => product.IsActive),
            scope.TenantId, scope.BranchId, DateOnly.MinValue, InventoryCalendar.ExpirationHorizon(today));
        var visible = onlyUnread ? Unread(notifications, reads, scope) : Visible(notifications, scope);
        return (from notification in visible
                join product in products on new { notification.TenantId, Id = notification.BusinessProductId } equals new { product.TenantId, product.Id }
                join inventoryLot in lots on new { notification.TenantId, notification.InventoryLotId }
                    equals new { inventoryLot.TenantId, InventoryLotId = (Guid?)inventoryLot.Id } into inventoryLots
                from lot in inventoryLots.DefaultIfEmpty()
                join state in reads.Where(read => read.TenantId == scope.TenantId && read.MembershipId == scope.MembershipId)
                    on new { notification.TenantId, Id = notification.Id } equals new { state.TenantId, Id = state.NotificationId } into states
                from read in states.DefaultIfEmpty()
                orderby notification.CreatedAt descending, notification.Id descending
                select new NotificationDetails
                {
                    NotificationId = notification.Id,
                    Type = notification.Type,
                    BranchId = notification.BranchId,
                    ProductId = notification.BusinessProductId,
                    ProductName = product.Name,
                    InventoryLotId = notification.InventoryLotId,
                    BatchNumber = lot == null ? null : lot.BatchNumber,
                    ExpirationDate = notification.ExpirationDate,
                    DaysUntilExpiration = notification.ExpirationDate.HasValue
                        ? notification.ExpirationDate!.Value.DayNumber - today.DayNumber : null,
                    Title = notification.Title,
                    Message = notification.Message,
                    CreatedAt = notification.CreatedAt,
                    IsRead = read != null,
                    ReadAt = read == null ? null : read.ReadAt,
                    ResolvedAt = notification.ResolvedAt,
                    IsCurrentlyActionable = notification.ResolvedAt == null &&
                        (notification.Type == Notification.BranchStockCritical ||
                            actionable.Any(current => current.InventoryLotId == notification.InventoryLotId &&
                                current.BranchId == notification.BranchId && current.ExpirationDate == notification.ExpirationDate)),
                }).Skip(offset).Take(limit);
    }
}
