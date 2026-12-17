using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPurchaseCommercialTermsAndPayments : Migration
{
    private static readonly string[] ColumnsTenantIdPurchaseIdId = ["tenant_id", "purchase_id", "id"];
    private static readonly string[] ColumnsTenantIdId = ["tenant_id", "id"];
    private static readonly string[] ColumnsTenantIdSupplierRucSnapshotBuyerRucSnapshotDocumentTypeDocumentSeriesDocumentNumber = ["tenant_id", "supplier_ruc_snapshot", "buyer_ruc_snapshot", "document_type", "document_series", "document_number"];
    private static readonly string[] ColumnsTenantIdPurchaseIdActorIdRequestId = ["tenant_id", "purchase_id", "actor_id", "request_id"];
    private static readonly string[] ColumnsTenantIdPurchaseIdReversesPaymentId = ["tenant_id", "purchase_id", "reverses_payment_id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.AddColumn<string>(
            name: "buyer_ruc_snapshot",
            table: "purchases",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "commercial_date",
            table: "purchases",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "currency_code",
            table: "purchases",
            type: "character varying(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "document_number",
            table: "purchases",
            type: "character varying(20)",
            maxLength: 20,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "document_series",
            table: "purchases",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "document_type",
            table: "purchases",
            type: "character varying(2)",
            maxLength: 2,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "documentary_source",
            table: "purchases",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "documentary_total",
            table: "purchases",
            type: "numeric(18,2)",
            precision: 18,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<DateOnly>(
            name: "due_date",
            table: "purchases",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "payment_condition",
            table: "purchases",
            type: "character varying(8)",
            maxLength: 8,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "supplier_name_snapshot",
            table: "purchases",
            type: "character varying(256)",
            maxLength: 256,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "supplier_ruc_snapshot",
            table: "purchases",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "purchase_payments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                request_id = table.Column<Guid>(type: "uuid", nullable: false),
                amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                reverses_payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                reference = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_purchase_payments", x => x.id);
                table.UniqueConstraint("AK_purchase_payments_tenant_id_purchase_id_id", x => new { x.tenant_id, x.purchase_id, x.id });
                table.CheckConstraint("ck_purchase_payment_sign", "(amount > 0 AND reverses_payment_id IS NULL) OR (amount < 0 AND reverses_payment_id IS NOT NULL AND reverses_payment_id <> id)");
                table.ForeignKey(
                    name: "FK_purchase_payments_purchase_payments_tenant_id_purchase_id_r~",
                    columns: x => new { x.tenant_id, x.purchase_id, x.reverses_payment_id },
                    principalTable: "purchase_payments",
                    principalColumns: ColumnsTenantIdPurchaseIdId,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_purchase_payments_purchases_tenant_id_purchase_id",
                    columns: x => new { x.tenant_id, x.purchase_id },
                    principalTable: "purchases",
                    principalColumns: ColumnsTenantIdId,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ux_purchases_document_identity",
            table: "purchases",
            columns: ColumnsTenantIdSupplierRucSnapshotBuyerRucSnapshotDocumentTypeDocumentSeriesDocumentNumber,
            unique: true,
            filter: "document_type IS NOT NULL");

        migrationBuilder.Sql("""
            ALTER TABLE public.purchase_payments ENABLE ROW LEVEL SECURITY;
            ALTER TABLE public.purchase_payments FORCE ROW LEVEL SECURITY;
            CREATE POLICY purchase_payments_tenant ON public.purchase_payments
                USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
            CREATE FUNCTION public.check_purchase_payment() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
            DECLARE principal numeric; paid numeric; original numeric;
            BEGIN
                SELECT p.documentary_total INTO principal FROM public.purchases p
                WHERE p.tenant_id = NEW.tenant_id AND p.id = NEW.purchase_id
                    AND p.status = 'confirmed' AND p.payment_condition = 'credit' FOR UPDATE;
                IF NEW.reverses_payment_id IS NOT NULL THEN
                    SELECT p.amount INTO original FROM public.purchase_payments p
                    WHERE p.tenant_id = NEW.tenant_id AND p.purchase_id = NEW.purchase_id
                        AND p.id = NEW.reverses_payment_id AND p.reverses_payment_id IS NULL;
                    IF original IS NULL OR NEW.amount <> -original THEN
                        RAISE EXCEPTION 'Invalid purchase payment reversal' USING ERRCODE = '23514';
                    END IF;
                END IF;
                SELECT COALESCE(SUM(p.amount), 0) INTO paid FROM public.purchase_payments p
                WHERE p.tenant_id = NEW.tenant_id AND p.purchase_id = NEW.purchase_id;
                IF principal IS NULL OR paid + NEW.amount < 0 OR paid + NEW.amount > principal THEN
                    RAISE EXCEPTION 'Purchase payment exceeds the outstanding obligation' USING ERRCODE = '23514';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER purchase_payment_balance_before_insert BEFORE INSERT ON public.purchase_payments
                FOR EACH ROW EXECUTE FUNCTION public.check_purchase_payment();
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'medipos_runtime') THEN
                    GRANT SELECT, INSERT ON public.purchase_payments TO medipos_runtime;
                END IF;
            END $$;
            """);

        migrationBuilder.AddCheckConstraint(
            name: "ck_purchases_document",
            table: "purchases",
            sql: "(document_type IS NULL AND document_series IS NULL AND document_number IS NULL) OR (document_type IS NOT NULL AND document_series IS NOT NULL AND document_number IS NOT NULL AND supplier_id IS NOT NULL AND supplier_ruc_snapshot IS NOT NULL AND buyer_ruc_snapshot IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_purchases_terms",
            table: "purchases",
            sql: "(commercial_date IS NULL AND currency_code IS NULL AND documentary_source IS NULL AND documentary_total IS NULL AND payment_condition IS NULL AND due_date IS NULL) OR (commercial_date IS NOT NULL AND currency_code IS NOT NULL AND currency_code = 'PEN' AND documentary_total IS NOT NULL AND documentary_total >= 0 AND documentary_source IS NOT NULL AND ((documentary_source = 'ubl' AND payment_condition IS NULL AND due_date IS NULL AND document_type IS NOT NULL) OR (documentary_source = 'manual' AND payment_condition IS NOT NULL AND ((payment_condition = 'cash' AND due_date IS NULL) OR (payment_condition = 'credit' AND due_date IS NOT NULL AND due_date >= commercial_date AND supplier_id IS NOT NULL AND documentary_total > 0)))))");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed', 'branch.maintained')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action IN ('purchase.confirmed', 'purchase.payment_recorded', 'purchase.payment_reversed')) OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");

        migrationBuilder.CreateIndex(
            name: "IX_purchase_payments_tenant_id_purchase_id_actor_id_request_id",
            table: "purchase_payments",
            columns: ColumnsTenantIdPurchaseIdActorIdRequestId,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_purchase_payments_tenant_id_purchase_id_reverses_payment_id",
            table: "purchase_payments",
            columns: ColumnsTenantIdPurchaseIdReversesPaymentId,
            unique: true,
            filter: "reverses_payment_id IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TRIGGER purchase_payment_balance_before_insert ON public.purchase_payments; DROP FUNCTION public.check_purchase_payment();");
        migrationBuilder.DropTable(
            name: "purchase_payments");

        migrationBuilder.DropIndex(
            name: "ux_purchases_document_identity",
            table: "purchases");

        migrationBuilder.DropCheckConstraint(
            name: "ck_purchases_document",
            table: "purchases");

        migrationBuilder.DropCheckConstraint(
            name: "ck_purchases_terms",
            table: "purchases");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.DropColumn(
            name: "buyer_ruc_snapshot",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "commercial_date",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "currency_code",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "document_number",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "document_series",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "document_type",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "documentary_source",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "documentary_total",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "due_date",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "payment_condition",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "supplier_name_snapshot",
            table: "purchases");

        migrationBuilder.DropColumn(
            name: "supplier_ruc_snapshot",
            table: "purchases");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed', 'branch.maintained')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action = 'purchase.confirmed') OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");
    }
}
