using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddOperationalBranchLifecycle : Migration
{
    private static readonly string[] ScopedWrites = ["cash_sessions", "sales", "purchases", "inventory_openings", "membership_branches", "sync_devices"];
    private static readonly string[] TransferWrites = ["transfers", "cash_transfers"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.AddColumn<bool>(
            name: "is_active",
            table: "branches",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<int>(
            name: "revision",
            table: "branches",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddCheckConstraint(
            name: "ck_branches_main_hub_active",
            table: "branches",
            sql: "NOT is_main_hub OR is_active");

        // Share the branch row with new work so a deactivation and an already-authorized
        // concurrent insert cannot both commit. Keep all historical rows readable under existing RLS.
        migrationBuilder.Sql("""
            CREATE FUNCTION public.require_operational_branch() RETURNS trigger
            LANGUAGE plpgsql SET search_path = pg_catalog, public AS $function$
            DECLARE branch_ids uuid[]; active_count int;
            BEGIN
                IF TG_ARGV[0] = 'transfer' THEN
                    branch_ids := ARRAY[NEW.source_branch_id, NEW.destination_branch_id];
                ELSE
                    branch_ids := ARRAY[NEW.branch_id];
                END IF;
                SELECT count(*) INTO active_count FROM (
                    SELECT id FROM public.branches
                    WHERE tenant_id = NEW.tenant_id AND id = ANY(branch_ids) AND is_active ORDER BY id FOR KEY SHARE
                ) AS active;
                IF active_count <> cardinality(branch_ids) THEN
                    RAISE check_violation USING CONSTRAINT = 'ck_operational_branch_active', MESSAGE = 'The operation requires an active branch.';
                END IF;
                RETURN NEW;
            END;
            $function$;
            """);
        foreach (var name in ScopedWrites)
            migrationBuilder.Sql($"CREATE TRIGGER require_operational_branch BEFORE INSERT ON public.{name} FOR EACH ROW EXECUTE FUNCTION public.require_operational_branch('scope');");
        foreach (var name in TransferWrites)
            migrationBuilder.Sql($"CREATE TRIGGER require_operational_branch BEFORE INSERT ON public.{name} FOR EACH ROW EXECUTE FUNCTION public.require_operational_branch('transfer');");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed', 'branch.maintained')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action = 'purchase.confirmed') OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var name in ScopedWrites.Concat(TransferWrites))
            migrationBuilder.Sql($"DROP TRIGGER require_operational_branch ON public.{name};");
        migrationBuilder.Sql("DROP FUNCTION public.require_operational_branch();");
        migrationBuilder.DropCheckConstraint(
            name: "ck_branches_main_hub_active",
            table: "branches");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.DropColumn(
            name: "is_active",
            table: "branches");

        migrationBuilder.DropColumn(
            name: "revision",
            table: "branches");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action = 'purchase.confirmed') OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");
    }
}
