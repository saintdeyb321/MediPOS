using MediPOS.Domain.Modules.Branches;
using MediPOS.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence.Configurations;

internal sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> builder)
    {
        builder.ToTable("purchases", table =>
        {
            table.HasCheckConstraint("ck_purchases_status", "(status = 'draft' AND confirmed_at IS NULL AND confirmed_by_actor_id IS NULL) OR (status = 'confirmed' AND confirmed_at IS NOT NULL AND confirmed_by_actor_id IS NOT NULL)");
            table.HasCheckConstraint("ck_purchases_actors", "created_by_actor_id <> '00000000-0000-0000-0000-000000000000'::uuid AND (confirmed_by_actor_id IS NULL OR confirmed_by_actor_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
            table.HasCheckConstraint("ck_purchases_document", "(document_type IS NULL AND document_series IS NULL AND document_number IS NULL) OR (document_type IS NOT NULL AND document_series IS NOT NULL AND document_number IS NOT NULL AND supplier_id IS NOT NULL AND supplier_ruc_snapshot IS NOT NULL AND buyer_ruc_snapshot IS NOT NULL)");
            table.HasCheckConstraint("ck_purchases_terms", "(commercial_date IS NULL AND currency_code IS NULL AND documentary_source IS NULL AND documentary_total IS NULL AND payment_condition IS NULL AND due_date IS NULL) OR (commercial_date IS NOT NULL AND currency_code IS NOT NULL AND currency_code = 'PEN' AND documentary_total IS NOT NULL AND documentary_total >= 0 AND documentary_source IS NOT NULL AND ((documentary_source = 'ubl' AND payment_condition IS NULL AND due_date IS NULL AND document_type IS NOT NULL) OR (documentary_source = 'manual' AND payment_condition IS NOT NULL AND ((payment_condition = 'cash' AND due_date IS NULL) OR (payment_condition = 'credit' AND due_date IS NOT NULL AND due_date >= commercial_date AND supplier_id IS NOT NULL AND documentary_total > 0)))))");
        });
        builder.HasKey(value => value.Id);
        builder.HasAlternateKey(value => new { value.TenantId, value.Id });
        builder.Property(value => value.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(value => value.TenantId).HasColumnName("tenant_id");
        builder.Property(value => value.BranchId).HasColumnName("branch_id");
        builder.Property(value => value.SupplierId).HasColumnName("supplier_id");
        builder.Property(value => value.DocumentReference).HasColumnName("document_reference").HasMaxLength(256);
        builder.Property(value => value.CommercialDate).HasColumnName("commercial_date");
        builder.Property(value => value.SupplierNameSnapshot).HasColumnName("supplier_name_snapshot").HasMaxLength(256);
        builder.Property(value => value.SupplierRucSnapshot).HasColumnName("supplier_ruc_snapshot").HasMaxLength(32);
        builder.Property(value => value.BuyerRucSnapshot).HasColumnName("buyer_ruc_snapshot").HasMaxLength(32);
        builder.Property(value => value.DocumentType).HasColumnName("document_type").HasMaxLength(2);
        builder.Property(value => value.DocumentSeries).HasColumnName("document_series").HasMaxLength(8);
        builder.Property(value => value.DocumentNumber).HasColumnName("document_number").HasMaxLength(20);
        builder.Property(value => value.DocumentarySource).HasColumnName("documentary_source").HasMaxLength(8);
        builder.Property(value => value.CurrencyCode).HasColumnName("currency_code").HasMaxLength(3);
        builder.Property(value => value.PaymentCondition).HasColumnName("payment_condition").HasMaxLength(8);
        builder.Property(value => value.DueDate).HasColumnName("due_date");
        builder.Property(value => value.DocumentaryTotal).HasColumnName("documentary_total").HasPrecision(18, 2);
        builder.Property(value => value.Status).HasColumnName("status").HasMaxLength(16).HasConversion(
            value => PurchaseStatusCodes.ToCode(value), value => PurchaseStatusCodes.FromCode(value));
        builder.Property(value => value.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
        builder.Property(value => value.ConfirmedAt).HasColumnName("confirmed_at").HasColumnType("timestamp with time zone");
        builder.Property(value => value.CreatedByActorId).HasColumnName("created_by_actor_id");
        builder.Property(value => value.ConfirmedByActorId).HasColumnName("confirmed_by_actor_id");
        builder.HasOne<Branch>().WithMany().HasForeignKey(value => new { value.TenantId, value.BranchId })
            .HasPrincipalKey(value => new { value.TenantId, value.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(value => new { value.TenantId, value.SupplierId })
            .HasPrincipalKey(value => new { value.TenantId, value.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(value => new { value.TenantId, value.BranchId, value.CreatedAt });
        builder.HasIndex(value => new { value.TenantId, value.DocumentReference }).HasFilter("document_reference IS NOT NULL");
        builder.HasIndex(value => new { value.TenantId, value.SupplierRucSnapshot, value.BuyerRucSnapshot, value.DocumentType, value.DocumentSeries, value.DocumentNumber })
            .IsUnique().HasDatabaseName("ux_purchases_document_identity").HasFilter("document_type IS NOT NULL");
    }
}
