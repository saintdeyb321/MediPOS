using System.Data;
using MediPOS.Application.Errors;
using MediPOS.Application.Modules.Transfers;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Transfers;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Transfers.Persistence;

internal sealed class TransferRequestStore(MediPosDbContext context) : ITransferRequestStore
{
    public async Task<TransferRequestData> LoadAsync(Guid tenantId, Guid sourceBranchId, Guid destinationBranchId,
        IReadOnlyList<Guid> productIds, IReadOnlyList<Guid> unitIds, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        var branches = await context.Branches.AsNoTracking().Where(b => b.TenantId == tenantId && b.IsActive && (b.Id == sourceBranchId || b.Id == destinationBranchId))
            .ToDictionaryAsync(b => b.Id, b => b, cancellationToken).ConfigureAwait(false);
        if (branches.Count == 2 && branches[sourceBranchId].LegalEntityId != branches[destinationBranchId].LegalEntityId)
            throw new ApplicationErrorException(TransferErrors.FiscalIdentityMismatch);
        var products = await context.BusinessProducts.AsNoTracking().Where(p => p.TenantId == tenantId && productIds.Contains(p.Id))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        var units = await context.ProductUnits.AsNoTracking().Where(u => u.TenantId == tenantId && unitIds.Contains(u.Id) && productIds.Contains(u.BusinessProductId))
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);
        return new(branches.Count == 2, products, units, branches.GetValueOrDefault(sourceBranchId)?.Name ?? "", branches.GetValueOrDefault(destinationBranchId)?.Name ?? "");
    }
    public async Task CreateAsync(Transfer transfer, TransferEvent requested, AuditLog audit, CancellationToken cancellationToken)
    {
        context.SelectTenant(transfer.TenantId);
        var ownsTransaction = context.Database.CurrentTransaction is null;
        if (!ownsTransaction && !context.RecoverableWriteActive) throw new InvalidOperationException("Unexpected ambient transaction.");
        // Keyed requests join the coordinator's transaction, which commits the receipt with these rows.
        await using var transaction = ownsTransaction ? await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
        try
        {
            await LockBranchesAsync(context, transfer.TenantId, transfer.SourceBranchId, transfer.DestinationBranchId, cancellationToken).ConfigureAwait(false);
            context.Transfers.Add(transfer); context.TransferEvents.Add(requested);
            context.AddAudit(audit, transfer.TenantId, AuditAction.TransferRequested, transfer.Id);
            await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch { context.ChangeTracker.Clear(); throw; }
    }

    internal static async Task LockBranchesAsync(MediPosDbContext context, Guid tenant, Guid source, Guid destination, CancellationToken token)
    {
        var branches = await context.Branches.FromSql($"""
            SELECT * FROM branches WHERE tenant_id = {tenant} AND id IN ({source}, {destination})
            ORDER BY id FOR SHARE
            """).AsNoTracking().ToArrayAsync(token).ConfigureAwait(false);
        if (branches.Length != 2 || branches.Any(branch => !branch.IsActive)) throw new ApplicationErrorException(TransferErrors.InvalidLines);
        if (branches[0].LegalEntityId != branches[1].LegalEntityId) throw new ApplicationErrorException(TransferErrors.FiscalIdentityMismatch);
    }
}
internal sealed class TransferReader(MediPosDbContext context) : ITransferReader
{
    public async Task<TransferSnapshot?> FindAsync(Guid tenantId, Guid transferId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        // Fixed query count and bounded children; read-only snapshot prevents mixing concurrent transitions.
        if (context.Database.CurrentTransaction is not null && !context.RecoverableWriteActive)
            throw new InvalidOperationException("Unexpected ambient transfer read.");
        await using var transaction = context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false) : null;
        var transfer = await context.Transfers.AsNoTracking().Include(t => t.Lines.OrderBy(l => l.Id).Take(Transfer.MaximumLines + 1)).AsSingleQuery()
            .SingleOrDefaultAsync(t => t.TenantId == tenantId && t.Id == transferId, cancellationToken).ConfigureAwait(false);
        var snapshot = transfer is null ? null : await LoadChildrenAsync(context, transfer, trackedAllocations: false, cancellationToken).ConfigureAwait(false);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return snapshot;
    }
    internal static async Task<TransferSnapshot> LoadChildrenAsync(MediPosDbContext context, Transfer transfer, bool trackedAllocations, CancellationToken token)
    {
        var events = await context.TransferEvents.AsNoTracking().Where(e => e.TenantId == transfer.TenantId && e.TransferId == transfer.Id)
            .OrderBy(e => e.Id).Take(6).ToArrayAsync(token).ConfigureAwait(false);
        var query = context.TransferLotAllocations.Where(a => a.TenantId == transfer.TenantId && a.TransferId == transfer.Id);
        var allocations = await (trackedAllocations ? query : query.AsNoTracking()).OrderBy(a => a.Id).Take(Transfer.MaximumAllocations + 1).ToArrayAsync(token).ConfigureAwait(false);
        var names = await context.Branches.AsNoTracking().Where(b => b.TenantId == transfer.TenantId && (b.Id == transfer.SourceBranchId || b.Id == transfer.DestinationBranchId))
            .ToDictionaryAsync(b => b.Id, b => b.Name, token).ConfigureAwait(false);
        var reservations = transfer.Status is TransferStatus.Requested or TransferStatus.Approved
            ? await context.PurchaseTransferReservations.AsNoTracking().Where(row => row.TenantId == transfer.TenantId && row.TransferId == transfer.Id)
                .OrderBy(row => row.Id).Take(Transfer.MaximumAllocations + 1)
                .Select(row => new TransferDispatchSelection(row.TransferLineId, row.InventoryLotId, row.QuantityBase)).ToArrayAsync(token).ConfigureAwait(false)
            : [];
        var origins = allocations.Where(row => row.SourceIntakeLineId.HasValue).Select(row => row.SourceIntakeLineId!.Value).Distinct().ToArray();
        var expirations = transfer.Status == TransferStatus.InTransit && origins.Length > 0
            ? await context.StockIntakeLines.AsNoTracking().Where(row => row.TenantId == transfer.TenantId && origins.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, row => row.ExpirationRevision == 0 ? row.Expiration : row.RevisedExpiration, token).ConfigureAwait(false)
            : new Dictionary<Guid, DateOnly?>();
        return new(transfer, events, allocations, names.GetValueOrDefault(transfer.SourceBranchId, ""), names.GetValueOrDefault(transfer.DestinationBranchId, ""), reservations)
        { EffectiveExpirations = expirations };
    }
}
