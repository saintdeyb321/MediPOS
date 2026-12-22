using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddStockIntakeCustody : Migration
{
    private static readonly string[] TenantIdIdColumns = ["tenant_id", "id"];
    private static readonly string[] TenantIdBusinessProductIdSourceIntakeLineIdColumns = ["tenant_id", "business_product_id", "source_intake_line_id"];
    private static readonly string[] TenantIdInventoryLotIdColumns = ["tenant_id", "inventory_lot_id"];
    private static readonly string[] TenantIdSourceIntakeLineIdBranchIdColumns = ["tenant_id", "source_intake_line_id", "branch_id"];
    private static readonly string[] TenantIdIntakeIdColumns = ["tenant_id", "intake_id"];
    private static readonly string[] TenantIdLotCodeColumns = ["tenant_id", "lot_code"];
    private static readonly string[] TenantIdIntakeDateIdColumns = ["tenant_id", "intake_date", "id"];
    private static readonly string[] TenantIdSupplierIdDocumentReferenceColumns = ["tenant_id", "supplier_id", "document_reference"];
    private static readonly string[] TenantIdBusinessProductIdIdColumns = ["tenant_id", "business_product_id", "id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_transfer_lot_allocations_origin",
            table: "transfer_lot_allocations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_receipts_tenant_catalog",
            table: "tenant_operation_receipts");

        migrationBuilder.DropIndex(
            name: "ux_stock_movements_opening_lot",
            table: "stock_movements");

        migrationBuilder.DropCheckConstraint(
            name: "ck_stock_movements_delta",
            table: "stock_movements");

        migrationBuilder.DropCheckConstraint(
            name: "ck_inventory_lots_origin",
            table: "inventory_lots");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.AddColumn<Guid>(
            name: "source_intake_line_id",
            table: "transfer_lot_allocations",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "source_intake_line_id",
            table: "inventory_lots",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "stock_intakes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                intake_date = table.Column<DateOnly>(type: "date", nullable: false),
                supplier_id = table.Column<Guid>(type: "uuid", nullable: true),
                supplier_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                document_reference = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                distributed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                distributed_by = table.Column<Guid>(type: "uuid", nullable: true),
                version = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_stock_intakes", x => x.id);
                table.UniqueConstraint("AK_stock_intakes_tenant_id_id", x => new { x.tenant_id, x.id });
                table.CheckConstraint("ck_stock_intakes_kind", "kind IN ('purchase','existing')");
                table.CheckConstraint("ck_stock_intakes_state", "(version = 1 AND distributed_at IS NULL AND distributed_by IS NULL) OR\n(version = 2 AND distributed_at IS NOT NULL AND distributed_by IS NOT NULL AND distributed_at >= created_at)");
                table.ForeignKey(
                    name: "FK_stock_intakes_suppliers_tenant_id_supplier_id",
                    columns: x => new { x.tenant_id, x.supplier_id },
                    principalTable: "suppliers",
                    principalColumns: TenantIdIdColumns,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_stock_intakes_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "tenant_id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_intake_lines",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                intake_id = table.Column<Guid>(type: "uuid", nullable: false),
                business_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                product_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                product_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                unit_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                conversion_to_base = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                quantity = table.Column<decimal>(type: "numeric", nullable: false),
                quantity_base = table.Column<decimal>(type: "numeric", nullable: false),
                cost = table.Column<decimal>(type: "numeric", nullable: true),
                manufacturer_batch = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                expiration = table.Column<DateOnly>(type: "date", nullable: true),
                expiration_revision = table.Column<int>(type: "integer", nullable: false),
                revised_expiration = table.Column<DateOnly>(type: "date", nullable: true),
                sequence = table.Column<long>(type: "bigint", nullable: false),
                lot_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_stock_intake_lines", x => x.id);
                table.UniqueConstraint("AK_stock_intake_lines_tenant_id_business_product_id_id", x => new { x.tenant_id, x.business_product_id, x.id });
                table.CheckConstraint("ck_stock_intake_lines_quantities", "quantity > 0 AND conversion_to_base > 0 AND quantity_base = quantity * conversion_to_base AND (cost IS NULL OR cost >= 0)");
                table.CheckConstraint("ck_stock_intake_lines_sequence", "sequence > 0");
                table.ForeignKey(
                    name: "FK_stock_intake_lines_business_products_tenant_id_business_pro~",
                    columns: x => new { x.tenant_id, x.business_product_id },
                    principalTable: "business_products",
                    principalColumns: TenantIdIdColumns,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_stock_intake_lines_stock_intakes_tenant_id_intake_id",
                    columns: x => new { x.tenant_id, x.intake_id },
                    principalTable: "stock_intakes",
                    principalColumns: TenantIdIdColumns,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_transfer_lot_allocations_tenant_id_business_product_id_sour~",
            table: "transfer_lot_allocations",
            columns: TenantIdBusinessProductIdSourceIntakeLineIdColumns);

        migrationBuilder.AddCheckConstraint(
            name: "ck_transfer_lot_allocations_origin",
            table: "transfer_lot_allocations",
            sql: "num_nonnulls(source_purchase_line_id, source_opening_line_id, source_intake_line_id) = 1");

        migrationBuilder.AddCheckConstraint(
            name: "ck_receipts_tenant_catalog",
            table: "tenant_operation_receipts",
            sql: "branch_id IS NOT NULL OR kind IN ('product-local-v1','product-adoption-v1','supplier','supplier-maintenance','stock-intake-v1','stock-intake-distribution-v1','stock-intake-expiration-v1')");

        migrationBuilder.CreateIndex(
            name: "ux_stock_movements_opening_lot",
            table: "stock_movements",
            columns: TenantIdInventoryLotIdColumns,
            unique: true,
            filter: "movement_type IN ('opening','intake')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_stock_movements_delta",
            table: "stock_movements",
            sql: "(movement_type IN ('opening','intake') AND quantity_delta_base > 0 AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'purchase_receipt' AND quantity_delta_base > 0 AND source_purchase_line_id IS NOT NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'adjustment' AND quantity_delta_base <> 0 AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason ~ '[^[:space:]]' AND reason = btrim(reason) AND reason IS NOT NULL) OR (movement_type = 'sale' AND quantity_delta_base < 0 AND source_sale_line_id IS NOT NULL AND source_purchase_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'sale_reversal' AND quantity_delta_base > 0 AND source_sale_line_id IS NOT NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NOT NULL AND reverses_stock_movement_id <> id AND source_purchase_line_id IS NULL AND reason IS NULL) OR (movement_type IN ('transfer_dispatch','transfer_receipt') AND source_transfer_lot_allocation_id IS NOT NULL AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL AND ((movement_type = 'transfer_dispatch' AND quantity_delta_base < 0) OR (movement_type = 'transfer_receipt' AND quantity_delta_base > 0)))");

        migrationBuilder.CreateIndex(
            name: "IX_inventory_lots_tenant_id_business_product_id_source_intake_~",
            table: "inventory_lots",
            columns: TenantIdBusinessProductIdSourceIntakeLineIdColumns);

        migrationBuilder.CreateIndex(
            name: "ux_inventory_lots_intake_allocation",
            table: "inventory_lots",
            columns: TenantIdSourceIntakeLineIdBranchIdColumns,
            unique: true,
            filter: "source_intake_line_id IS NOT NULL AND source_transfer_lot_allocation_id IS NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_inventory_lots_origin",
            table: "inventory_lots",
            sql: "num_nonnulls(source_purchase_line_id, source_opening_line_id, source_intake_line_id) = 1");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action IN ('legal_entity.created', 'legal_entity.corrected')) OR\n(entity_type = 'category' AND action = 'category.maintained') OR\n(entity_type = 'supplier' AND action = 'supplier.maintained') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed', 'branch.maintained')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated', 'membership.worker_updated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action IN ('purchase.confirmed', 'purchase.payment_recorded', 'purchase.payment_reversed')) OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'stock_intake' AND action IN ('stock_intake.received', 'stock_intake.distributed', 'stock_intake.expiration_revised')) OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");

        migrationBuilder.CreateIndex(
            name: "IX_stock_intake_lines_tenant_id_intake_id",
            table: "stock_intake_lines",
            columns: TenantIdIntakeIdColumns);

        migrationBuilder.CreateIndex(
            name: "IX_stock_intake_lines_tenant_id_lot_code",
            table: "stock_intake_lines",
            columns: TenantIdLotCodeColumns,
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_stock_intakes_tenant_id_intake_date_id",
            table: "stock_intakes",
            columns: TenantIdIntakeDateIdColumns);

        migrationBuilder.CreateIndex(
            name: "ux_stock_intakes_reference",
            table: "stock_intakes",
            columns: TenantIdSupplierIdDocumentReferenceColumns,
            unique: true,
            filter: "document_reference IS NOT NULL")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.AddForeignKey(
            name: "FK_inventory_lots_stock_intake_lines_tenant_id_business_produc~",
            table: "inventory_lots",
            columns: TenantIdBusinessProductIdSourceIntakeLineIdColumns,
            principalTable: "stock_intake_lines",
            principalColumns: TenantIdBusinessProductIdIdColumns,
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.Sql("""
            ALTER TABLE public.stock_intakes ENABLE ROW LEVEL SECURITY;
            ALTER TABLE public.stock_intakes FORCE ROW LEVEL SECURITY;
            ALTER TABLE public.stock_intake_lines ENABLE ROW LEVEL SECURITY;
            ALTER TABLE public.stock_intake_lines FORCE ROW LEVEL SECURITY;
            CREATE POLICY stock_intake_tenant ON public.stock_intakes
                USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
            CREATE POLICY stock_intake_line_tenant ON public.stock_intake_lines
                USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
            DO $role$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'medipos_runtime') THEN
                    GRANT SELECT, INSERT ON public.stock_intakes, public.stock_intake_lines TO medipos_runtime;
                    GRANT UPDATE (version, distributed_at, distributed_by) ON public.stock_intakes TO medipos_runtime;
                    GRANT UPDATE (revised_expiration, expiration_revision) ON public.stock_intake_lines TO medipos_runtime;
                END IF;
            END $role$;

            ALTER TABLE public.inventory_lots ADD CONSTRAINT uq_lot_intake_origin
                UNIQUE (tenant_id, id, branch_id, business_product_id, source_intake_line_id);
            ALTER TABLE public.transfer_lot_allocations ADD CONSTRAINT uq_transfer_intake_origin
                UNIQUE (tenant_id, destination_branch_id, business_product_id, source_intake_line_id, id);
            ALTER TABLE public.transfer_lot_allocations ADD CONSTRAINT fk_transfer_intake_origin
                FOREIGN KEY (tenant_id, source_inventory_lot_id, source_branch_id, business_product_id, source_intake_line_id)
                REFERENCES public.inventory_lots (tenant_id, id, branch_id, business_product_id, source_intake_line_id);
            ALTER TABLE public.inventory_lots ADD CONSTRAINT fk_received_intake_origin
                FOREIGN KEY (tenant_id, branch_id, business_product_id, source_intake_line_id, source_transfer_lot_allocation_id)
                REFERENCES public.transfer_lot_allocations (tenant_id, destination_branch_id, business_product_id, source_intake_line_id, id);

            CREATE FUNCTION public.guard_stock_intake_update() RETURNS trigger
            LANGUAGE plpgsql SET search_path = pg_catalog, public AS $guard$
            BEGIN
                IF OLD.version <> 1 OR NEW.version <> 2
                    OR (to_jsonb(OLD) - 'version' - 'distributed_at' - 'distributed_by')
                       IS DISTINCT FROM (to_jsonb(NEW) - 'version' - 'distributed_at' - 'distributed_by') THEN
                    RAISE check_violation USING CONSTRAINT = 'ck_stock_intakes_state';
                END IF;
                RETURN NEW;
            END $guard$;
            CREATE TRIGGER stock_intake_update BEFORE UPDATE ON public.stock_intakes
                FOR EACH ROW EXECUTE FUNCTION public.guard_stock_intake_update();

            CREATE FUNCTION public.guard_stock_intake_origin() RETURNS trigger
            LANGUAGE plpgsql SET search_path = pg_catalog, public AS $guard$
            BEGIN
                IF OLD.source_intake_line_id IS DISTINCT FROM NEW.source_intake_line_id
                    OR (OLD.source_intake_line_id IS NOT NULL AND TG_TABLE_NAME = 'inventory_lots'
                        AND ((to_jsonb(OLD) - 'quantity_available_base' - 'expiration_date')
                             IS DISTINCT FROM (to_jsonb(NEW) - 'quantity_available_base' - 'expiration_date')
                             OR (to_jsonb(OLD)->'expiration_date' IS DISTINCT FROM to_jsonb(NEW)->'expiration_date'
                                 AND NOT EXISTS (
                                     SELECT 1 FROM public.stock_intake_lines line
                                     WHERE line.tenant_id = NEW.tenant_id AND line.id = NEW.source_intake_line_id
                                       AND line.expiration_revision > 0
                                       AND to_jsonb(NEW)->'expiration_date' IS NOT DISTINCT FROM
                                           COALESCE(to_jsonb(line.revised_expiration), 'null'::jsonb)))))
                    OR (OLD.source_intake_line_id IS NOT NULL AND TG_TABLE_NAME = 'transfer_lot_allocations'
                        AND (to_jsonb(OLD) - 'received_quantity_base') IS DISTINCT FROM (to_jsonb(NEW) - 'received_quantity_base')) THEN
                    RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_origin_immutable';
                END IF;
                RETURN NEW;
            END $guard$;
            CREATE TRIGGER inventory_lot_intake_origin BEFORE UPDATE ON public.inventory_lots
                FOR EACH ROW EXECUTE FUNCTION public.guard_stock_intake_origin();
            CREATE TRIGGER transfer_allocation_intake_origin BEFORE UPDATE ON public.transfer_lot_allocations
                FOR EACH ROW EXECUTE FUNCTION public.guard_stock_intake_origin();

            CREATE FUNCTION public.stock_intake_expiration_on_lot_insert() RETURNS trigger
            LANGUAGE plpgsql SET search_path = pg_catalog, public AS $expiration$
            BEGIN
                IF NEW.source_intake_line_id IS NOT NULL THEN
                    SELECT CASE WHEN line.expiration_revision = 0 THEN line.expiration ELSE line.revised_expiration END
                    INTO STRICT NEW.expiration_date
                    FROM public.stock_intake_lines line
                    WHERE line.tenant_id = NEW.tenant_id AND line.id = NEW.source_intake_line_id
                    FOR SHARE;
                END IF;
                RETURN NEW;
            END $expiration$;
            CREATE TRIGGER stock_intake_expiration_on_lot_insert BEFORE INSERT ON public.inventory_lots
                FOR EACH ROW EXECUTE FUNCTION public.stock_intake_expiration_on_lot_insert();

            CREATE FUNCTION public.revise_stock_intake_expiration() RETURNS trigger
            LANGUAGE plpgsql SET search_path = pg_catalog, public AS $expiration$
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW.expiration_revision <> 0 OR NEW.revised_expiration IS NOT NULL THEN
                        RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_expiration_revision';
                    END IF;
                    RETURN NEW;
                END IF;
                IF (to_jsonb(OLD) - 'revised_expiration' - 'expiration_revision')
                       IS DISTINCT FROM (to_jsonb(NEW) - 'revised_expiration' - 'expiration_revision')
                    OR NEW.expiration_revision <> OLD.expiration_revision + 1
                    OR NEW.revised_expiration IS NOT DISTINCT FROM
                       (CASE WHEN OLD.expiration_revision = 0 THEN OLD.expiration ELSE OLD.revised_expiration END)
                    OR (NEW.manufacturer_batch IS NOT NULL AND NEW.revised_expiration IS NULL) THEN
                    RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_expiration_revision';
                END IF;
                PERFORM 1 FROM public.inventory_lots
                    WHERE tenant_id = NEW.tenant_id AND source_intake_line_id = NEW.id
                    ORDER BY id FOR UPDATE NOWAIT;
                UPDATE public.inventory_lots SET expiration_date = NEW.revised_expiration
                    WHERE tenant_id = NEW.tenant_id AND source_intake_line_id = NEW.id
                      AND expiration_date IS DISTINCT FROM NEW.revised_expiration;
                RETURN NEW;
            END $expiration$;
            CREATE TRIGGER stock_intake_expiration_revision AFTER INSERT OR UPDATE ON public.stock_intake_lines
                FOR EACH ROW EXECUTE FUNCTION public.revise_stock_intake_expiration();

            CREATE FUNCTION public.require_stock_intake_expiration_audit() RETURNS trigger
            LANGUAGE plpgsql SET search_path = pg_catalog, public AS $expiration$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM public.audit_logs a
                    WHERE a.tenant_id = NEW.tenant_id AND a.entity_id = NEW.intake_id
                      AND a.action = 'stock_intake.expiration_revised' AND a.after_json->>'lineId' = NEW.id::text
                      AND a.after_json->>'revision' = NEW.expiration_revision::text
                      AND length(btrim(a.after_json->>'reason')) > 0
                      AND a.before_json ? 'expiration' AND a.after_json ? 'expiration'
                      AND (a.before_json->>'expiration')::date IS NOT DISTINCT FROM
                          (CASE WHEN OLD.expiration_revision = 0 THEN OLD.expiration ELSE OLD.revised_expiration END)
                      AND (a.after_json->>'expiration')::date IS NOT DISTINCT FROM NEW.revised_expiration
                ) THEN RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_expiration_audit'; END IF;
                RETURN NEW;
            END $expiration$;
            CREATE CONSTRAINT TRIGGER stock_intake_expiration_audit AFTER UPDATE ON public.stock_intake_lines
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.require_stock_intake_expiration_audit();
            REVOKE ALL ON FUNCTION public.stock_intake_expiration_on_lot_insert(), public.revise_stock_intake_expiration(),
                public.require_stock_intake_expiration_audit() FROM PUBLIC;

            CREATE FUNCTION public.verify_stock_intake_balance() RETURNS trigger
            LANGUAGE plpgsql SET search_path = pg_catalog, public AS $balance$
            DECLARE entry_id uuid;
            DECLARE lot_line_id uuid;
            BEGIN
                IF TG_TABLE_NAME = 'stock_intakes' THEN
                    entry_id := NEW.id;
                ELSIF TG_TABLE_NAME = 'stock_intake_lines' THEN
                    entry_id := NEW.intake_id;
                    lot_line_id := NEW.id;
                ELSIF TG_TABLE_NAME = 'inventory_lots' THEN
                    IF NEW.source_intake_line_id IS NULL OR NEW.source_transfer_lot_allocation_id IS NOT NULL THEN RETURN NEW; END IF;
                    lot_line_id := NEW.source_intake_line_id;
                    IF NOT EXISTS (SELECT 1 FROM public.stock_movements
                        WHERE tenant_id = NEW.tenant_id AND inventory_lot_id = NEW.id AND movement_type = 'intake') THEN
                        RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_allocation_movement';
                    END IF;
                ELSE
                    IF NEW.movement_type <> 'intake' THEN RETURN NEW; END IF;
                    SELECT source_intake_line_id INTO lot_line_id FROM public.inventory_lots
                        WHERE tenant_id = NEW.tenant_id AND id = NEW.inventory_lot_id AND source_transfer_lot_allocation_id IS NULL;
                    IF lot_line_id IS NULL THEN
                        RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_allocation_movement';
                    END IF;
                END IF;
                IF entry_id IS NOT NULL AND lot_line_id IS NULL AND NOT EXISTS (
                    SELECT 1 FROM public.stock_intake_lines WHERE tenant_id = NEW.tenant_id AND intake_id = entry_id) THEN
                    RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_has_lines';
                END IF;
                IF EXISTS (
                    SELECT 1
                    FROM public.stock_intake_lines line
                    JOIN public.stock_intakes intake ON intake.tenant_id = line.tenant_id AND intake.id = line.intake_id
                    JOIN public.business_products product ON product.tenant_id = line.tenant_id AND product.id = line.business_product_id
                    WHERE line.tenant_id = NEW.tenant_id
                      AND CASE WHEN lot_line_id IS NULL THEN line.intake_id = entry_id ELSE line.id = lot_line_id END
                      AND (
                        (intake.kind = 'purchase' AND line.cost IS NULL) OR
                        (product.product_type = 'medicine' AND (line.manufacturer_batch IS NULL OR line.expiration IS NULL)) OR
                        (product.product_type = 'retail' AND line.manufacturer_batch IS NOT NULL) OR
                        (COALESCE((
                            SELECT sum(move.quantity_delta_base) FROM public.inventory_lots lot
                            JOIN public.stock_movements move ON move.tenant_id = lot.tenant_id AND move.inventory_lot_id = lot.id
                            WHERE lot.tenant_id = line.tenant_id AND lot.source_intake_line_id = line.id AND move.movement_type = 'intake'
                          ), 0) <> CASE WHEN intake.version = 2 THEN line.quantity_base ELSE 0 END) OR
                        EXISTS (
                            SELECT 1 FROM public.inventory_lots lot
                            JOIN public.stock_movements move ON move.tenant_id = lot.tenant_id AND move.inventory_lot_id = lot.id
                            WHERE lot.tenant_id = line.tenant_id AND lot.source_intake_line_id = line.id AND move.movement_type = 'intake'
                          AND (lot.batch_number IS DISTINCT FROM line.manufacturer_batch OR lot.expiration_date IS DISTINCT FROM
                            CASE WHEN line.expiration_revision = 0 THEN line.expiration ELSE line.revised_expiration END
                                OR move.occurred_at IS DISTINCT FROM intake.distributed_at OR move.actor_id IS DISTINCT FROM intake.distributed_by)
                        )
                      )
                ) THEN RAISE check_violation USING CONSTRAINT = 'ck_stock_intake_allocation_balance'; END IF;
                RETURN NEW;
            END $balance$;
            CREATE CONSTRAINT TRIGGER stock_intake_balance AFTER INSERT OR UPDATE ON public.stock_intakes
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.verify_stock_intake_balance();
            CREATE CONSTRAINT TRIGGER stock_intake_line_balance AFTER INSERT ON public.stock_intake_lines
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.verify_stock_intake_balance();
            CREATE CONSTRAINT TRIGGER stock_intake_lot_balance AFTER INSERT ON public.inventory_lots
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.verify_stock_intake_balance();
            CREATE CONSTRAINT TRIGGER stock_intake_movement_balance AFTER INSERT ON public.stock_movements
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.verify_stock_intake_balance();
            REVOKE ALL ON FUNCTION public.guard_stock_intake_update(), public.guard_stock_intake_origin(), public.verify_stock_intake_balance() FROM PUBLIC;
            """);

        migrationBuilder.AddForeignKey(
            name: "FK_transfer_lot_allocations_stock_intake_lines_tenant_id_busin~",
            table: "transfer_lot_allocations",
            columns: TenantIdBusinessProductIdSourceIntakeLineIdColumns,
            principalTable: "stock_intake_lines",
            principalColumns: TenantIdBusinessProductIdIdColumns,
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserve custody allocations and receipts in a reviewed restore.");
}
