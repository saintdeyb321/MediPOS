using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.Cash;
using MediPOS.SharedKernel;

namespace MediPOS.Application.Modules.Cash.DispatchCashTransfer;

public sealed record DispatchCashTransferCommand(Guid TenantId, Guid SourceBranchId, Guid SourceCashSessionId, Guid DestinationBranchId, decimal Amount);
public sealed record TransferCashBalance(decimal ExpectedCash);

public sealed class GetTransferCashBalanceHandler(ResolveAccessContextHandler resolver, ICashSessionReconciliationReader reader, TimeProvider clock)
{
    public async Task<TransferCashBalance> HandleAsync(Guid tenant, Guid branch, Guid session, CancellationToken token)
    {
        var access = await CashTransferAccess.ResolveAsync(resolver, tenant, branch, clock.GetUtcNow(), CashTransferErrors.ForbiddenSource, token).ConfigureAwait(false);
        var snapshot = await reader.FindAsync(tenant, branch, session, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(CashTransferErrors.NotFound);
        CashTransferAccess.Session(snapshot.Session, access, branch, receipt: false);
        var ledger = await reader.ReadLedgerAsync(snapshot.Session, token).ConfigureAwait(false);
        var verified = await CashTransferAccess.ResolveAsync(resolver, tenant, branch, clock.GetUtcNow(), CashTransferErrors.ForbiddenSource, token).ConfigureAwait(false);
        if (verified.UserId != access.UserId || verified.MembershipId != access.MembershipId)
            throw new ApplicationErrorException(CashTransferErrors.ForbiddenSource);
        CashTransferAccess.Session(snapshot.Session, verified, branch, receipt: false);
        return new(CashTransferAccess.Expected(snapshot.Session, ledger));
    }
}
public sealed class DispatchCashTransferHandler(ResolveAccessContextHandler resolver, ICashTransferTransaction transactions, TimeProvider clock)
{
    public const string ReceiptKind = "cash-transfer-dispatch";

    public async Task<CashTransferDetails> HandleAsync(DispatchCashTransferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.SourceCashSessionId == Guid.Empty || command.DestinationBranchId == Guid.Empty)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        if (!CashTransfer.IsValidAmount(command.Amount) || !ExactMoney.IsCentAmount(command.Amount))
            throw new ApplicationErrorException(CashTransferErrors.InvalidAmount);
        var access = await CashTransferAccess.ResolveAsync(resolver, command.TenantId, command.SourceBranchId, clock.GetUtcNow(), CashTransferErrors.ForbiddenSource, cancellationToken).ConfigureAwait(false);
        await using var scope = await transactions.BeginDispatchAsync(access.TenantId, command.SourceBranchId, command.SourceCashSessionId, command.DestinationBranchId, cancellationToken).ConfigureAwait(false);
        access = await CashTransferAccess.ResolveAsync(resolver, command.TenantId, command.SourceBranchId, clock.GetUtcNow(), CashTransferErrors.ForbiddenSource, cancellationToken).ConfigureAwait(false);
        CashTransferAccess.Session(scope.Session, access, command.SourceBranchId, receipt: false);
        var expected = CashTransferAccess.Expected(scope.Session, await scope.ReadLedgerAsync(cancellationToken).ConfigureAwait(false));
        var now = clock.GetUtcNow();
        access = await CashTransferAccess.ResolveAsync(resolver, command.TenantId, command.SourceBranchId, now, CashTransferErrors.ForbiddenSource, cancellationToken).ConfigureAwait(false);
        CashTransferAccess.Session(scope.Session, access, command.SourceBranchId, receipt: false);
        CashTransfer transfer;
        try { transfer = CashTransfer.Dispatch(scope.Session, command.DestinationBranchId, command.Amount, expected, access.UserId, now); }
        catch (InsufficientCashException) { throw new ApplicationErrorException(CashTransferErrors.InsufficientCash); }
        catch (ArgumentException) { throw new ApplicationErrorException(CashTransferErrors.CorruptedHistory); }
        await scope.CompleteAsync(transfer, CashTransferAccess.Audit(transfer, receipt: false), cancellationToken).ConfigureAwait(false);
        return CashTransferDetails.From(transfer);
    }
}
