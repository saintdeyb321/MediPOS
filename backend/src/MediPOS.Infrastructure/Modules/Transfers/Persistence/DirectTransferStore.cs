using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Inventory;
using MediPOS.Application.Modules.Transfers;
using MediPOS.Application.Modules.Transfers.DispatchTransfer;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MediPOS.Infrastructure.Modules.Transfers.Persistence;

internal sealed class DirectTransferStore(MediPosDbContext context, TimeProvider clock) : ITransferDirectStore
{
    public async Task<DirectTransferWrite> DispatchAsync(DirectTransferCommand command, IReadOnlyList<Guid> lotIds,
        Func<IReadOnlyList<InventoryLot>, CancellationToken, Task<DirectTransferWrite>> prepare, CancellationToken token)
    {
        context.SelectTenant(command.TenantId);
        if (context.Database.CurrentTransaction is null || context.RecoverableWriteKind != DispatchDirectTransferHandler.ReceiptKind)
            throw new InvalidOperationException("Direct shipment requires its idempotent transaction.");
        try
        {
            await TransferRequestStore.LockBranchesAsync(context, command.TenantId, command.SourceBranchId, command.DestinationBranchId, token).ConfigureAwait(false);
            var lots = await TransferTransaction.LockLotsAsync(context, command.TenantId, command.SourceBranchId, lotIds, token).ConfigureAwait(false);
            if (lots.Count != lotIds.Count) throw new ApplicationErrorException(TransferErrors.InsufficientStock);
            await TransferTransaction.RequireSellableLotsAsync(context, command.TenantId, lots, InventoryCalendar.Today(clock), token).ConfigureAwait(false);
            var write = await prepare(lots, token).ConfigureAwait(false);
            foreach (var movement in write.Effects.Movements)
                lots.Single(lot => lot.Id == movement.InventoryLotId).ApplyTransferDispatch(movement);
            context.Transfers.Add(write.Transfer);
            context.TransferEvents.Add(write.Event);
            context.TransferLotAllocations.AddRange(write.Effects.Allocations);
            context.StockMovements.AddRange(write.Effects.Movements);
            context.AddAudit(write.Audit, command.TenantId, AuditAction.TransferDispatched, write.Transfer.Id);
            await context.SaveAuditedChangesAsync(token).ConfigureAwait(false);
            return write;
        }
        catch (DbUpdateConcurrencyException) { throw new ApplicationErrorException(TransferErrors.ConcurrentOperation); }
        catch (Exception error) when ((error as PostgresException ?? error.InnerException as PostgresException)?.SqlState
            is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
        { throw new ApplicationErrorException(TransferErrors.ConcurrentOperation); }
    }
}
