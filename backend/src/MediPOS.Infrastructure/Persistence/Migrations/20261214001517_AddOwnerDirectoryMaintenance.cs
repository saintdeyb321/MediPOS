using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddOwnerDirectoryMaintenance : Migration
{
    private static readonly string[] CategoryNameColumns = ["tenant_id", "name_key"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "archived_at",
            table: "memberships",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "tenant_id",
            table: "categories",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "name_key",
            table: "categories",
            type: "text",
            nullable: true,
            computedColumnSql: "lower(btrim(name))",
            stored: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_memberships_archived",
            table: "memberships",
            sql: "archived_at IS NULL OR (role <> 'owner' AND NOT is_active AND archived_at >= deactivated_at)");

        migrationBuilder.CreateIndex(
            name: "ux_private_categories_name",
            table: "categories",
            columns: CategoryNameColumns,
            unique: true,
            filter: "tenant_id IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action = 'purchase.confirmed') OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");

        migrationBuilder.AddForeignKey(
            name: "FK_categories_tenants_tenant_id",
            table: "categories",
            column: "tenant_id",
            principalTable: "tenants",
            principalColumn: "tenant_id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql("""
            ALTER TABLE public.gmail_employee_designations ADD COLUMN replaces_id uuid;
            ALTER TABLE public.gmail_employee_designations ADD CONSTRAINT uq_gmail_designations_tenant_id UNIQUE (tenant_id, id);
            ALTER TABLE public.gmail_employee_designations ADD CONSTRAINT fk_gmail_designation_replaces
                FOREIGN KEY (tenant_id, replaces_id) REFERENCES public.gmail_employee_designations (tenant_id, id);
            CREATE UNIQUE INDEX ux_gmail_designation_replaces ON public.gmail_employee_designations (replaces_id) WHERE replaces_id IS NOT NULL;

            ALTER TABLE public.categories ENABLE ROW LEVEL SECURITY;
            ALTER TABLE public.categories FORCE ROW LEVEL SECURITY;
            CREATE POLICY categories_read ON public.categories FOR SELECT
                USING (tenant_id IS NULL OR tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
            CREATE POLICY categories_create ON public.categories FOR INSERT
                WITH CHECK (tenant_id IS NOT DISTINCT FROM NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
            CREATE POLICY categories_update_private ON public.categories FOR UPDATE
                USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);

            CREATE FUNCTION public.check_product_category_scope() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
            BEGIN
                IF TG_TABLE_NAME = 'global_products' THEN
                    IF NOT EXISTS (SELECT 1 FROM public.categories WHERE id = NEW.category_id AND tenant_id IS NULL) THEN
                        RAISE EXCEPTION 'The global product requires a global category' USING ERRCODE = '23514';
                    END IF;
                ELSE
                    IF NOT EXISTS (SELECT 1 FROM public.categories WHERE id = NEW.category_id AND
                        (tenant_id IS NULL OR (tenant_id = NEW.tenant_id AND NEW.global_product_id IS NULL))) THEN
                        RAISE EXCEPTION 'The product category is outside its owner scope' USING ERRCODE = '23514';
                    END IF;
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER business_products_category_scope BEFORE INSERT OR UPDATE OF category_id, tenant_id, global_product_id
                ON public.business_products FOR EACH ROW EXECUTE FUNCTION public.check_product_category_scope();
            CREATE TRIGGER global_products_category_scope BEFORE INSERT OR UPDATE OF category_id
                ON public.global_products FOR EACH ROW EXECUTE FUNCTION public.check_product_category_scope();

            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'medipos_runtime') THEN
                    GRANT UPDATE (name, is_active) ON public.categories TO medipos_runtime;
                    GRANT UPDATE (legal_name) ON public.legal_entities TO medipos_runtime;
                    GRANT UPDATE (archived_at) ON public.memberships TO medipos_runtime;
                    GRANT INSERT (replaces_id) ON public.gmail_employee_designations TO medipos_runtime;
                END IF;
            END $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM public.categories WHERE tenant_id IS NOT NULL) OR
                   EXISTS (SELECT 1 FROM public.memberships WHERE archived_at IS NOT NULL) OR
                   EXISTS (SELECT 1 FROM public.gmail_employee_designations WHERE replaces_id IS NOT NULL) OR
                   EXISTS (SELECT 1 FROM public.audit_logs WHERE action IN ('category.maintained','legal_entity.corrected')) THEN
                    RAISE EXCEPTION 'Restore the pre-migration backup to preserve Owner maintenance history';
                END IF;
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'medipos_runtime') THEN
                    REVOKE UPDATE (name, is_active) ON public.categories FROM medipos_runtime;
                    REVOKE UPDATE (legal_name) ON public.legal_entities FROM medipos_runtime;
                    REVOKE UPDATE (archived_at) ON public.memberships FROM medipos_runtime;
                    REVOKE INSERT (replaces_id) ON public.gmail_employee_designations FROM medipos_runtime;
                END IF;
            END $$;
            DROP TRIGGER global_products_category_scope ON public.global_products;
            DROP TRIGGER business_products_category_scope ON public.business_products;
            DROP FUNCTION public.check_product_category_scope();
            DROP POLICY categories_update_private ON public.categories;
            DROP POLICY categories_create ON public.categories;
            DROP POLICY categories_read ON public.categories;
            ALTER TABLE public.categories NO FORCE ROW LEVEL SECURITY;
            ALTER TABLE public.categories DISABLE ROW LEVEL SECURITY;
            DROP INDEX public.ux_gmail_designation_replaces;
            ALTER TABLE public.gmail_employee_designations DROP CONSTRAINT fk_gmail_designation_replaces,
                DROP CONSTRAINT uq_gmail_designations_tenant_id, DROP COLUMN replaces_id;
            """);
        migrationBuilder.DropForeignKey(
            name: "FK_categories_tenants_tenant_id",
            table: "categories");

        migrationBuilder.DropCheckConstraint(
            name: "ck_memberships_archived",
            table: "memberships");

        migrationBuilder.DropIndex(
            name: "ux_private_categories_name",
            table: "categories");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.DropColumn(
            name: "name_key",
            table: "categories");

        migrationBuilder.DropColumn(
            name: "archived_at",
            table: "memberships");

        migrationBuilder.DropColumn(
            name: "tenant_id",
            table: "categories");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action = 'legal_entity.created') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action = 'purchase.confirmed') OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");
    }
}
