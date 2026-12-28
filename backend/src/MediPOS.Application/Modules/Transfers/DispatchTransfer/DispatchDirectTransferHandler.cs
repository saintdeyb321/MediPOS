using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Transfers;

namespace MediPOS.Application.Modules.Transfers.DispatchTransfer;

public sealed record DirectTransferLot(Guid InventoryLotId, decimal QuantityBase);
public sealed record DirectTransferLine(Guid BusinessProductId, Guid ProductUnitId, decimal Quantity, IReadOnlyList<DirectTransferLot> Lots);
public sealed record DirectTransferCommand(Guid TenantId, Guid SourceBranchId, Guid DestinationBranchId, IReadOnlyList<DirectTransferLine> Lines);
public sealed record DirectTransferWrite(Transfer Transfer, TransferEvent Event, TransferDispatchEffects Effects, AuditLog Audit);

public interface ITransferDirectStore
{
    Task<DirectTransferWrite> DispatchAsync(DirectTransferCommand command, IReadOnlyList<Guid> lotIds,
        Func<IReadOnlyList<InventoryLot>, CancellationToken, Task<DirectTransferWrite>> prepare, CancellationToken token);
}

public sealed class DispatchDirectTransferHandler(ResolveAccessContextHandler resolver, ITransferRequestStore directory,
    ITransferDirectStore store, TimeProvider clock)
{
    public const string ReceiptKind = "transfer-direct-v1";

    public async Task<TransferDetails> HandleAsync(DirectTransferCommand command, CancellationToken token)
    {
        if (command.TenantId == Guid.Empty || command.SourceBranchId == Guid.Empty || command.DestinationBranchId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        if (command.SourceBranchId == command.DestinationBranchId) throw new ApplicationErrorException(TransferErrors.SameBranches);
        if (command.Lines is not { Count: > 0 and <= Transfer.MaximumLines } ||
            command.Lines.Any(row => row is null || row.BusinessProductId == Guid.Empty || row.ProductUnitId == Guid.Empty ||
                !TransferQuantity.IsValid(row.Quantity) || row.Lots is not { Count: > 0 and <= Transfer.MaximumAllocations }) ||
            command.Lines.Select(row => (row.BusinessProductId, row.ProductUnitId)).Distinct().Count() != command.Lines.Count ||
            command.Lines.Sum(row => row.Lots.Count) > Transfer.MaximumAllocations)
            throw new ApplicationErrorException(TransferErrors.InvalidLines);
        var lots = command.Lines.SelectMany(row => row.Lots).ToArray();
        if (lots.Any(row => row is null || row.InventoryLotId == Guid.Empty || !TransferQuantity.IsValid(row.QuantityBase)))
            throw new ApplicationErrorException(TransferErrors.InvalidAllocation);
        await RequireSourceAsync(command, clock.GetUtcNow(), token).ConfigureAwait(false);
        var selected = lots.Select(row => row.InventoryLotId).Distinct().Order().ToArray();
        TransferRequestData? details = null;
        var result = await store.DispatchAsync(command, selected, async (locked, ct) =>
        {
            var now = clock.GetUtcNow();
            var access = await RequireSourceAsync(command, now, ct).ConfigureAwait(false);
            details = await directory.LoadAsync(command.TenantId, command.SourceBranchId, command.DestinationBranchId,
                command.Lines.Select(row => row.BusinessProductId).Distinct().ToArray(), command.Lines.Select(row => row.ProductUnitId).Distinct().ToArray(), ct).ConfigureAwait(false);
            if (!details.BranchesValid) throw new ApplicationErrorException(TransferErrors.InvalidLines);
            var transfer = Transfer.DirectShipment(command.TenantId, command.SourceBranchId, command.DestinationBranchId, now);
            try
            {
                var lines = command.Lines.Select(row => TransferLine.Create(transfer,
                    details.Products.Single(product => product.Id == row.BusinessProductId),
                    details.Units.Single(unit => unit.Id == row.ProductUnitId), row.Quantity)).ToArray();
                transfer.SetDirectShipmentLines(lines);
                var selections = command.Lines.SelectMany((line, index) => line.Lots.Select(lot =>
                    new TransferDispatchSelection(lines[index].Id, lot.InventoryLotId, lot.QuantityBase))).ToArray();
                var effects = TransferStockFlow.DispatchDirect(transfer, selections, locked, access.UserId, now);
                var dispatched = TransferEvent.Create(transfer, TransferEventType.Dispatched, access.UserId);
                return new(transfer, dispatched, effects, TransferOperation.Audit(transfer, dispatched, null,
                    new { direct = true, command.SourceBranchId, command.DestinationBranchId, allocationCount = effects.Allocations.Count }));
            }
            catch (InsufficientStockException) { throw new ApplicationErrorException(TransferErrors.InsufficientStock); }
            catch (TransferAllocationMismatchException) { throw new ApplicationErrorException(TransferErrors.QuantityMismatch); }
            catch (Exception error) when (error is ArgumentException or ArithmeticException or InvalidOperationException)
            { throw new ApplicationErrorException(TransferErrors.InvalidAllocation); }
        }, token).ConfigureAwait(false);
        return TransferDetails.From(new(result.Transfer, [result.Event], result.Effects.Allocations, details!.SourceBranchName, details.DestinationBranchName));
    }

    private async Task<AccessContext> RequireSourceAsync(DirectTransferCommand command, DateTimeOffset now, CancellationToken token)
    {
        var access = await TransferAccess.BranchAsync(resolver, command.TenantId, command.SourceBranchId, now, token).ConfigureAwait(false);
        if (access.Role is not (TenantRole.Owner or TenantRole.Pharmacist)) throw new ApplicationErrorException(TransferErrors.Forbidden);
        return access;
    }
}
