using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Cash;
using MediPOS.Application.Modules.Cash.DispatchCashTransfer;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Cash.Persistence;

internal sealed class CashTransferRequestsStore(MediPosDbContext db) : ICashTransferRequests
{
    public Task<bool> AvailableAsync(CancellationToken token) =>
        db.Database.SqlQueryRaw<bool>("""SELECT to_regclass('public.cash_transfer_requests') IS NOT NULL AS "Value" """).SingleAsync(token);

    public async Task CreateAsync(Guid tenant, CashTransferRequestDetails request, CancellationToken token)
    {
        db.SelectTenant(tenant);
        RequireTransaction(CashTransferRequestsHandler.ReceiptKind);
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public.cash_transfer_requests (id,tenant_id,source_branch_id,destination_branch_id,amount,requested_at,requested_by)
            SELECT {request.Id},{tenant},source.id,destination.id,{request.Amount},{request.RequestedAt},{request.RequestedBy}
            FROM public.branches source JOIN public.branches destination
              ON destination.tenant_id=source.tenant_id AND destination.legal_entity_id=source.legal_entity_id
            WHERE source.tenant_id={tenant} AND source.id={request.SourceBranchId} AND destination.id={request.DestinationBranchId}
              AND source.is_active AND destination.is_active
            """, token).ConfigureAwait(false);
        if (count != 1) throw new ApplicationErrorException(CashTransferErrors.NotFound);
    }

    public Task<CashTransferRequestDetails?> FindAsync(Guid tenant, Guid id, bool byTransfer, CancellationToken token)
    {
        db.SelectTenant(tenant);
        return Rows(tenant).SingleOrDefaultAsync(row => byTransfer ? row.TransferId == id : row.Id == id, token);
    }

    public async Task<CashTransferRequestDetails?> DecideAsync(Guid tenant, Guid source, Guid id, bool approved, string? reason,
        Guid actor, DateTimeOffset now, CancellationToken token)
    {
        db.SelectTenant(tenant);
        var status = approved ? "approved" : "rejected";
        var rows = await db.Database.SqlQuery<CashTransferRequestDetails>($"""
            UPDATE public.cash_transfer_requests
            SET status={status}, decided_at={now}, decided_by={actor}, rejection_reason={reason}
            WHERE tenant_id={tenant} AND id={id} AND source_branch_id={source} AND status='requested'
            RETURNING id AS "Id", source_branch_id AS "SourceBranchId", destination_branch_id AS "DestinationBranchId",
                amount AS "Amount", requested_at AS "RequestedAt", requested_by AS "RequestedBy", status AS "Status",
                decided_at AS "DecidedAt", decided_by AS "DecidedBy", rejection_reason AS "RejectionReason", transfer_id AS "TransferId"
            """).ToListAsync(token).ConfigureAwait(false);
        if (rows.Count != 0) return rows.Single();
        return await Rows(tenant).SingleOrDefaultAsync(row => row.Id == id && row.SourceBranchId == source &&
            row.Status == status && row.DecidedBy == actor && row.RejectionReason == reason, token).ConfigureAwait(false);
    }

    public async Task<CashTransferRequestDetails?> LockApprovedAsync(Guid tenant, Guid source, Guid id, CancellationToken token)
    {
        db.SelectTenant(tenant);
        RequireTransaction(DispatchCashTransferHandler.ReceiptKind);
        var rows = await db.Database.SqlQuery<CashTransferRequestDetails>($"""
            SELECT id AS "Id", source_branch_id AS "SourceBranchId", destination_branch_id AS "DestinationBranchId",
                amount AS "Amount", requested_at AS "RequestedAt", requested_by AS "RequestedBy", status AS "Status",
                decided_at AS "DecidedAt", decided_by AS "DecidedBy", rejection_reason AS "RejectionReason", transfer_id AS "TransferId"
            FROM public.cash_transfer_requests WHERE tenant_id={tenant} AND id={id} AND source_branch_id={source}
                AND status='approved' AND transfer_id IS NULL FOR UPDATE
            """).ToListAsync(token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    }

    public async Task LinkAsync(Guid tenant, Guid id, Guid transferId, CancellationToken token)
    {
        RequireTransaction(DispatchCashTransferHandler.ReceiptKind);
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE public.cash_transfer_requests SET transfer_id={transferId}
            WHERE tenant_id={tenant} AND id={id} AND status='approved' AND transfer_id IS NULL
            """, token).ConfigureAwait(false);
        if (count != 1) throw new ApplicationErrorException(CashTransferErrors.Concurrent);
    }

    public async Task<IReadOnlyList<CashTransferDirectoryRow>> HistoryAsync(Guid tenant, Guid? branch, string filter, int offset, int limit,
        CancellationToken token)
    {
        db.SelectTenant(tenant);
        return await db.Database.SqlQuery<CashTransferDirectoryRow>($"""
            WITH directory AS (
                SELECT id, source_branch_id, destination_branch_id, amount, dispatched_at AS occurred_at,
                    status, NULL::uuid AS request_id, id AS transfer_id, discrepancy_count IS NOT NULL AS difference, dispatched_by_actor_id
                FROM public.cash_transfers t WHERE tenant_id={tenant} AND NOT EXISTS (
                    SELECT 1 FROM public.cash_transfer_requests r WHERE r.tenant_id=t.tenant_id AND r.transfer_id=t.id)
                UNION ALL
                SELECT r.id, r.source_branch_id, r.destination_branch_id, r.amount, coalesce(t.dispatched_at,r.requested_at),
                    coalesce(t.status,r.status), r.id, t.id, t.discrepancy_count IS NOT NULL, t.dispatched_by_actor_id
                FROM public.cash_transfer_requests r LEFT JOIN public.cash_transfers t
                    ON t.tenant_id=r.tenant_id AND t.id=r.transfer_id
                WHERE r.tenant_id={tenant}
            )
            SELECT d.id AS "Id", d.source_branch_id AS "SourceBranchId", d.destination_branch_id AS "DestinationBranchId",
                d.amount AS "Amount", d.occurred_at AS "Date", d.status AS "Status",
                coalesce(s.name,'Sucursal histórica') AS "SourceBranchName", coalesce(b.name,'Sucursal histórica') AS "DestinationBranchName",
                d.request_id AS "RequestId", d.transfer_id AS "TransferId", d.difference AS "HasDifference", d.dispatched_by_actor_id AS "DispatchedBy"
            FROM directory d
            LEFT JOIN public.branches s ON s.tenant_id={tenant} AND s.id=d.source_branch_id
            LEFT JOIN public.branches b ON b.tenant_id={tenant} AND b.id=d.destination_branch_id
            WHERE ({branch}::uuid IS NULL OR d.destination_branch_id={branch} OR ({filter}<>'incoming' AND d.source_branch_id={branch}))
                AND ({filter}='' OR d.status={filter} OR ({filter}='incoming' AND d.status='in_transit')
                    OR ({filter}='differences' AND d.difference)
                    OR ({filter}='pending' AND d.status IN ('requested','approved','in_transit'))
                    OR ({filter}='completed' AND d.status IN ('rejected','received')))
            ORDER BY d.occurred_at DESC, d.id DESC OFFSET {offset} LIMIT {limit}
            """).ToListAsync(token).ConfigureAwait(false);
    }

    private IQueryable<CashTransferRequestDetails> Rows(Guid tenant) => db.Database.SqlQuery<CashTransferRequestDetails>($"""
        SELECT id AS "Id", source_branch_id AS "SourceBranchId", destination_branch_id AS "DestinationBranchId",
            amount AS "Amount", requested_at AS "RequestedAt", requested_by AS "RequestedBy", status AS "Status",
            decided_at AS "DecidedAt", decided_by AS "DecidedBy", rejection_reason AS "RejectionReason", transfer_id AS "TransferId"
        FROM public.cash_transfer_requests WHERE tenant_id={tenant}
        """);

    private void RequireTransaction(string kind)
    {
        if (db.Database.CurrentTransaction is null || db.RecoverableWriteKind != kind)
            throw new InvalidOperationException("Cash request changes require the original intention transaction.");
    }
}
