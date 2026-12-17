using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class ReservePurchaseDistribution : Migration
{
    private static readonly string[] ColumnsTenantIdId = ["tenant_id", "id"];
    private static readonly string[] ColumnsTenantIdTransferIdBusinessProductIdId = ["tenant_id", "transfer_id", "business_product_id", "id"];
    private static readonly string[] ColumnsTenantIdInventoryLotId = ["tenant_id", "inventory_lot_id"];
    private static readonly string[] ColumnsTenantIdPurchaseId = ["tenant_id", "purchase_id"];
    private static readonly string[] ColumnsTenantIdTransferIdBusinessProductIdTransferLineId = ["tenant_id", "transfer_id", "business_product_id", "transfer_line_id"];
    private static readonly string[] ColumnsTenantIdTransferIdTransferLineIdInventoryLotId = ["tenant_id", "transfer_id", "transfer_line_id", "inventory_lot_id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "reserved_quantity_base",
            table: "inventory_lots",
            type: "numeric",
            nullable: false,
            defaultValue: 0m);

        migrationBuilder.CreateTable(
            name: "purchase_transfer_reservations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                purchase_id = table.Column<Guid>(type: "uuid", nullable: false),
                transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                transfer_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                business_product_id = table.Column<Guid>(type: "uuid", nullable: false),
                inventory_lot_id = table.Column<Guid>(type: "uuid", nullable: false),
                quantity_base = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_purchase_transfer_reservations", x => x.id);
                table.CheckConstraint("ck_purchase_transfer_reservation_quantity", "quantity_base > 0 AND quantity_base <= 9999999999999999.999999999999");
                table.ForeignKey(
                    name: "FK_purchase_transfer_reservations_inventory_lots_tenant_id_inv~",
                    columns: x => new { x.tenant_id, x.inventory_lot_id },
                    principalTable: "inventory_lots",
                    principalColumns: ColumnsTenantIdId,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_purchase_transfer_reservations_purchases_tenant_id_purchase~",
                    columns: x => new { x.tenant_id, x.purchase_id },
                    principalTable: "purchases",
                    principalColumns: ColumnsTenantIdId,
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_purchase_transfer_reservations_transfer_lines_tenant_id_tra~",
                    columns: x => new { x.tenant_id, x.transfer_id, x.business_product_id, x.transfer_line_id },
                    principalTable: "transfer_lines",
                    principalColumns: ColumnsTenantIdTransferIdBusinessProductIdId,
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddCheckConstraint(
            name: "ck_inventory_lots_reserved",
            table: "inventory_lots",
            sql: "reserved_quantity_base >= 0 AND reserved_quantity_base <= quantity_available_base");

        migrationBuilder.CreateIndex(
            name: "IX_purchase_transfer_reservations_tenant_id_inventory_lot_id",
            table: "purchase_transfer_reservations",
            columns: ColumnsTenantIdInventoryLotId);

        migrationBuilder.CreateIndex(
            name: "IX_purchase_transfer_reservations_tenant_id_purchase_id",
            table: "purchase_transfer_reservations",
            columns: ColumnsTenantIdPurchaseId);

        migrationBuilder.CreateIndex(
            name: "IX_purchase_transfer_reservations_tenant_id_transfer_id_busine~",
            table: "purchase_transfer_reservations",
            columns: ColumnsTenantIdTransferIdBusinessProductIdTransferLineId);

        migrationBuilder.CreateIndex(
            name: "IX_purchase_transfer_reservations_tenant_id_transfer_id_transf~",
            table: "purchase_transfer_reservations",
            columns: ColumnsTenantIdTransferIdTransferLineIdInventoryLotId,
            unique: true);
        migrationBuilder.Sql("""
            ALTER TABLE public.purchase_transfer_reservations ENABLE ROW LEVEL SECURITY;
            ALTER TABLE public.purchase_transfer_reservations FORCE ROW LEVEL SECURITY;
            CREATE POLICY purchase_transfer_reservations_tenant ON public.purchase_transfer_reservations
                USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
                WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'medipos_runtime') THEN
                    GRANT SELECT, INSERT ON public.purchase_transfer_reservations TO medipos_runtime;
                    GRANT UPDATE (reserved_quantity_base) ON public.inventory_lots TO medipos_runtime;
                END IF;
            END $$;
            CREATE FUNCTION public.check_purchase_reservation_source() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM public.inventory_lots l
                    JOIN public.purchase_lines pl ON pl.tenant_id = l.tenant_id AND pl.id = l.source_purchase_line_id
                    JOIN public.purchases p ON p.tenant_id = pl.tenant_id AND p.id = pl.purchase_id
                    JOIN public.transfers t ON t.tenant_id = p.tenant_id AND t.id = NEW.transfer_id
                    WHERE l.tenant_id = NEW.tenant_id AND l.id = NEW.inventory_lot_id AND p.id = NEW.purchase_id
                        AND l.source_transfer_lot_allocation_id IS NULL AND l.business_product_id = NEW.business_product_id
                        AND l.branch_id = p.branch_id AND p.branch_id = t.source_branch_id AND p.status = 'confirmed' AND t.status = 'requested'
                ) THEN RAISE EXCEPTION 'Reservation requires the original purchase lot' USING ERRCODE = '23514'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER purchase_reservation_source BEFORE INSERT ON public.purchase_transfer_reservations
                FOR EACH ROW EXECUTE FUNCTION public.check_purchase_reservation_source();
            CREATE FUNCTION public.require_purchase_reservation_total(target_tenant uuid, target_lot uuid) RETURNS void
            LANGUAGE plpgsql SET search_path = pg_catalog AS $$
            DECLARE actual numeric; expected numeric;
            BEGIN
                SELECT reserved_quantity_base INTO STRICT actual FROM public.inventory_lots
                    WHERE tenant_id = target_tenant AND id = target_lot;
                SELECT COALESCE(SUM(r.quantity_base), 0) INTO expected FROM public.purchase_transfer_reservations r
                    JOIN public.transfers t ON t.tenant_id = r.tenant_id AND t.id = r.transfer_id
                    WHERE r.tenant_id = target_tenant AND r.inventory_lot_id = target_lot AND t.status IN ('requested', 'approved');
                IF actual <> expected THEN RAISE EXCEPTION 'Reserved lot balance differs from pending transfers' USING ERRCODE = '23514'; END IF;
            END $$;
            CREATE FUNCTION public.check_purchase_reservation_total() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog AS $$
            DECLARE lot_id uuid;
            BEGIN
                IF TG_TABLE_NAME = 'inventory_lots' THEN
                    PERFORM public.require_purchase_reservation_total(NEW.tenant_id, NEW.id);
                ELSIF TG_TABLE_NAME = 'purchase_transfer_reservations' THEN
                    PERFORM public.require_purchase_reservation_total(NEW.tenant_id, NEW.inventory_lot_id);
                ELSE
                    FOR lot_id IN SELECT DISTINCT r.inventory_lot_id FROM public.purchase_transfer_reservations r
                        WHERE r.tenant_id = NEW.tenant_id AND r.transfer_id = NEW.id LOOP
                        PERFORM public.require_purchase_reservation_total(NEW.tenant_id, lot_id);
                    END LOOP;
                END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER purchase_reservation_balance_added AFTER INSERT ON public.purchase_transfer_reservations
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.check_purchase_reservation_total();
            CREATE CONSTRAINT TRIGGER purchase_reservation_balance_lot AFTER UPDATE OF reserved_quantity_base ON public.inventory_lots
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.check_purchase_reservation_total();
            CREATE CONSTRAINT TRIGGER purchase_reservation_balance_transfer AFTER UPDATE OF status ON public.transfers
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION public.check_purchase_reservation_total();
            """);
        migrationBuilder.Sql(UpdateCatalogProjection);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(RestoreCatalogProjection);
        migrationBuilder.Sql("""
            DROP TRIGGER purchase_reservation_balance_transfer ON public.transfers;
            DROP TRIGGER purchase_reservation_balance_lot ON public.inventory_lots;
            DROP TRIGGER purchase_reservation_balance_added ON public.purchase_transfer_reservations;
            DROP TRIGGER purchase_reservation_source ON public.purchase_transfer_reservations;
            DROP FUNCTION public.check_purchase_reservation_total();
            DROP FUNCTION public.require_purchase_reservation_total(uuid, uuid);
            DROP FUNCTION public.check_purchase_reservation_source();
            """);
        migrationBuilder.DropTable(
            name: "purchase_transfer_reservations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_inventory_lots_reserved",
            table: "inventory_lots");

        migrationBuilder.DropColumn(
            name: "reserved_quantity_base",
            table: "inventory_lots");
    }

    private const string UpdateCatalogProjection = """
        DO $migration$
        DECLARE source text; revised text;
        BEGIN
            source := pg_get_functiondef('public.branch_catalog_projections(uuid,uuid,uuid[])'::regprocedure);
            revised := replace(replace(source, 'sum(l.quantity_available_base)',
                'sum(l.quantity_available_base - l.reserved_quantity_base)'),
                'l.quantity_available_base > 0', 'l.quantity_available_base > l.reserved_quantity_base');
            IF source = revised THEN RAISE EXCEPTION 'Unexpected catalog stock projection'; END IF;
            EXECUTE revised;
            source := pg_get_functiondef('public.mark_branch_catalog_source()'::regprocedure);
            revised := replace(replace(source, '(NEW.quantity_available_base, NEW.expiration_date',
                '(NEW.quantity_available_base, NEW.reserved_quantity_base, NEW.expiration_date'),
                '(OLD.quantity_available_base, OLD.expiration_date', '(OLD.quantity_available_base, OLD.reserved_quantity_base, OLD.expiration_date');
            IF source = revised THEN RAISE EXCEPTION 'Unexpected catalog change trigger'; END IF;
            EXECUTE revised;
        END $migration$;
        """;

    private const string RestoreCatalogProjection = """
        DO $migration$
        BEGIN
            EXECUTE replace(replace(pg_get_functiondef('public.branch_catalog_projections(uuid,uuid,uuid[])'::regprocedure),
                'sum(l.quantity_available_base - l.reserved_quantity_base)', 'sum(l.quantity_available_base)'),
                'l.quantity_available_base > l.reserved_quantity_base', 'l.quantity_available_base > 0');
            EXECUTE replace(replace(pg_get_functiondef('public.mark_branch_catalog_source()'::regprocedure),
                '(NEW.quantity_available_base, NEW.reserved_quantity_base, NEW.expiration_date', '(NEW.quantity_available_base, NEW.expiration_date'),
                '(OLD.quantity_available_base, OLD.reserved_quantity_base, OLD.expiration_date', '(OLD.quantity_available_base, OLD.expiration_date');
        END $migration$;
        """;
}
