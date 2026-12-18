using MediPOS.Application.Modules.Inventory;
using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MediPOS.Infrastructure.Modules.Inventory.Persistence;

internal sealed class InventoryOpeningStore(MediPosDbContext context) : IInventoryOpeningStore
{
    public async Task<IReadOnlyList<BusinessProduct>> FindProductsAsync(Guid tenant, IReadOnlyList<string> codes, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return await context.BusinessProducts.AsNoTracking().Where(x => x.IsActive && codes.Contains(x.InternalCode)).ToListAsync(token).ConfigureAwait(false);
    }

    public Task<bool> ContainsReferenceAsync(Guid tenant, Guid branch, string reference, CancellationToken token)
    {
        context.SelectTenant(tenant);
        return context.InventoryOpenings.AnyAsync(x => x.BranchId == branch && x.Reference == reference, token);
    }

    public async Task StageAsync(InventoryOpening document, AuditLog audit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (context.Database.CurrentTransaction is null || context.RecoverableWriteKind != InventoryOpeningHandler.ReceiptKind || document.Lines.Count == 0)
            throw new InvalidOperationException("An opening requires its recoverable inventory transaction.");
        context.SelectTenant(document.TenantId);
        context.InventoryOpenings.Add(document);
        foreach (var line in document.Lines)
        {
            var lot = InventoryLot.ReceiveOpening(line, document.CreatedAt);
            context.InventoryLots.Add(lot);
            context.StockMovements.Add(StockMovement.Open(lot, document.ActorId, document.CreatedAt));
        }
        context.AddAudit(audit, document.TenantId, AuditAction.InventoryOpened, document.Id);
        await context.SaveAuditedChangesAsync(token).ConfigureAwait(false);
    }
}
