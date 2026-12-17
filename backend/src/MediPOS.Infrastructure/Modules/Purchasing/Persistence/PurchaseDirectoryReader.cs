using MediPOS.Application.Modules.Purchasing;
using MediPOS.Application.Modules.Purchasing.CreateSupplier;
using MediPOS.Application.Modules.Purchasing.ReplacePurchaseLines;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence;

internal sealed class PurchaseDirectoryReader(MediPosDbContext context) : IPurchaseDirectoryReader
{
    public async Task<IReadOnlyList<PurchaseDetails>> HistoryAsync(Guid tenantId, Guid? branchId, int offset, int limit, CancellationToken token, string? search = null)
    {
        context.SelectTenant(tenantId);
        var query = context.Purchases.AsNoTracking().Where(row => row.TenantId == tenantId &&
            (!branchId.HasValue || row.BranchId == branchId));
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = ContainsPattern(search);
            query = query.Where(row => row.DocumentReference != null && EF.Functions.ILike(row.DocumentReference, pattern, "!")
                || context.Suppliers.Any(supplier => supplier.TenantId == tenantId && supplier.Id == row.SupplierId
                    && (EF.Functions.ILike(supplier.Name, pattern, "!") || supplier.Ruc != null && EF.Functions.ILike(supplier.Ruc, pattern, "!"))));
        }
        var rows = await query.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Skip(offset).Take(limit).ToArrayAsync(token);
        return rows.Select(PurchaseDetails.From).ToArray();
    }
    public async Task<IReadOnlyList<SupplierDetails>> SuppliersAsync(Guid tenantId, int offset, int limit, CancellationToken token, string? search = null)
    {
        context.SelectTenant(tenantId);
        var query = context.Suppliers.AsNoTracking().Where(value => value.TenantId == tenantId && value.IsActive);
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = ContainsPattern(search);
            query = query.Where(value => EF.Functions.ILike(value.Name, pattern, "!")
                || value.Ruc != null && EF.Functions.ILike(value.Ruc, pattern, "!"));
        }
        return await query.OrderBy(value => value.Id).Skip(offset).Take(limit)
            .Select(value => new SupplierDetails(value.Id, value.Name, value.Ruc, value.Contact, value.IsActive, value.CreatedAt)).ToListAsync(token).ConfigureAwait(false);
    }
    private static string ContainsPattern(string search) =>
        "%" + search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";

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
