using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Modules.Inventory.Persistence.Migrations;

/// <inheritdoc />
public partial class AddInventoryOpeningDocuments : Migration
{
    private static readonly string[] TenantDestinationBranchProductIdColumns = ["tenant_id", "destination_branch_id", "business_product_id", "id"];
    private static readonly string[] TenantIdColumns = ["tenant_id", "id"];
    private static readonly string[] TenantBranchIdColumns = ["tenant_id", "branch_id", "id"];
    private static readonly string[] TenantSourceLotSourceBranchProductColumns = ["tenant_id", "source_inventory_lot_id", "source_branch_id", "business_product_id"];
    private static readonly string[] TenantLotBranchProductColumns = ["tenant_id", "inventory_lot_id", "branch_id", "business_product_id"];
    private static readonly string[] TenantLotColumns = ["tenant_id", "inventory_lot_id"];
    private static readonly string[] TenantBranchProductAllocationColumns = ["tenant_id", "branch_id", "business_product_id", "source_transfer_lot_allocation_id"];
    private static readonly string[] TenantProductOpeningLineColumns = ["tenant_id", "business_product_id", "source_opening_line_id"];
    private static readonly string[] TenantOpeningLineColumns = ["tenant_id", "source_opening_line_id"];
    private static readonly string[] TenantBranchOpeningColumns = ["tenant_id", "branch_id", "opening_id"];
    private static readonly string[] TenantBranchReferenceColumns = ["tenant_id", "branch_id", "reference"];
    private static readonly string[] TenantProductIdColumns = ["tenant_id", "business_product_id", "id"];
    private static readonly string[] TenantIdBranchProductColumns = ["tenant_id", "id", "branch_id", "business_product_id"];
    private static readonly string[] TenantDestinationBranchProductPurchaseLineIdColumns = ["tenant_id", "destination_branch_id", "business_product_id", "source_purchase_line_id", "id"];
    private static readonly string[] TenantIdBranchProductPurchaseLineColumns = ["tenant_id", "id", "branch_id", "business_product_id", "source_purchase_line_id"];
    private static readonly string[] TenantSourceLotSourceBranchProductPurchaseLineColumns = ["tenant_id", "source_inventory_lot_id", "source_branch_id", "business_product_id", "source_purchase_line_id"];
    private static readonly string[] TenantLotBranchProductPurchaseLineColumns = ["tenant_id", "inventory_lot_id", "branch_id", "business_product_id", "source_purchase_line_id"];
    private static readonly string[] TenantBranchProductPurchaseLineAllocationColumns = ["tenant_id", "branch_id", "business_product_id", "source_purchase_line_id", "source_transfer_lot_allocation_id"];
    private static readonly string[] TenantProductColumns = ["tenant_id", "business_product_id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_inventory_lots_transfer_lot_allocations_tenant_id_branch_id~",
            table: "inventory_lots");

        migrationBuilder.DropForeignKey(
            name: "FK_stock_movements_inventory_lots_tenant_id_inventory_lot_id_~1",
            table: "stock_movements");

