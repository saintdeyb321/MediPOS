using MediPOS.Domain.Modules.AuditSupport;
using MediPOS.Domain.Modules.TenancyLicensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MediPOS.Infrastructure.Modules.AuditSupport.Persistence;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs", table =>
        {
            table.HasCheckConstraint("ck_audit_logs_identifiers",
                "actor_id <> '00000000-0000-0000-0000-000000000000'::uuid AND entity_id <> '00000000-0000-0000-0000-000000000000'::uuid");
            table.HasCheckConstraint("ck_audit_logs_codes", """
                (entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR
                (entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR
                (entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR
                (entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR
                (entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR
                (entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR
                (entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR
                (entity_type = 'category' AND action = 'category.maintained') OR
                (entity_type = 'supplier' AND action = 'supplier.maintained') OR
                (entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed', 'branch.maintained')) OR
                (entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR
                (entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR
                (entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR
                (entity_type = 'purchase' AND action IN ('purchase.confirmed', 'purchase.payment_recorded', 'purchase.payment_reversed')) OR
                (entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR
                (entity_type = 'inventory_opening' AND action = 'inventory.opened') OR
                (entity_type = 'stock_intake' AND action IN ('stock_intake.received', 'stock_intake.distributed', 'stock_intake.expiration_revised')) OR
                (entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR
                (entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR
                (entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR
                (entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR
                (entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received', 'cash_transfer.discrepancy_recorded')) OR
                (entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR
                (entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR
                (entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR
                (entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR
                (entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')
                """);
            table.HasCheckConstraint("ck_audit_logs_correlation",
                "correlation_id ~ '^[0-9a-f]{32}$' AND correlation_id <> repeat('0', 32)");
            table.HasCheckConstraint("ck_audit_logs_before", "before_json IS NULL OR jsonb_typeof(before_json) = 'object'");
            table.HasCheckConstraint("ck_audit_logs_after", "after_json IS NULL OR jsonb_typeof(after_json) = 'object'");
        });
        builder.HasKey(value => value.Id);
        builder.Property(value => value.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(value => value.TenantId).HasColumnName("tenant_id");
        builder.Property(value => value.ActorId).HasColumnName("actor_id");
        builder.Property(value => value.Action).HasColumnName("action").HasMaxLength(64).HasConversion(
            value => AuditCodes.ActionToCode(value), value => AuditCodes.ActionFromCode(value));
        builder.Property(value => value.EntityType).HasColumnName("entity_type").HasMaxLength(32).HasConversion(
            value => AuditCodes.EntityToCode(value), value => AuditCodes.EntityFromCode(value));
        builder.Property(value => value.EntityId).HasColumnName("entity_id");
        builder.Property(value => value.OccurredAt).HasColumnName("occurred_at").HasColumnType("timestamp with time zone");
        builder.Property(value => value.CorrelationId).HasColumnName("correlation_id").HasMaxLength(32).IsRequired();
        builder.Property(value => value.BeforeJson).HasColumnName("before_json").HasColumnType("jsonb");
        builder.Property(value => value.AfterJson).HasColumnName("after_json").HasColumnType("jsonb");
        builder.HasOne<Tenant>().WithMany().HasForeignKey(value => value.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(value => new { value.TenantId, value.OccurredAt, value.Id });
        builder.HasIndex(value => new { value.TenantId, value.EntityType, value.EntityId, value.OccurredAt });
    }
}
