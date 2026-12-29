using MediPOS.Application.Modules.Transfers;
using MediPOS.Domain.Modules.Transfers;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Transfers.Persistence;

internal sealed class TransferDirectoryReader(MediPosDbContext context) : ITransferDirectoryReader, ITransferCounterpartReader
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
                          (!query.Status.HasValue || transfer.Status == query.Status) &&
                          (query.Group == null || (transfer.Status == TransferStatus.Received || transfer.Status == TransferStatus.Cancelled) ==
                              (query.Group == "completed"))
                      let differs = context.TransferLotAllocations.Any(lot => lot.TenantId == query.TenantId && lot.TransferId == transfer.Id &&
                          lot.ReceivedQuantityBase.HasValue && lot.ReceivedQuantityBase < lot.DispatchedQuantityBase)
                      where !query.Differences || differs
                      orderby transfer.RequestedAt descending, transfer.Id descending
                      select new TransferSummary(transfer.Id, source.Id, source.Name, destination.Id, destination.Name, transfer.Status, transfer.RequestedAt, transfer.UpdatedAt)
                      {
                          HasDifferences = differs,
                          DispatchedBy = transfer.Status != TransferStatus.InTransit ? null : context.TransferEvents
                              .Where(e => e.TenantId == query.TenantId && e.TransferId == transfer.Id && e.EventType == TransferEventType.Dispatched)
                              .Select(e => (Guid?)e.ActorId).FirstOrDefault(),
                      })
            .Skip(query.Offset).Take(query.Limit).ToListAsync(token).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TransferCounterpart>> ReadAsync(Guid tenant, Guid branch, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenant);
        var branches = context.Branches.AsNoTracking().Where(row => row.TenantId == tenant && row.IsActive);
        return await (from current in branches
                      join other in branches on current.LegalEntityId equals other.LegalEntityId
                      where current.Id == branch && other.Id != branch
                      orderby other.Name, other.Id
                      select new TransferCounterpart(other.Id, other.Name))
            .Skip(offset).Take(limit).ToListAsync(token).ConfigureAwait(false);
    }
}
