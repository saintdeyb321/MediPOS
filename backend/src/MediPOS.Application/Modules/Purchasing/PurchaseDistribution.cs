using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;
using MediPOS.Application.Modules.Transfers;
using MediPOS.Application.Modules.Transfers.ApproveTransfer;
using MediPOS.Application.Modules.Transfers.DispatchTransfer;
using MediPOS.Application.Modules.Transfers.RequestTransfer;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Transfers;

namespace MediPOS.Application.Modules.Purchasing;

public sealed record PurchaseDistributionAllocation(int LineIndex, Guid DestinationBranchId, decimal Quantity);
public sealed record PurchaseDistributionStatus(Guid TransferId, Guid DestinationBranchId, string DestinationBranchName, string Status);
public sealed record IntakeDistributionLine(Guid SourceLineId, Guid BusinessProductId, Guid UnitId, decimal Quantity, decimal Factor);

public interface IPurchaseDistributionStore
{
    Task<IReadOnlyDictionary<Guid, InventoryLot>> ReadAcquiredLotsAsync(Guid tenantId, Guid sourceBranchId, Guid[] sourceLines, bool opening, CancellationToken token);
    Task SaveAsync(Guid tenantId, IReadOnlyList<PurchaseTransferReservation> reservations, CancellationToken token);
    Task<IReadOnlyList<PurchaseDistributionStatus>> ReadAsync(Guid tenantId, Guid purchaseId, CancellationToken token);
}

public sealed class PurchaseDistribution(RequestTransferHandler transfers, ApproveTransferHandler approve, DispatchTransferHandler dispatch,
    IPurchaseDistributionStore store, ITenantOperationAuthorizer authorization)
{
    public Task PlanAsync(Guid tenantId, Guid branchId, Guid actor, Guid purchaseId, IReadOnlyList<ReviewedReceiptLine> requestLines,
        IReadOnlyList<PurchaseLineDetails> savedLines, IReadOnlyList<PurchaseDistributionAllocation> plan, bool dispatchNow, CancellationToken token) =>
        PlanIntakeAsync(tenantId, branchId, actor, purchaseId, savedLines.Select((line, index) =>
            new IntakeDistributionLine(line.Id, line.BusinessProductId, requestLines[index].Line.ProductUnitId, line.Quantity, line.ConversionToBaseSnapshot)).ToArray(),
            plan, dispatchNow, false, token);

    public Task PlanOpeningAsync(Guid tenantId, Guid branchId, Guid actor, Guid openingId, IReadOnlyList<IntakeDistributionLine> lines,
        IReadOnlyList<PurchaseDistributionAllocation> plan, bool dispatchNow, CancellationToken token) =>
        PlanIntakeAsync(tenantId, branchId, actor, openingId, lines, plan, dispatchNow, true, token);

    private async Task PlanIntakeAsync(Guid tenantId, Guid branchId, Guid actor, Guid documentId, IReadOnlyList<IntakeDistributionLine> savedLines,
        IReadOnlyList<PurchaseDistributionAllocation> plan, bool dispatchNow, bool opening, CancellationToken token)
    {
        if (plan.Count == 0) return;
        await authorization.RequireAsync(tenantId, null, actor, TenantOperation.Administration, token).ConfigureAwait(false);
        if (plan.Count > Transfer.MaximumAllocations || plan.Any(row => row is null || row.LineIndex < 0 || row.LineIndex >= savedLines.Count ||
            row.DestinationBranchId == Guid.Empty || row.DestinationBranchId == branchId || !TransferQuantity.IsValid(row.Quantity)) ||
            plan.Select(row => (row.LineIndex, row.DestinationBranchId)).Distinct().Count() != plan.Count)
            throw new ApplicationErrorException(TransferErrors.InvalidAllocation);
        var byLine = plan.GroupBy(row => row.LineIndex).ToArray();
        if (byLine.Any(group => TransferStockFlow.Sum(group.Select(row => row.Quantity)) > savedLines[group.Key].Quantity))
            throw new ApplicationErrorException(TransferErrors.QuantityMismatch);

        var lots = await store.ReadAcquiredLotsAsync(tenantId, branchId, byLine.Select(group => savedLines[group.Key].SourceLineId).ToArray(), opening, token).ConfigureAwait(false);
        var resolved = new List<(Guid TransferId, Guid LineId, Guid PurchaseLineId, decimal QuantityBase)>(plan.Count);
        foreach (var destination in plan.GroupBy(row => row.DestinationBranchId).OrderBy(group => group.Key))
        {
            var transferLines = destination.GroupBy(row => savedLines[row.LineIndex].UnitId).Select(group =>
                new TransferLineInput(savedLines[group.First().LineIndex].BusinessProductId, group.Key,
                    TransferStockFlow.Sum(group.Select(row => row.Quantity)))).ToArray();
            var transfer = await transfers.HandleAsync(new(tenantId, branchId, destination.Key, transferLines), token).ConfigureAwait(false);
            foreach (var row in destination)
            {
                var saved = savedLines[row.LineIndex];
                var unitId = saved.UnitId;
                var line = transfer.Lines.Single(value => value.BusinessProductId == saved.BusinessProductId && value.ProductUnitIdSnapshot == unitId);
                try
                {
                    var baseQuantity = ProductUnit.ConvertExactly(row.Quantity, saved.Factor);
                    resolved.Add((transfer.Id, line.Id, saved.SourceLineId, baseQuantity));
                }
                catch (Exception error) when (error is ArgumentException or ArithmeticException) { throw new ApplicationErrorException(TransferErrors.InvalidAllocation); }
            }
        }
        var reservations = new List<PurchaseTransferReservation>(plan.Count);
        try
        {
            foreach (var row in resolved)
                reservations.Add(opening
                    ? PurchaseTransferReservation.CreateForOpening(documentId, row.TransferId, row.LineId, lots[row.PurchaseLineId], row.QuantityBase)
                    : PurchaseTransferReservation.Create(documentId, row.TransferId, row.LineId, lots[row.PurchaseLineId], row.QuantityBase));
        }
        catch (InsufficientStockException) { throw new ApplicationErrorException(TransferErrors.InsufficientStock); }
        await store.SaveAsync(tenantId, reservations, token).ConfigureAwait(false);
        if (dispatchNow)
        {
            foreach (var transferId in reservations.Select(row => row.TransferId).Distinct().Order())
            {
                await approve.HandleAsync(new(tenantId, transferId), token).ConfigureAwait(false);
                await dispatch.HandleAsync(new(tenantId, transferId, []), token).ConfigureAwait(false);
            }
        }
    }
}
