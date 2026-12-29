using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Cash.DispatchCashTransfer;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.SharedKernel;

namespace MediPOS.Application.Modules.Cash;

public sealed record CashTransferRequestDetails(Guid Id, Guid SourceBranchId, Guid DestinationBranchId, decimal Amount,
    DateTimeOffset RequestedAt, Guid RequestedBy, string Status, DateTimeOffset? DecidedAt, Guid? DecidedBy,
    string? RejectionReason, Guid? TransferId);
public sealed record CashTransferDirectoryRow(Guid Id, Guid SourceBranchId, Guid DestinationBranchId, decimal Amount,
    DateTimeOffset Date, string Status, string SourceBranchName, string DestinationBranchName, Guid? RequestId,
    Guid? TransferId, bool HasDifference, Guid? DispatchedBy);
public sealed record CashTransferDirectory(IReadOnlyList<CashTransferDirectoryRow> Items, bool HasMore, bool RequestsAvailable);

public interface ICashTransferRequests
{
    Task<bool> AvailableAsync(CancellationToken token);
    Task CreateAsync(Guid tenant, CashTransferRequestDetails request, CancellationToken token);
    Task<CashTransferRequestDetails?> FindAsync(Guid tenant, Guid id, bool byTransfer, CancellationToken token);
    Task<CashTransferRequestDetails?> DecideAsync(Guid tenant, Guid source, Guid id, bool approved, string? reason,
        Guid actor, DateTimeOffset now, CancellationToken token);
    Task<CashTransferRequestDetails?> LockApprovedAsync(Guid tenant, Guid source, Guid id, CancellationToken token);
    Task LinkAsync(Guid tenant, Guid id, Guid transferId, CancellationToken token);
    Task<IReadOnlyList<CashTransferDirectoryRow>> HistoryAsync(Guid tenant, Guid? branch, string filter, int offset, int limit,
        CancellationToken token);
}

public sealed class CashTransferRequestsHandler(ResolveAccessContextHandler resolver, ICashTransferRequests store,
    DispatchCashTransferHandler dispatch, TimeProvider clock)
{
    public const string ReceiptKind = "cash-transfer-request";
    private static readonly ApplicationError Unavailable = new("cash_request.unavailable", ErrorCategory.Conflict, "Cash requests require the approved schema.");
    private static readonly ApplicationError InvalidState = new("cash_request.invalid_state", ErrorCategory.Conflict, "The request no longer permits this action.");

    private Task<AccessContext> Access(Guid tenant, Guid? branch, CancellationToken token) =>
        CashTransferAccess.ResolveAsync(resolver, tenant, branch, clock.GetUtcNow(), CashTransferErrors.ForbiddenRead, token);

    private async Task EnsureAvailable(CancellationToken token)
    {
        if (!await store.AvailableAsync(token).ConfigureAwait(false)) throw new ApplicationErrorException(Unavailable);
    }

    public async Task<CashTransferRequestDetails> CreateAsync(Guid tenant, Guid destination, Guid source, decimal amount, CancellationToken token)
    {
        if (source == Guid.Empty || source == destination) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        if (!CashTransfer.IsValidAmount(amount) || !ExactMoney.IsCentAmount(amount))
            throw new ApplicationErrorException(CashTransferErrors.InvalidAmount);
        var access = await Access(tenant, destination, token).ConfigureAwait(false);
        await EnsureAvailable(token).ConfigureAwait(false);
        var request = new CashTransferRequestDetails(Guid.NewGuid(), source, destination, amount, clock.GetUtcNow(),
            access.UserId, "requested", null, null, null, null);
        await store.CreateAsync(tenant, request, token).ConfigureAwait(false);
        return request;
    }

    public async Task<CashTransferRequestDetails?> ReadAsync(Guid tenant, Guid id, bool byTransfer, CancellationToken token)
    {
        await Access(tenant, null, token).ConfigureAwait(false);
        if (byTransfer && !await store.AvailableAsync(token).ConfigureAwait(false)) return null;
        await EnsureAvailable(token).ConfigureAwait(false);
        var request = await store.FindAsync(tenant, id, byTransfer, token).ConfigureAwait(false);
        if (request is null)
        {
            if (byTransfer) return null;
            throw new ApplicationErrorException(CashTransferErrors.NotFound);
        }
        var source = await resolver.HandleAsync(tenant, request.SourceBranchId, clock.GetUtcNow(), token).ConfigureAwait(false);
        if (source.IsAllowed && source.Context?.Role is TenantRole.Owner or TenantRole.Cashier) return request;
        await Access(tenant, request.DestinationBranchId, token).ConfigureAwait(false);
        return request;
    }

    public async Task<CashTransferRequestDetails> DecideAsync(Guid tenant, Guid source, Guid id, bool approved, string? reason, CancellationToken token)
    {
        reason = reason?.Trim();
        if (approved ? reason is not null : string.IsNullOrWhiteSpace(reason) || reason.Length > 512)
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var access = await Access(tenant, source, token).ConfigureAwait(false);
        await EnsureAvailable(token).ConfigureAwait(false);
        return await store.DecideAsync(tenant, source, id, approved, reason, access.UserId, clock.GetUtcNow(), token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(InvalidState);
    }

    public async Task<CashTransferDetails> DispatchAsync(Guid tenant, Guid source, Guid id, Guid cashSession, CancellationToken token)
    {
        await Access(tenant, source, token).ConfigureAwait(false);
        await EnsureAvailable(token).ConfigureAwait(false);
        var request = await store.LockApprovedAsync(tenant, source, id, token).ConfigureAwait(false)
            ?? throw new ApplicationErrorException(InvalidState);
        var result = await dispatch.HandleAsync(new(tenant, source, cashSession, request.DestinationBranchId, request.Amount), token).ConfigureAwait(false);
        await store.LinkAsync(tenant, id, result.Id, token).ConfigureAwait(false);
        return result;
    }

    public async Task<CashTransferDirectory> HistoryAsync(Guid tenant, Guid? branch, string? filter, int offset, int limit, CancellationToken token)
    {
        if (offset is < 0 or > 10000 || limit is < 1 or > 100 || filter is not
            (null or "requested" or "approved" or "rejected" or "in_transit" or "received" or "differences" or "incoming" or "pending" or "completed"))
            throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        var access = await Access(tenant, branch, token).ConfigureAwait(false);
        if (branch is null && access.Role != TenantRole.Owner) throw new ApplicationErrorException(CashTransferErrors.ForbiddenRead);
        var available = await store.AvailableAsync(token).ConfigureAwait(false);
        if (!available) return new([], false, false);
        var rows = await store.HistoryAsync(tenant, branch, filter ?? "", offset, limit + 1, token).ConfigureAwait(false);
        var verified = await Access(tenant, branch, token).ConfigureAwait(false);
        if (verified.MembershipId != access.MembershipId || branch is null && verified.Role != TenantRole.Owner)
            throw new ApplicationErrorException(CashTransferErrors.ForbiddenRead);
        return new(rows.Take(limit).ToArray(), rows.Count > limit, true);
    }
}
