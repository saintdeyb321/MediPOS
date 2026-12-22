using MediPOS.Domain.Modules.Purchasing;
using MediPOS.Domain.Modules.Catalog;
using MediPOS.Domain.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence.Configurations;

internal sealed class StockIntakeConfiguration : IEntityTypeConfiguration<StockIntake>, IEntityTypeConfiguration<StockIntakeLine>
{
    public void Configure(EntityTypeBuilder<StockIntake> b)
    {
        b.ToTable("stock_intakes", table =>
        {
            table.HasCheckConstraint("ck_stock_intakes_kind", "kind IN ('purchase','existing') OR (kind = 'mixed' AND identifier IS NOT NULL)");
            table.HasCheckConstraint("ck_stock_intakes_identifier", """
                (identifier IS NULL OR identifier ~ '^[A-Za-z0-9][A-Za-z0-9 ./_-]*$' AND identifier = btrim(identifier))
                AND (identifier_sequence IS NULL OR identifier_sequence > 0 AND identifier IS NOT NULL)
                """);
            table.HasCheckConstraint("ck_stock_intakes_state", """
                (version = 1 AND distributed_at IS NULL AND distributed_by IS NULL) OR
                (version = 2 AND distributed_at IS NOT NULL AND distributed_by IS NOT NULL AND distributed_at >= created_at)
                """);
        });
        b.HasKey(row => row.Id);
        b.HasAlternateKey(row => new { row.TenantId, row.Id });
        b.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(row => row.TenantId).HasColumnName("tenant_id");
        b.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(10).HasConversion(
            value => value == StockIntakeKind.Purchase ? "purchase" : value == StockIntakeKind.Mixed ? "mixed" : "existing",
            value => value == "purchase" ? StockIntakeKind.Purchase : value == "mixed" ? StockIntakeKind.Mixed : StockIntakeKind.ExistingMerchandise);
        b.Property(row => row.IntakeDate).HasColumnName("intake_date").HasColumnType("date");
        b.Property(row => row.SupplierId).HasColumnName("supplier_id");
        b.Property(row => row.SupplierName).HasColumnName("supplier_name").HasMaxLength(256);
        b.Property(row => row.DocumentReference).HasColumnName("document_reference").HasMaxLength(256);
        b.Property(row => row.Identifier).HasColumnName("identifier").HasMaxLength(64);
        b.Property(row => row.IdentifierSequence).HasColumnName("identifier_sequence");
        b.Property(row => row.CreatedBy).HasColumnName("created_by");
        b.Property(row => row.CreatedAt).HasColumnName("created_at");
        b.Property(row => row.DistributedAt).HasColumnName("distributed_at");
        b.Property(row => row.DistributedBy).HasColumnName("distributed_by");
        b.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
        b.Ignore(row => row.Total);
        b.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Supplier>().WithMany().HasForeignKey(row => new { row.TenantId, row.SupplierId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(row => row.Lines).WithOne().HasForeignKey(row => new { row.TenantId, row.IntakeId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(row => row.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasIndex(row => new { row.TenantId, row.IntakeDate, row.Id });
        b.HasIndex(row => new { row.TenantId, row.Identifier }).IsUnique().HasFilter("identifier IS NOT NULL");
        b.HasIndex(row => new { row.TenantId, row.IntakeDate, row.IdentifierSequence }).IsUnique().HasFilter("identifier_sequence IS NOT NULL");
        b.HasIndex(row => new { row.TenantId, row.SupplierId, row.DocumentReference }).IsUnique()
            .AreNullsDistinct(false).HasFilter("document_reference IS NOT NULL").HasDatabaseName("ux_stock_intakes_reference");
    }

    public void Configure(EntityTypeBuilder<StockIntakeLine> b)
    {
        b.ToTable("stock_intake_lines", table =>
        {
            table.HasCheckConstraint("ck_stock_intake_lines_quantities",
                "quantity > 0 AND conversion_to_base > 0 AND quantity_base = quantity * conversion_to_base AND (cost IS NULL OR cost >= 0)");
            table.HasCheckConstraint("ck_stock_intake_lines_sequence", "sequence > 0");
            table.HasCheckConstraint("ck_stock_intake_lines_kind", "kind = 'existing' OR (kind = 'purchase' AND cost IS NOT NULL)");
        });
        b.HasKey(row => row.Id);
        b.HasAlternateKey(row => new { row.TenantId, row.BusinessProductId, row.Id });
        b.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        b.Property(row => row.TenantId).HasColumnName("tenant_id");
        b.Property(row => row.IntakeId).HasColumnName("intake_id");
        b.Property(row => row.BusinessProductId).HasColumnName("business_product_id");
        b.Property(row => row.ProductUnitId).HasColumnName("product_unit_id");
        b.Property(row => row.ProductName).HasColumnName("product_name").HasMaxLength(256);
        b.Property(row => row.UnitName).HasColumnName("unit_name").HasMaxLength(128);
        b.Property(row => row.ConversionToBase).HasColumnName("conversion_to_base").HasPrecision(28, 12);
        b.Property(row => row.Quantity).HasColumnName("quantity").HasColumnType("numeric");
        b.Property(row => row.QuantityBase).HasColumnName("quantity_base").HasColumnType("numeric");
        b.Property(row => row.Cost).HasColumnName("cost").HasColumnType("numeric");
        b.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(10).HasConversion(
            value => value == StockIntakeKind.Purchase ? "purchase" : "existing",
            value => value == "purchase" ? StockIntakeKind.Purchase : StockIntakeKind.ExistingMerchandise);
        b.Property(row => row.ManufacturerBatch).HasColumnName("manufacturer_batch").HasMaxLength(128);
        b.Property(row => row.Expiration).HasColumnName("expiration").HasColumnType("date");
        b.Property(row => row.RevisedExpiration).HasColumnName("revised_expiration").HasColumnType("date");
        b.Property(row => row.ExpirationRevision).HasColumnName("expiration_revision").IsConcurrencyToken();
        b.Ignore(row => row.EffectiveExpiration);
        b.Property(row => row.Sequence).HasColumnName("sequence");
        b.Property(row => row.LotCode).HasColumnName("lot_code").HasMaxLength(40);
        b.Ignore(row => row.Subtotal);
        b.HasOne<BusinessProduct>().WithMany().HasForeignKey(row => new { row.TenantId, row.BusinessProductId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(row => new { row.TenantId, row.LotCode }).IsUnique();
    }
}
