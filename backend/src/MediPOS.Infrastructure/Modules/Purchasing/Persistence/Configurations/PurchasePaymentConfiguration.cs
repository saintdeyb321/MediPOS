using MediPOS.Domain.Modules.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediPOS.Infrastructure.Modules.Purchasing.Persistence.Configurations;

internal sealed class PurchasePaymentConfiguration : IEntityTypeConfiguration<PurchasePayment>
{
    public void Configure(EntityTypeBuilder<PurchasePayment> builder)
    {
        builder.ToTable("purchase_payments", table => table.HasCheckConstraint("ck_purchase_payment_sign",
            "(amount > 0 AND reverses_payment_id IS NULL) OR (amount < 0 AND reverses_payment_id IS NOT NULL AND reverses_payment_id <> id)"));
        builder.HasKey(row => row.Id);
        builder.HasAlternateKey(row => new { row.TenantId, row.PurchaseId, row.Id });
        builder.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(row => row.TenantId).HasColumnName("tenant_id");
        builder.Property(row => row.PurchaseId).HasColumnName("purchase_id");
        builder.Property(row => row.ActorId).HasColumnName("actor_id");
        builder.Property(row => row.RequestId).HasColumnName("request_id");
        builder.Property(row => row.Amount).HasColumnName("amount").HasPrecision(18, 2);
        builder.Property(row => row.Reference).HasColumnName("reference").HasMaxLength(256);
        builder.Property(row => row.ReversesPaymentId).HasColumnName("reverses_payment_id");
        builder.Property(row => row.RegisteredAt).HasColumnName("registered_at");
        builder.HasOne<Purchase>().WithMany().HasForeignKey(row => new { row.TenantId, row.PurchaseId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchasePayment>().WithMany().HasForeignKey(row => new { row.TenantId, row.PurchaseId, row.ReversesPaymentId })
            .HasPrincipalKey(row => new { row.TenantId, row.PurchaseId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(row => new { row.TenantId, row.PurchaseId, row.ActorId, row.RequestId }).IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.PurchaseId, row.ReversesPaymentId }).IsUnique().HasFilter("reverses_payment_id IS NOT NULL");
    }
}
