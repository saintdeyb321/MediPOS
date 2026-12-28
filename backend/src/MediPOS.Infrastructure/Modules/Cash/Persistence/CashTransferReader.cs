using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.Cash.GetCashTransfer;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Cash.Persistence;

internal sealed class CashTransferReader(MediPosDbContext context) : ICashTransferReader, ICashTransferHistoryReader
{
    public Task<CashTransfer?> FindAsync(Guid tenantId, Guid id, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return context.CashTransfers.AsNoTracking().SingleOrDefaultAsync(t => t.TenantId == tenantId && t.Id == id, cancellationToken);
    }
    public async Task<IReadOnlyList<CashTransfer>> PendingAsync(Guid tenantId, Guid? destinationBranchId, int offset, int limit, CancellationToken cancellationToken)
    {
        if (offset is < 0 or > 10000 || limit is < 1 or > 101) throw new ArgumentOutOfRangeException(nameof(limit));
        context.SelectTenant(tenantId);
        return await context.CashTransfers.AsNoTracking().Where(t => t.TenantId == tenantId && t.Status == CashTransferStatus.InTransit &&
                (!destinationBranchId.HasValue || t.DestinationBranchId == destinationBranchId))
            .OrderBy(t => t.DispatchedAt).ThenBy(t => t.Id).Skip(offset).Take(limit).ToArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CashTransferHistoryEntry>> HistoryAsync(Guid tenantId, Guid? branchId, CashTransferStatus? status,
        int offset, int limit, CancellationToken token, bool differences = false, bool incoming = false)
    {
        context.SelectTenant(tenantId);
        var branches = context.Branches.AsNoTracking().Where(branch => branch.TenantId == tenantId);
        var transfers = context.CashTransfers.AsNoTracking().Where(transfer => transfer.TenantId == tenantId &&
            (!branchId.HasValue || transfer.DestinationBranchId == branchId || !incoming && transfer.SourceBranchId == branchId) &&
            (!status.HasValue || transfer.Status == status) && (!differences || transfer.DiscrepancyCount.HasValue));
        var page = transfers.OrderByDescending(transfer => transfer.DispatchedAt).ThenByDescending(transfer => transfer.Id).Skip(offset).Take(limit);
        return await (from transfer in page
                      join source in branches on transfer.SourceBranchId equals source.Id into sources
                      from source in sources.DefaultIfEmpty()
                      join destination in branches on transfer.DestinationBranchId equals destination.Id into destinations
                      from destination in destinations.DefaultIfEmpty()
                      orderby transfer.DispatchedAt descending, transfer.Id descending
                      select new CashTransferHistoryEntry(transfer, source == null ? "Sucursal histórica" : source.Name,
                          destination == null ? "Sucursal histórica" : destination.Name)).ToArrayAsync(token).ConfigureAwait(false);
    }
}
