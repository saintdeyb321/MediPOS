using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.Cash.ReceiveCashTransfer;

public sealed record ReceiveCashTransferCommand(Guid TenantId, Guid CashTransferId, Guid DestinationCashSessionId,
    decimal? CountedAmount = null, string? Resolution = null, string? OwnerExceptionReason = null);
public sealed class ReceiveCashTransferHandler(ResolveAccessContextHandler resolver, ICashTransferTransaction transactions, TimeProvider clock)
{
    public async Task<CashTransferDetails> HandleAsync(ReceiveCashTransferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.CashTransferId == Guid.Empty || command.DestinationCashSessionId == Guid.Empty) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        await CashTransferAccess.ResolveAsync(resolver, command.TenantId, null, clock.GetUtcNow(), CashTransferErrors.ForbiddenReceipt, cancellationToken).ConfigureAwait(false);
        await using var scope = await transactions.BeginReceiveAsync(command.TenantId, command.CashTransferId, cancellationToken).ConfigureAwait(false);
        var transfer = scope.Transfer;
        if (transfer.TenantId != command.TenantId || transfer.Id != command.CashTransferId) throw new ApplicationErrorException(CashTransferErrors.NotFound);
        CashTransferAccess.Validate(transfer);
        await CashTransferAccess.ResolveAsync(resolver, command.TenantId, transfer.DestinationBranchId, clock.GetUtcNow(), CashTransferErrors.ForbiddenReceipt, cancellationToken).ConfigureAwait(false);
        if (transfer.Status == MediPOS.Domain.Modules.Cash.CashTransferStatus.Received) throw new ApplicationErrorException(CashTransferErrors.AlreadyReceived);
        if (transfer.SourceCashSessionId == command.DestinationCashSessionId) throw new ApplicationErrorException(CashTransferErrors.SameSession);
        var destination = await scope.LockDestinationAsync(command.DestinationCashSessionId, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var access = await CashTransferAccess.ResolveAsync(resolver, command.TenantId, transfer.DestinationBranchId, now, CashTransferErrors.ForbiddenReceipt, cancellationToken).ConfigureAwait(false);
        CashTransferAccess.Session(destination, access, transfer.DestinationBranchId, receipt: true);
        var ownerExceptionReason = TransferReceiptSeparation.Require(access, transfer.DispatchedByActorId, command.OwnerExceptionReason);
        var counted = command.CountedAmount ?? throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        if (!CashSession.IsValidOpeningAmount(counted) || counted != transfer.Amount && decimal.Round(counted, 2) != counted)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var resolution = command.Resolution?.Trim();
        if (transfer.DiscrepancyCount.HasValue)
        {
            if (resolution is null && transfer.DiscrepancyCount == counted) return CashTransferDetails.From(transfer);
            if (access.Role != TenantRole.Owner || string.IsNullOrWhiteSpace(resolution) || resolution.Length > 512 || counted > transfer.Amount)
                throw new ApplicationErrorException(new("cash_transfer.discrepancy_pending", ErrorCategory.Conflict,
                    "The owner must resolve the discrepancy using an actual count up to the dispatched amount."));
        }
        else if (resolution is not null) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        else if (counted != transfer.Amount)
        {
            transfer.RecordDiscrepancy(destination, counted, access.UserId, now);
            await scope.CompleteAsync(CashTransferAccess.DiscrepancyAudit(transfer, ownerExceptionReason), cancellationToken).ConfigureAwait(false);
            return CashTransferDetails.From(transfer);
        }
        try { transfer.Receive(destination, access.UserId, now, resolution is null ? null : counted); }
        catch (ArgumentException) { throw new ApplicationErrorException(CashTransferErrors.CorruptedHistory); }
        await scope.CompleteAsync(CashTransferAccess.Audit(transfer, receipt: true, resolution, ownerExceptionReason), cancellationToken).ConfigureAwait(false);
        return CashTransferDetails.From(transfer);
    }
}
