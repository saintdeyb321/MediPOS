using MediPOS.Application.Modules.Purchasing;
using MediPOS.Domain.Modules.Inventory;
using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Domain.Modules.Transfers;
using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediPOS.Infrastructure.Modules.Transfers.Persistence;

internal sealed class PurchaseDistributionStore(MediPosDbContext context) : IPurchaseDistributionStore
{
    public async Task<IReadOnlyDictionary<Guid, InventoryLot>> ReadAcquiredLotsAsync(Guid tenantId, Guid sourceBranchId, Guid[] sourceLines, bool opening, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        if (context.Database.CurrentTransaction is null) throw new InvalidOperationException("Distribution requires a purchase transaction.");
        var originals = context.InventoryLots.Where(row => row.TenantId == tenantId && row.BranchId == sourceBranchId && row.SourceTransferLotAllocationId == null);
        return opening
            ? await originals.Where(row => row.SourceOpeningLineId.HasValue && sourceLines.Contains(row.SourceOpeningLineId.Value))
                .ToDictionaryAsync(row => row.SourceOpeningLineId!.Value, token).ConfigureAwait(false)
            : await originals.Where(row => row.SourcePurchaseLineId.HasValue && sourceLines.Contains(row.SourcePurchaseLineId.Value))
                .ToDictionaryAsync(row => row.SourcePurchaseLineId!.Value, token).ConfigureAwait(false);
    }

    public async Task SaveAsync(Guid tenantId, IReadOnlyList<PurchaseTransferReservation> reservations, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        if (context.Database.CurrentTransaction is null || !context.RecoverableWriteActive)
            throw new InvalidOperationException("Distribution requires the recoverable purchase transaction.");
        context.PurchaseTransferReservations.AddRange(reservations);
        await context.SavePurchaseReservationsAsync(token).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PurchaseDistributionStatus>> ReadAsync(Guid tenantId, Guid purchaseId, CancellationToken token)
    {
        context.SelectTenant(tenantId);
        var result = await (from reservation in context.PurchaseTransferReservations.AsNoTracking()
                            join transfer in context.Transfers.AsNoTracking() on reservation.TransferId equals transfer.Id
                            join branch in context.Branches.AsNoTracking() on transfer.DestinationBranchId equals branch.Id
                            where reservation.TenantId == tenantId && reservation.PurchaseId == purchaseId
                            select new { transfer.Id, transfer.DestinationBranchId, branch.Name, transfer.Status }).Distinct().OrderBy(row => row.Id)
            .ToArrayAsync(token).ConfigureAwait(false);
        return result.Select(row => new PurchaseDistributionStatus(row.Id, row.DestinationBranchId, row.Name, TransferStatusCodes.ToCode(row.Status))).ToArray();
    }
}

internal sealed class PurchaseTransferReservationConfiguration : IEntityTypeConfiguration<PurchaseTransferReservation>
{
    public void Configure(EntityTypeBuilder<PurchaseTransferReservation> b)
    {
        b.ToTable("purchase_transfer_reservations", table =>
        {
            table.HasCheckConstraint("ck_purchase_transfer_reservation_quantity", "quantity_base > 0 AND quantity_base <= 9999999999999999.999999999999");
            table.HasCheckConstraint("ck_transfer_reservation_source", "(purchase_id IS NULL) <> (opening_id IS NULL)");
        });
        b.HasKey(row => row.Id);
        b.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(row => row.TenantId).HasColumnName("tenant_id");
        b.Property(row => row.PurchaseId).HasColumnName("purchase_id");
        b.Property(row => row.OpeningId).HasColumnName("opening_id");
        b.Property(row => row.TransferId).HasColumnName("transfer_id");
        b.Property(row => row.TransferLineId).HasColumnName("transfer_line_id");
        b.Property(row => row.BusinessProductId).HasColumnName("business_product_id");
        b.Property(row => row.InventoryLotId).HasColumnName("inventory_lot_id");
        b.Property(row => row.QuantityBase).HasColumnName("quantity_base").HasPrecision(28, 12);
        b.HasOne<Purchase>().WithMany().HasForeignKey(row => new { row.TenantId, row.PurchaseId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InventoryOpening>().WithMany().HasForeignKey(row => new { row.TenantId, row.OpeningId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TransferLine>().WithMany().HasForeignKey(row => new { row.TenantId, row.TransferId, row.BusinessProductId, row.TransferLineId })
            .HasPrincipalKey(row => new { row.TenantId, row.TransferId, row.BusinessProductId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<InventoryLot>().WithMany().HasForeignKey(row => new { row.TenantId, row.InventoryLotId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(row => new { row.TenantId, row.TransferId, row.TransferLineId, row.InventoryLotId }).IsUnique();
    }
}
