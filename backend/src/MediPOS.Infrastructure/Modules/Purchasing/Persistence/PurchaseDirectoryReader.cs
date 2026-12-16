using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.Purchasing.CreateSupplier;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence;

internal sealed class PurchaseDirectoryReader(MediPosDbContext context) : IPurchaseDirectoryReader
{
    public async Task<IReadOnlyList<PurchaseDetails>> HistoryAsync(Guid tenantId, Guid? branchId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var rows = await context.Purchases.AsNoTracking().Where(row => row.TenantId == tenantId &&
            (!branchId.HasValue || row.BranchId == branchId))
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Skip(offset).Take(limit).ToArrayAsync(token);
        return rows.Select(PurchaseDetails.From).ToArray();
    }
    public async Task<IReadOnlyList<SupplierDetails>> SuppliersAsync(Guid tenantId, int offset, int limit, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        return await context.Suppliers.AsNoTracking().Where(value => value.IsActive).OrderBy(value => value.Id).Skip(offset).Take(limit)
            .Select(value => new SupplierDetails(value.Id, value.Name, value.Ruc, value.Contact, value.IsActive, value.CreatedAt)).ToListAsync(token).ConfigureAwait(false);
    }
    public async Task<PurchaseView?> PurchaseAsync(Guid tenantId, Guid branchId, Guid purchaseId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var purchase = await context.Purchases.AsNoTracking().SingleOrDefaultAsync(value => value.Id == purchaseId && value.BranchId == branchId, token).ConfigureAwait(false);
        if (purchase is null) return null;
        var lines = await context.PurchaseLines.AsNoTracking().Where(value => value.PurchaseId == purchaseId).OrderBy(value => value.Id).ToListAsync(token).ConfigureAwait(false);
        var fromSupplierInvoice = await context.SupplierUblImports.AnyAsync(row => row.TenantId == tenantId && row.RelatedPurchaseId == purchaseId, token);
        return new(PurchaseDetails.From(purchase), lines.Select(PurchaseLineDetails.From).ToArray(), fromSupplierInvoice);
    }
}