        migrationBuilder.DropForeignKey(
            name: "FK_transfer_lot_allocations_inventory_lots_tenant_id_source_in~",
            table: "transfer_lot_allocations");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_transfer_lot_allocations_tenant_id_destination_branch_id_bu~",
            table: "transfer_lot_allocations");

        migrationBuilder.DropIndex(
            name: "IX_transfer_lot_allocations_tenant_id_source_inventory_lot_id_~",
            table: "transfer_lot_allocations");

        migrationBuilder.DropIndex(
            name: "IX_stock_movements_tenant_id_inventory_lot_id_branch_id_busine~",
            table: "stock_movements");

        migrationBuilder.DropCheckConstraint(
            name: "ck_stock_movements_delta",
            table: "stock_movements");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_inventory_lots_tenant_id_id_branch_id_business_product_id_s~",
            table: "inventory_lots");

        migrationBuilder.DropIndex(
            name: "IX_inventory_lots_tenant_id_branch_id_business_product_id_sour~",
            table: "inventory_lots");

        migrationBuilder.DropIndex(
            name: "IX_inventory_lots_tenant_id_business_product_id",
            table: "inventory_lots");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.AlterColumn<Guid>(
            name: "source_purchase_line_id",
            table: "transfer_lot_allocations",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<Guid>(
            name: "source_opening_line_id",
            table: "transfer_lot_allocations",
            type: "uuid",
            nullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "source_purchase_line_id",
            table: "inventory_lots",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<Guid>(
            name: "source_opening_line_id",
            table: "inventory_lots",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddUniqueConstraint(
            name: "AK_transfer_lot_allocations_tenant_id_destination_branch_id_bu~",
            table: "transfer_lot_allocations",
            columns: TenantDestinationBranchProductIdColumns);

        migrationBuilder.CreateTable(
            name: "inventory_openings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                reference = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_inventory_openings", x => x.id);
                table.UniqueConstraint("AK_inventory_openings_tenant_id_branch_id_id", x => new { x.tenant_id, x.branch_id, x.id });
                table.CheckConstraint("ck_inventory_openings_reference", "reference ~ '[^[:space:]]' AND reference = btrim(reference)");
                table.ForeignKey(
                    name: "FK_inventory_openings_branches_tenant_id_branch_id",
                    columns: x => new { x.tenant_id, x.branch_id },
                    principalTable: "branches",
                    principalColumns: TenantIdColumns,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_inventory_openings_users_actor_id",
                    column: x => x.actor_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "inventory_opening_lines",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                branch_id = table.Column<Guid>(type: "uuid", nullable: false),
                opening_id = table.Column<Guid>(type: "uuid", nullable: false),
                business_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                quantity_base = table.Column<decimal>(type: "numeric", nullable: false),
                unit_cost_base = table.Column<decimal>(type: "numeric", nullable: false),
                batch_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                expiration_date = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_inventory_opening_lines", x => x.id);
                table.UniqueConstraint("AK_inventory_opening_lines_tenant_id_business_product_id_id", x => new { x.tenant_id, x.business_product_id, x.id });
                table.CheckConstraint("ck_inventory_opening_lines_exact", "quantity_base > 0 AND quantity_base < 10000000000000000 AND round(quantity_base, 12) = quantity_base AND unit_cost_base >= 0 AND unit_cost_base < 100000000000000 AND round(unit_cost_base, 4) = unit_cost_base AND (batch_number IS NULL OR batch_number ~ '[^[:space:]]')");
                table.ForeignKey(
                    name: "FK_inventory_opening_lines_business_products_tenant_id_busines~",
                    columns: x => new { x.tenant_id, x.business_product_id },
                    principalTable: "business_products",
                    principalColumns: TenantIdColumns,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_inventory_opening_lines_inventory_openings_tenant_id_branch~",
                    columns: x => new { x.tenant_id, x.branch_id, x.opening_id },
                    principalTable: "inventory_openings",
                    principalColumns: TenantBranchIdColumns,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_transfer_lot_allocations_tenant_id_source_inventory_lot_id_~",
            table: "transfer_lot_allocations",
            columns: TenantSourceLotSourceBranchProductColumns);

        migrationBuilder.AddCheckConstraint(
            name: "ck_transfer_lot_allocations_origin",
            table: "transfer_lot_allocations",
            sql: "num_nonnulls(source_purchase_line_id, source_opening_line_id) = 1");

        migrationBuilder.CreateIndex(
            name: "IX_stock_movements_tenant_id_inventory_lot_id_branch_id_busine~",
            table: "stock_movements",
            columns: TenantLotBranchProductColumns);

        migrationBuilder.CreateIndex(
            name: "ux_stock_movements_opening_lot",
            table: "stock_movements",
            columns: TenantLotColumns,
            unique: true,
            filter: "movement_type = 'opening'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_stock_movements_delta",
            table: "stock_movements",
            sql: "(movement_type = 'opening' AND quantity_delta_base > 0 AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'purchase_receipt' AND quantity_delta_base > 0 AND source_purchase_line_id IS NOT NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'adjustment' AND quantity_delta_base <> 0 AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason ~ '[^[:space:]]' AND reason = btrim(reason) AND reason IS NOT NULL) OR (movement_type = 'sale' AND quantity_delta_base < 0 AND source_sale_line_id IS NOT NULL AND source_purchase_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'sale_reversal' AND quantity_delta_base > 0 AND source_sale_line_id IS NOT NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NOT NULL AND reverses_stock_movement_id <> id AND source_purchase_line_id IS NULL AND reason IS NULL) OR (movement_type IN ('transfer_dispatch','transfer_receipt') AND source_transfer_lot_allocation_id IS NOT NULL AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL AND ((movement_type = 'transfer_dispatch' AND quantity_delta_base < 0) OR (movement_type = 'transfer_receipt' AND quantity_delta_base > 0)))");

        migrationBuilder.CreateIndex(
            name: "IX_inventory_lots_tenant_id_branch_id_business_product_id_sour~",
            table: "inventory_lots",
            columns: TenantBranchProductAllocationColumns);

        migrationBuilder.CreateIndex(
            name: "IX_inventory_lots_tenant_id_business_product_id_source_opening~",
            table: "inventory_lots",
            columns: TenantProductOpeningLineColumns);

        migrationBuilder.CreateIndex(
            name: "IX_inventory_lots_tenant_id_source_opening_line_id",
            table: "inventory_lots",
            columns: TenantOpeningLineColumns,
            unique: true,
            filter: "source_opening_line_id IS NOT NULL AND source_transfer_lot_allocation_id IS NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_inventory_lots_origin",
            table: "inventory_lots",
            sql: "num_nonnulls(source_purchase_line_id, source_opening_line_id) = 1");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\n(entity_type = 'legal_entity' AND action = 'legal_entity.created') OR\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed')) OR\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated')) OR\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\n(entity_type = 'purchase' AND action = 'purchase.confirmed') OR\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\n(entity_type = 'inventory_opening' AND action = 'inventory.opened') OR\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");

        migrationBuilder.CreateIndex(
            name: "IX_inventory_opening_lines_tenant_id_branch_id_opening_id",
            table: "inventory_opening_lines",
            columns: TenantBranchOpeningColumns);

        migrationBuilder.CreateIndex(
            name: "IX_inventory_openings_actor_id",
            table: "inventory_openings",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "IX_inventory_openings_tenant_id_branch_id_reference",
            table: "inventory_openings",
            columns: TenantBranchReferenceColumns,
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_inventory_lots_inventory_opening_lines_tenant_id_business_p~",
            table: "inventory_lots",
            columns: TenantProductOpeningLineColumns,
            principalTable: "inventory_opening_lines",
            principalColumns: TenantProductIdColumns,
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_inventory_lots_transfer_lot_allocations_tenant_id_branch_id~",
            table: "inventory_lots",
            columns: TenantBranchProductAllocationColumns,
            principalTable: "transfer_lot_allocations",
            principalColumns: TenantDestinationBranchProductIdColumns,
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_transfer_lot_allocations_inventory_lots_tenant_id_source_in~",
            table: "transfer_lot_allocations",
            columns: TenantSourceLotSourceBranchProductColumns,
            principalTable: "inventory_lots",
            principalColumns: TenantIdBranchProductColumns,
            onDelete: ReferentialAction.Restrict);

        // The nullable origins need SQL keys because EF alternate keys require non-null CLR values.
        migrationBuilder.Sql("""
            ALTER TABLE public.inventory_lots ADD CONSTRAINT uq_lot_purchase_origin
                UNIQUE (tenant_id,id,branch_id,business_product_id,source_purchase_line_id),
                ADD CONSTRAINT uq_lot_opening_origin UNIQUE (tenant_id,id,branch_id,business_product_id,source_opening_line_id);
            ALTER TABLE public.transfer_lot_allocations ADD CONSTRAINT uq_allocation_purchase_origin
                UNIQUE (tenant_id,destination_branch_id,business_product_id,source_purchase_line_id,id),
                ADD CONSTRAINT uq_allocation_opening_origin UNIQUE (tenant_id,destination_branch_id,business_product_id,source_opening_line_id,id),
                ADD CONSTRAINT fk_allocation_purchase_origin FOREIGN KEY (tenant_id,source_inventory_lot_id,source_branch_id,business_product_id,source_purchase_line_id)
                    REFERENCES public.inventory_lots (tenant_id,id,branch_id,business_product_id,source_purchase_line_id) ON DELETE RESTRICT,
                ADD CONSTRAINT fk_allocation_opening_origin FOREIGN KEY (tenant_id,source_inventory_lot_id,source_branch_id,business_product_id,source_opening_line_id)
                    REFERENCES public.inventory_lots (tenant_id,id,branch_id,business_product_id,source_opening_line_id) ON DELETE RESTRICT;
            ALTER TABLE public.inventory_lots
                ADD CONSTRAINT fk_received_purchase_origin FOREIGN KEY (tenant_id,branch_id,business_product_id,source_purchase_line_id,source_transfer_lot_allocation_id)
                    REFERENCES public.transfer_lot_allocations (tenant_id,destination_branch_id,business_product_id,source_purchase_line_id,id) ON DELETE RESTRICT,
                ADD CONSTRAINT fk_received_opening_origin FOREIGN KEY (tenant_id,branch_id,business_product_id,source_opening_line_id,source_transfer_lot_allocation_id)
                    REFERENCES public.transfer_lot_allocations (tenant_id,destination_branch_id,business_product_id,source_opening_line_id,id) ON DELETE RESTRICT;
            ALTER TABLE public.stock_movements ADD CONSTRAINT fk_stock_purchase_origin
                FOREIGN KEY (tenant_id,inventory_lot_id,branch_id,business_product_id,source_purchase_line_id)
                REFERENCES public.inventory_lots (tenant_id,id,branch_id,business_product_id,source_purchase_line_id) ON DELETE RESTRICT;

            ALTER TABLE public.inventory_openings ENABLE ROW LEVEL SECURITY;
            ALTER TABLE public.inventory_openings FORCE ROW LEVEL SECURITY;
            CREATE POLICY inventory_openings_tenant ON public.inventory_openings
                USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
            ALTER TABLE public.inventory_opening_lines ENABLE ROW LEVEL SECURITY;
            ALTER TABLE public.inventory_opening_lines FORCE ROW LEVEL SECURITY;
            CREATE POLICY inventory_opening_lines_tenant ON public.inventory_opening_lines
                USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);

            CREATE FUNCTION public.refuse_inventory_opening_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Opening history is immutable' USING ERRCODE = '55000';
            END $$;
            CREATE TRIGGER inventory_openings_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON public.inventory_openings
                FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_inventory_opening_history_change();
            CREATE TRIGGER inventory_opening_lines_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON public.inventory_opening_lines
                FOR EACH STATEMENT EXECUTE FUNCTION public.refuse_inventory_opening_history_change();

            CREATE FUNCTION public.verify_inventory_opening_line() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM public.inventory_lots l
                    JOIN public.stock_movements m ON m.tenant_id=l.tenant_id AND m.inventory_lot_id=l.id
                    JOIN public.inventory_openings d ON d.tenant_id=NEW.tenant_id AND d.id=NEW.opening_id
                    WHERE l.tenant_id=NEW.tenant_id AND l.source_opening_line_id=NEW.id
                      AND l.branch_id=NEW.branch_id AND l.source_transfer_lot_allocation_id IS NULL
                      AND l.batch_number IS NOT DISTINCT FROM NEW.batch_number
                      AND l.expiration_date IS NOT DISTINCT FROM NEW.expiration_date
                      AND m.movement_type='opening' AND m.quantity_delta_base=NEW.quantity_base AND m.actor_id=d.actor_id)
                THEN RAISE EXCEPTION 'Opening line requires its original lot and movement' USING ERRCODE = '23514';
                END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER inventory_opening_line_posted AFTER INSERT ON public.inventory_opening_lines
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.verify_inventory_opening_line();

            CREATE FUNCTION public.verify_inventory_opening_document() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM public.inventory_opening_lines l WHERE l.tenant_id=NEW.tenant_id AND l.opening_id=NEW.id)
                    OR (SELECT count(*) FROM public.audit_logs a WHERE a.tenant_id=NEW.tenant_id AND a.entity_id=NEW.id
                        AND a.actor_id=NEW.actor_id AND a.action='inventory.opened') <> 1
                THEN RAISE EXCEPTION 'Opening document requires lines and one audit' USING ERRCODE = '23514';
                END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER inventory_opening_document_posted AFTER INSERT ON public.inventory_openings
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.verify_inventory_opening_document();

            CREATE FUNCTION public.guard_inventory_opening_lot() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF OLD.source_opening_line_id IS DISTINCT FROM NEW.source_opening_line_id OR
                    (OLD.source_opening_line_id IS NOT NULL AND
                     (to_jsonb(OLD) - 'quantity_available_base') <> (to_jsonb(NEW) - 'quantity_available_base'))
                THEN RAISE EXCEPTION 'Opening lot provenance is immutable' USING ERRCODE = '55000';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER inventory_opening_lot_immutable BEFORE UPDATE ON public.inventory_lots
                FOR EACH ROW EXECUTE FUNCTION public.guard_inventory_opening_lot();

            CREATE FUNCTION public.guard_inventory_opening_movement() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.movement_type = 'opening' AND NOT EXISTS (SELECT 1 FROM public.inventory_lots l
                    WHERE l.tenant_id=NEW.tenant_id AND l.id=NEW.inventory_lot_id
                      AND l.source_opening_line_id IS NOT NULL AND l.source_transfer_lot_allocation_id IS NULL)
                THEN RAISE EXCEPTION 'Opening movement requires an original opening lot' USING ERRCODE = '23514';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER inventory_opening_movement_origin BEFORE INSERT ON public.stock_movements
                FOR EACH ROW EXECUTE FUNCTION public.guard_inventory_opening_movement();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            SET LOCAL row_security = off;
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM public.inventory_openings) THEN
                    RAISE EXCEPTION 'Downgrade would invalidate inventory opening history' USING ERRCODE = '55000';
                END IF;
            END $$;
            DROP TRIGGER inventory_opening_movement_origin ON public.stock_movements;
            DROP FUNCTION public.guard_inventory_opening_movement();
            DROP TRIGGER inventory_opening_lot_immutable ON public.inventory_lots;
            DROP FUNCTION public.guard_inventory_opening_lot();
            DROP TRIGGER inventory_opening_document_posted ON public.inventory_openings;
            DROP FUNCTION public.verify_inventory_opening_document();
            DROP TRIGGER inventory_opening_line_posted ON public.inventory_opening_lines;
            DROP FUNCTION public.verify_inventory_opening_line();
            DROP TRIGGER inventory_opening_lines_immutable ON public.inventory_opening_lines;
            DROP TRIGGER inventory_openings_immutable ON public.inventory_openings;
            DROP FUNCTION public.refuse_inventory_opening_history_change();

            ALTER TABLE public.stock_movements DROP CONSTRAINT fk_stock_purchase_origin;
            ALTER TABLE public.inventory_lots DROP CONSTRAINT fk_received_purchase_origin, DROP CONSTRAINT fk_received_opening_origin;
            ALTER TABLE public.transfer_lot_allocations DROP CONSTRAINT fk_allocation_purchase_origin, DROP CONSTRAINT fk_allocation_opening_origin,
                DROP CONSTRAINT uq_allocation_purchase_origin, DROP CONSTRAINT uq_allocation_opening_origin;
            ALTER TABLE public.inventory_lots DROP CONSTRAINT uq_lot_purchase_origin, DROP CONSTRAINT uq_lot_opening_origin;
            """);

        migrationBuilder.DropForeignKey(
            name: "FK_inventory_lots_inventory_opening_lines_tenant_id_business_p~",
            table: "inventory_lots");

        migrationBuilder.DropForeignKey(
            name: "FK_inventory_lots_transfer_lot_allocations_tenant_id_branch_id~",
            table: "inventory_lots");

        migrationBuilder.DropForeignKey(
            name: "FK_transfer_lot_allocations_inventory_lots_tenant_id_source_in~",
            table: "transfer_lot_allocations");

        migrationBuilder.DropTable(
            name: "inventory_opening_lines");

        migrationBuilder.DropTable(
            name: "inventory_openings");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_transfer_lot_allocations_tenant_id_destination_branch_id_bu~",
            table: "transfer_lot_allocations");

        migrationBuilder.DropIndex(
            name: "IX_transfer_lot_allocations_tenant_id_source_inventory_lot_id_~",
            table: "transfer_lot_allocations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_transfer_lot_allocations_origin",
            table: "transfer_lot_allocations");

        migrationBuilder.DropIndex(
            name: "IX_stock_movements_tenant_id_inventory_lot_id_branch_id_busine~",
            table: "stock_movements");

        migrationBuilder.DropIndex(
            name: "ux_stock_movements_opening_lot",
            table: "stock_movements");

        migrationBuilder.DropCheckConstraint(
            name: "ck_stock_movements_delta",
            table: "stock_movements");

        migrationBuilder.DropIndex(
            name: "IX_inventory_lots_tenant_id_branch_id_business_product_id_sour~",
            table: "inventory_lots");

        migrationBuilder.DropIndex(
            name: "IX_inventory_lots_tenant_id_business_product_id_source_opening~",
            table: "inventory_lots");

        migrationBuilder.DropIndex(
            name: "IX_inventory_lots_tenant_id_source_opening_line_id",
            table: "inventory_lots");

        migrationBuilder.DropCheckConstraint(
            name: "ck_inventory_lots_origin",
            table: "inventory_lots");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs");

        migrationBuilder.DropColumn(
            name: "source_opening_line_id",
            table: "transfer_lot_allocations");

        migrationBuilder.DropColumn(
            name: "source_opening_line_id",
            table: "inventory_lots");

        migrationBuilder.AlterColumn<Guid>(
            name: "source_purchase_line_id",
            table: "transfer_lot_allocations",
            type: "uuid",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AlterColumn<Guid>(
            name: "source_purchase_line_id",
            table: "inventory_lots",
            type: "uuid",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AddUniqueConstraint(
            name: "AK_transfer_lot_allocations_tenant_id_destination_branch_id_bu~",
            table: "transfer_lot_allocations",
            columns: TenantDestinationBranchProductPurchaseLineIdColumns);

        migrationBuilder.AddUniqueConstraint(
            name: "AK_inventory_lots_tenant_id_id_branch_id_business_product_id_s~",
            table: "inventory_lots",
            columns: TenantIdBranchProductPurchaseLineColumns);

        migrationBuilder.CreateIndex(
            name: "IX_transfer_lot_allocations_tenant_id_source_inventory_lot_id_~",
            table: "transfer_lot_allocations",
            columns: TenantSourceLotSourceBranchProductPurchaseLineColumns);

        migrationBuilder.CreateIndex(
            name: "IX_stock_movements_tenant_id_inventory_lot_id_branch_id_busine~",
            table: "stock_movements",
            columns: TenantLotBranchProductPurchaseLineColumns);

        migrationBuilder.AddCheckConstraint(
            name: "ck_stock_movements_delta",
            table: "stock_movements",
            sql: "(movement_type = 'purchase_receipt' AND quantity_delta_base > 0 AND source_purchase_line_id IS NOT NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'adjustment' AND quantity_delta_base <> 0 AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason ~ '[^[:space:]]' AND reason = btrim(reason) AND reason IS NOT NULL) OR (movement_type = 'sale' AND quantity_delta_base < 0 AND source_sale_line_id IS NOT NULL AND source_purchase_line_id IS NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL) OR (movement_type = 'sale_reversal' AND quantity_delta_base > 0 AND source_sale_line_id IS NOT NULL AND source_transfer_lot_allocation_id IS NULL AND reverses_stock_movement_id IS NOT NULL AND reverses_stock_movement_id <> id AND source_purchase_line_id IS NULL AND reason IS NULL) OR (movement_type IN ('transfer_dispatch','transfer_receipt') AND source_transfer_lot_allocation_id IS NOT NULL AND source_purchase_line_id IS NULL AND source_sale_line_id IS NULL AND reverses_stock_movement_id IS NULL AND reason IS NULL AND ((movement_type = 'transfer_dispatch' AND quantity_delta_base < 0) OR (movement_type = 'transfer_receipt' AND quantity_delta_base > 0)))");

        migrationBuilder.CreateIndex(
            name: "IX_inventory_lots_tenant_id_branch_id_business_product_id_sour~",
            table: "inventory_lots",
            columns: TenantBranchProductPurchaseLineAllocationColumns);

        migrationBuilder.CreateIndex(
            name: "IX_inventory_lots_tenant_id_business_product_id",
            table: "inventory_lots",
            columns: TenantProductColumns);

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_logs_codes",
            table: "audit_logs",
            sql: "(entity_type = 'electronic_series' AND action = 'cpe.series_configured') OR\r\n(entity_type = 'electronic_document' AND action IN ('cpe.requested','cpe.reviewed','cpe.delivery_changed')) OR\r\n(entity_type = 'supplier_ubl_import' AND action IN ('supplier_ubl.imported','supplier_ubl.reviewed','supplier_ubl.rejected','supplier_ubl.converted','supplier_ubl.file_rejected')) OR\r\n(entity_type = 'tenant' AND action IN ('tenant.created', 'tenant.purge_requested')) OR\r\n(entity_type = 'initial_owner_invitation' AND action IN ('initial_owner.invited', 'initial_owner.claimed', 'initial_owner.revoked')) OR\r\n(entity_type = 'license' AND action IN ('license.renewed', 'license.suspended', 'license.reactivated')) OR\r\n(entity_type = 'legal_entity' AND action = 'legal_entity.created') OR\r\n(entity_type = 'branch' AND action IN ('branch.created', 'branch.main_hub_changed')) OR\r\n(entity_type = 'membership' AND action IN ('membership.created', 'membership.branches_replaced', 'membership.schedule_replaced', 'membership.deactivated')) OR\r\n(entity_type = 'employee_invitation' AND action IN ('employee_invitation.created','employee_invitation.accepted','employee_invitation.approved','employee_invitation.revoked')) OR\r\n(entity_type = 'business_product' AND action IN ('business_product.data_corrected', 'business_product.created', 'business_product.price_changed', 'business_product.status_changed', 'business_product.units_changed')) OR\r\n(entity_type = 'purchase' AND action = 'purchase.confirmed') OR\r\n(entity_type = 'inventory_lot' AND action = 'inventory.adjusted') OR\r\n(entity_type = 'import_job' AND action IN ('catalog.products_imported', 'catalog.product_import_interrupted')) OR\r\n(entity_type = 'cash_session' AND action IN ('cash_session.opened', 'cash_session.closed')) OR\r\n(entity_type = 'sale' AND action IN ('sale.confirmed', 'sale.voided')) OR\r\n(entity_type = 'transfer' AND action IN ('transfer.requested', 'transfer.approved', 'transfer.dispatched', 'transfer.received', 'transfer.cancelled')) OR\r\n(entity_type = 'cash_transfer' AND action IN ('cash_transfer.dispatched', 'cash_transfer.received')) OR\r\n(entity_type = 'tenant_commission_settings' AND action = 'commissions.settings_changed') OR\r\n(entity_type = 'commission_rule' AND action IN ('commission_rule.created', 'commission_rule.deactivated')) OR\r\n(entity_type = 'branch_stock_threshold' AND action = 'stock_threshold.changed') OR\r\n(entity_type = 'sync_device' AND action IN ('sync_device.registered', 'sync_device.revoked')) OR\r\n(entity_type = 'offline_sale_conflict' AND action = 'offline_sale_conflict.resolved')");

        migrationBuilder.AddForeignKey(
            name: "FK_inventory_lots_transfer_lot_allocations_tenant_id_branch_id~",
            table: "inventory_lots",
            columns: TenantBranchProductPurchaseLineAllocationColumns,
            principalTable: "transfer_lot_allocations",
            principalColumns: TenantDestinationBranchProductPurchaseLineIdColumns,
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_stock_movements_inventory_lots_tenant_id_inventory_lot_id_~1",
            table: "stock_movements",
            columns: TenantLotBranchProductPurchaseLineColumns,
            principalTable: "inventory_lots",
            principalColumns: TenantIdBranchProductPurchaseLineColumns,
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_transfer_lot_allocations_inventory_lots_tenant_id_source_in~",
            table: "transfer_lot_allocations",
            columns: TenantSourceLotSourceBranchProductPurchaseLineColumns,
            principalTable: "inventory_lots",
            principalColumns: TenantIdBranchProductPurchaseLineColumns,
            onDelete: ReferentialAction.Restrict);
    }
}
