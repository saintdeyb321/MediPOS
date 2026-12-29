using MediPOS.Application.Errors;
using MediPOS.Application.Modules.IdentityAccess.OperationalAccess;
using MediPOS.Domain.Modules.Cash;
using MediPOS.Domain.Modules.IdentityAccess;

namespace MediPOS.Application.Modules.Cash.GetCashTransfer;

public sealed record CashTransferHistoryRow(CashTransferDetails Transfer, string SourceBranchName, string DestinationBranchName);
public sealed record CashTransferHistory(IReadOnlyList<CashTransferHistoryRow> Items, bool HasMore);
public sealed record CashTransferHistoryEntry(CashTransfer Transfer, string SourceBranchName, string DestinationBranchName);

public interface ICashTransferHistoryReader
{
    Task<IReadOnlyList<CashTransferHistoryEntry>> HistoryAsync(Guid tenantId, Guid? branchId, CashTransferStatus? status,
        int offset, int limit, CancellationToken token, bool differences = false, bool incoming = false);
}

public sealed class GetCashTransferHistoryHandler(ResolveAccessContextHandler resolver, ICashTransferHistoryReader reader, TimeProvider clock)
{
    public async Task<CashTransferHistory> HandleAsync(Guid tenantId, Guid? branchId, string? status, int offset, int limit, CancellationToken token)
    {
        if (offset is < 0 or > 10000 || limit is < 1 or > 100) throw new ApplicationErrorException(ApplicationErrors.InvalidRequest);
        CashTransferStatus? selected = status switch
        {
            null or "differences" => null,
            "in_transit" or "incoming" or "pending" => CashTransferStatus.InTransit,
            "received" or "completed" => CashTransferStatus.Received,
            _ => throw new ApplicationErrorException(ApplicationErrors.InvalidRequest)
        };
        var access = await CashTransferAccess.ResolveAsync(resolver, tenantId, branchId, clock.GetUtcNow(), CashTransferErrors.ForbiddenRead, token).ConfigureAwait(false);
        if (branchId is null && access.Role != TenantRole.Owner) throw new ApplicationErrorException(CashTransferErrors.ForbiddenRead);
        var rows = await reader.HistoryAsync(tenantId, branchId, selected, offset, limit + 1, token, status == "differences", status == "incoming").ConfigureAwait(false);
        if (rows.Count > limit + 1 || rows.Any(row => row.Transfer.TenantId != tenantId ||
            branchId.HasValue && row.Transfer.SourceBranchId != branchId && row.Transfer.DestinationBranchId != branchId ||
            selected.HasValue && row.Transfer.Status != selected ||
            status == "differences" && row.Transfer.DiscrepancyCount is null ||
            status == "incoming" && branchId.HasValue && row.Transfer.DestinationBranchId != branchId))
            throw new ApplicationErrorException(CashTransferErrors.CorruptedHistory);
        foreach (var row in rows) CashTransferAccess.Validate(row.Transfer);
        var verified = await CashTransferAccess.ResolveAsync(resolver, tenantId, branchId, clock.GetUtcNow(), CashTransferErrors.ForbiddenRead, token).ConfigureAwait(false);
        if (verified.UserId != access.UserId || verified.MembershipId != access.MembershipId ||
            branchId is null && verified.Role != TenantRole.Owner) throw new ApplicationErrorException(CashTransferErrors.ForbiddenRead);
        return new(Array.AsReadOnly(rows.Take(limit).Select(row => new CashTransferHistoryRow(
            CashTransferDetails.From(row.Transfer), row.SourceBranchName, row.DestinationBranchName)).ToArray()), rows.Count > limit);
    }
}
