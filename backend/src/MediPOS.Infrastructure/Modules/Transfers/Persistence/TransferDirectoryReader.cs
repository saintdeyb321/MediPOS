using MediPOS.Application.Modules.Transfers;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Transfers.Persistence;

internal sealed class TransferDirectoryReader(MediPosDbContext context) : ITransferDirectoryReader
{
    public async Task<IReadOnlyList<TransferSummary>> ReadAsync(GetTransfersQuery query, CancellationToken token)
    {
        context.SelectTenant(query.TenantId);
        return await (from transfer in context.Transfers.AsNoTracking()
                      join source in context.Branches.AsNoTracking() on transfer.SourceBranchId equals source.Id
                      join destination in context.Branches.AsNoTracking() on transfer.DestinationBranchId equals destination.Id
                      where transfer.TenantId == query.TenantId &&
                          (!query.BranchId.HasValue || query.Direction != "destination" && transfer.SourceBranchId == query.BranchId ||
                           query.Direction != "source" && transfer.DestinationBranchId == query.BranchId) &&
                          (!query.Status.HasValue || transfer.Status == query.Status)
                      let differs = context.TransferLotAllocations.Any(lot => lot.TenantId == query.TenantId && lot.TransferId == transfer.Id &&
                          lot.ReceivedQuantityBase.HasValue && lot.ReceivedQuantityBase < lot.DispatchedQuantityBase)
                      where !query.Differences || differs
                      orderby transfer.RequestedAt descending, transfer.Id descending
                      select new TransferSummary(transfer.Id, source.Id, source.Name, destination.Id, destination.Name, transfer.Status, transfer.RequestedAt, transfer.UpdatedAt)
                      { HasDifferences = differs })
            .Skip(query.Offset).Take(query.Limit).ToListAsync(token).ConfigureAwait(false);
    }
}
