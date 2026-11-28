using MediPOS.Domain.Modules.Branches;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.IdentityAccess;
using MediPOS.Domain.Modules.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediPOS.Infrastructure.Modules.Inventory.Persistence.Configurations;

internal sealed class InventoryOpeningConfiguration : IEntityTypeConfiguration<InventoryOpening>, IEntityTypeConfiguration<InventoryOpeningLine>
{
    public void Configure(EntityTypeBuilder<InventoryOpening> builder)
    {
        builder.ToTable("inventory_openings", table =>
            table.HasCheckConstraint("ck_inventory_openings_reference", "reference ~ '[^[:space:]]' AND reference = btrim(reference)"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id");
        builder.Property(x => x.BranchId).HasColumnName("branch_id");
        builder.Property(x => x.ActorId).HasColumnName("actor_id");
        builder.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(256);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(x => new { x.TenantId, x.BranchId, x.Reference }).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => new { x.TenantId, x.BranchId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.TenantId, x.BranchId, x.OpeningId })
            .HasPrincipalKey(x => new { x.TenantId, x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<InventoryOpeningLine> builder)
    {
        builder.ToTable("inventory_opening_lines", table =>
            table.HasCheckConstraint("ck_inventory_opening_lines_exact",
                "quantity_base > 0 AND quantity_base < 10000000000000000 AND round(quantity_base, 12) = quantity_base AND " +
                "unit_cost_base >= 0 AND unit_cost_base < 100000000000000 AND round(unit_cost_base, 4) = unit_cost_base AND " +
                "(batch_number IS NULL OR batch_number ~ '[^[:space:]]')"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id");
        builder.Property(x => x.BranchId).HasColumnName("branch_id");
        builder.Property(x => x.OpeningId).HasColumnName("opening_id");
        builder.Property(x => x.BusinessProductId).HasColumnName("business_product_id");
        builder.Property(x => x.QuantityBase).HasColumnName("quantity_base");
        builder.Property(x => x.UnitCostBase).HasColumnName("unit_cost_base");
        builder.Property(x => x.BatchNumber).HasColumnName("batch_number").HasMaxLength(128);
        builder.Property(x => x.ExpirationDate).HasColumnName("expiration_date");
        builder.HasOne<BusinessProduct>().WithMany().HasForeignKey(x => new { x.TenantId, x.BusinessProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
