using MediPOS.Application.Modules.Purchasing;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence;

internal sealed class PurchasingStore(MediPosDbContext context) : IPurchasingStore, IPurchasePaymentStore
{
    public Task<bool> HasSupplierInvoiceAsync(Guid tenantId, Guid purchaseId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return context.SupplierUblImports.AnyAsync(row => row.TenantId == tenantId && row.RelatedPurchaseId == purchaseId, token);
    }
    public async Task<Supplier?> FindSupplierAsync(Guid tenantId, Guid supplierId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return await context.Suppliers.AsNoTracking().SingleOrDefaultAsync(value => value.Id == supplierId, cancellationToken).ConfigureAwait(false);
    }
    public async Task<IReadOnlyList<Supplier>> FindSuppliersByRucAsync(Guid tenantId, string ruc, CancellationToken cancellationToken)
    {
        RequireTransaction(tenantId);
        return await context.Suppliers.AsNoTracking().Where(value => value.TenantId == tenantId && value.Ruc == ruc)
            .OrderBy(value => value.Id).Take(2).ToArrayAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task AddSupplierAsync(Supplier supplier, CancellationToken cancellationToken)
    {
        RequireTransaction(supplier.TenantId);
        context.Suppliers.Add(supplier);
        await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
    }
    public Task<Supplier?> ReadSupplierForMaintenanceAsync(Guid tenantId, Guid supplierId, CancellationToken token)
    {
        RequireTransaction(tenantId);
        return context.Suppliers.SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == supplierId, token);
    }
    public async Task<bool> HasSupplierDocumentHistoryAsync(Supplier supplier, CancellationToken token)
    {
        RequireTransaction(supplier.TenantId);
        return await context.Purchases.AnyAsync(row => row.TenantId == supplier.TenantId && row.SupplierId == supplier.Id && row.DocumentType != null, token)
            || await context.SupplierUblImports.AnyAsync(row => row.TenantId == supplier.TenantId &&
                (row.SupplierId == supplier.Id || supplier.Ruc != null && row.SupplierRuc == supplier.Ruc), token);
    }
    public Task SaveSupplierAsync(Supplier supplier, AuditLog audit, CancellationToken token)
    {
        RequireTransaction(supplier.TenantId);
        context.AddAudit(audit, supplier.TenantId, AuditAction.SupplierMaintained, supplier.Id);
        return context.SaveAuditedChangesAsync(token);
    }
    public async Task AddPurchaseAsync(Purchase purchase, CancellationToken cancellationToken)
    {
        RequireTransaction(purchase.TenantId);
        context.Purchases.Add(purchase);
        await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
    }
    public async Task<bool> DocumentExistsAsync(Purchase purchase, CancellationToken cancellationToken)
    {
        RequireTransaction(purchase.TenantId);
        if (purchase.DocumentType is null) return false;
        return await context.Purchases.AnyAsync(row => row.TenantId == purchase.TenantId && row.Id != purchase.Id &&
                row.DocumentType == purchase.DocumentType && row.SupplierRucSnapshot == purchase.SupplierRucSnapshot &&
                row.BuyerRucSnapshot == purchase.BuyerRucSnapshot && row.DocumentSeries == purchase.DocumentSeries &&
                row.DocumentNumber == purchase.DocumentNumber, cancellationToken).ConfigureAwait(false)
            || await context.SupplierUblImports.AnyAsync(row => row.TenantId == purchase.TenantId && row.RelatedPurchaseId != null &&
                row.SupplierRuc == purchase.SupplierRucSnapshot && row.BuyerRuc == purchase.BuyerRucSnapshot &&
                row.DocumentType == purchase.DocumentType && row.Series == purchase.DocumentSeries && row.Correlative == purchase.DocumentNumber,
                cancellationToken).ConfigureAwait(false);
    }
    public Task<Guid?> FindPurchaseBranchAsync(Guid tenantId, Guid purchaseId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return context.Purchases.AsNoTracking().Where(value => value.TenantId == tenantId && value.Id == purchaseId)
            .Select(value => (Guid?)value.BranchId).SingleOrDefaultAsync(cancellationToken);
    }
    public Task<Purchase?> LockPurchaseAsync(Guid tenantId, Guid purchaseId, CancellationToken cancellationToken) =>
        LockAsync(tenantId, purchaseId, null, cancellationToken);
    public Task<Purchase?> LockPurchaseAsync(Guid tenantId, Guid purchaseId, Guid branchId, CancellationToken cancellationToken) =>
        LockAsync(tenantId, purchaseId, branchId, cancellationToken);
    private async Task<Purchase?> LockAsync(Guid tenantId, Guid purchaseId, Guid? branchId, CancellationToken cancellationToken)
    {
        RequireTransaction(tenantId);
        // Never let the identity map replace the freshly locked database state.
        var query = branchId.HasValue ? context.Purchases.FromSqlInterpolated(
            $"SELECT p.* FROM purchases AS p WHERE p.tenant_id = {tenantId} AND p.id = {purchaseId} AND p.branch_id = {branchId.Value} FOR UPDATE") : context.Purchases.FromSqlInterpolated(
            $"SELECT p.* FROM purchases AS p WHERE p.tenant_id = {tenantId} AND p.id = {purchaseId} FOR UPDATE");
        var purchase = await query
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (purchase is null) return null;
        foreach (var entry in context.ChangeTracker.Entries<Purchase>().Where(value => value.Entity.Id == purchaseId).ToArray())
            entry.State = EntityState.Detached;
        context.Purchases.Attach(purchase);
        return purchase;
    }
    public async Task<IReadOnlyList<PurchaseLine>> FindLinesAsync(Guid tenantId, Guid purchaseId, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return await context.PurchaseLines.AsNoTracking().Where(value => value.PurchaseId == purchaseId)
            .OrderBy(value => value.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
    public async Task ReplaceLinesAsync(Purchase purchase, IReadOnlyList<PurchaseLine> lines, CancellationToken cancellationToken)
    {
        RequireTransaction(purchase.TenantId);
        purchase.EnsureDraft();
        if (lines.Any(value => value.TenantId != purchase.TenantId || value.PurchaseId != purchase.Id))
            throw new InvalidOperationException("Lines must belong to the locked purchase.");
        await context.PurchaseLines.Where(value => value.PurchaseId == purchase.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.PurchaseLines.AddRange(lines);
        await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var line in lines) context.Entry(line).State = EntityState.Detached;
    }
    public async Task SaveConfirmationAsync(Purchase purchase, AuditLog audit, CancellationToken cancellationToken)
    {
        RequireTransaction(purchase.TenantId);
        if (purchase.Status != PurchaseStatus.Confirmed || context.Entry(purchase).State == EntityState.Detached)
            throw new InvalidOperationException("Confirmation requires the locked purchase.");
        context.AddAudit(audit, purchase.TenantId, AuditAction.PurchaseConfirmed, purchase.Id);
        await context.SaveAuditedChangesAsync(cancellationToken).ConfigureAwait(false);
    }
    public async Task<IReadOnlyList<Purchase>> FindByDocumentReferenceAsync(Guid tenantId, string reference, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        return await context.Purchases.AsNoTracking().Where(value => value.DocumentReference == reference)
            .OrderByDescending(value => value.CreatedAt).ThenBy(value => value.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
    public async Task<IReadOnlyList<Purchase>> FindByDocumentReferenceAsync(Guid tenantId, string reference, Guid? branchId, int offset, int limit, CancellationToken cancellationToken)
    {
        context.SelectTenant(tenantId);
        var query = context.Purchases.AsNoTracking().Where(value => value.TenantId == tenantId && value.DocumentReference == reference);
        if (branchId.HasValue) query = query.Where(value => value.BranchId == branchId.Value);
        return await query.OrderByDescending(value => value.CreatedAt).ThenBy(value => value.Id)
            .Skip(offset).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
    public Task<Purchase?> FindPurchaseAsync(Guid tenantId, Guid purchaseId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return context.Purchases.AsNoTracking().SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == purchaseId, token);
    }

    public async Task<IReadOnlyList<PurchasePayment>> ReadAsync(Guid tenantId, Guid purchaseId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await context.PurchasePayments.AsNoTracking().Where(row => row.TenantId == tenantId && row.PurchaseId == purchaseId)
            .OrderBy(row => row.RegisteredAt).ThenBy(row => row.Id).ToArrayAsync(token).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OutstandingPurchase>> OutstandingAsync(Guid tenantId, int offset, int limit, Guid? supplierId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await context.Database.SqlQuery<OutstandingPurchase>($"""
            SELECT p.id AS "PurchaseId", p.branch_id AS "BranchId",
                COALESCE(p.document_series || '-' || p.document_number, p.document_reference) AS "Reference",
                p.supplier_name_snapshot AS "Supplier", p.due_date AS "DueDate",
                p.documentary_total AS "Principal", ledger.paid AS "Paid"
            FROM public.purchases p
            CROSS JOIN LATERAL (
                SELECT COALESCE(SUM(amount), 0) AS paid
                FROM public.purchase_payments payment
                WHERE payment.tenant_id = p.tenant_id AND payment.purchase_id = p.id
            ) ledger
            WHERE p.tenant_id = {tenantId} AND p.status = 'confirmed' AND p.payment_condition = 'credit'
                AND p.due_date IS NOT NULL AND p.documentary_total > ledger.paid
                AND ({supplierId.HasValue} = false OR p.supplier_id = CAST({supplierId} AS uuid))
            ORDER BY p.due_date, p.id OFFSET {offset} LIMIT {limit}
            """).ToArrayAsync(token).ConfigureAwait(false);
    }

    public async Task SaveAsync(PurchasePayment payment, AuditLog audit, CancellationToken token)
    {
        RequireTransaction(payment.TenantId);
        context.PurchasePayments.Add(payment);
        var action = payment.ReversesPaymentId is null ? AuditAction.PurchasePaymentRecorded : AuditAction.PurchasePaymentReversed;
        context.AddAudit(audit, payment.TenantId, action, payment.PurchaseId);
        await context.SaveAuditedChangesAsync(token).ConfigureAwait(false);
    }

    private void RequireTransaction(Guid tenantId)
    {
        context.SelectTenant(tenantId);
        if (context.Database.CurrentTransaction is null) throw new InvalidOperationException("Purchasing writes require an explicit transaction.");
    }
}
