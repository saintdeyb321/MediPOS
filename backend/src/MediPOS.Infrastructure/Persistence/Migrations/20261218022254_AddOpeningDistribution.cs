using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;
/// <inheritdoc />
public partial class AddOpeningDistribution : Migration
{
    private static readonly string[] TenantAndId = ["tenant_id", "id"];
    private static readonly string[] TenantAndOpening = ["tenant_id", "opening_id"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<Guid>(
            name: "purchase_id",
            table: "purchase_transfer_reservations",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<Guid>(
            name: "opening_id",
            table: "purchase_transfer_reservations",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddUniqueConstraint(
            name: "AK_inventory_openings_tenant_id_id",
            table: "inventory_openings",
            columns: TenantAndId);

        migrationBuilder.CreateIndex(
            name: "IX_purchase_transfer_reservations_tenant_id_opening_id",
            table: "purchase_transfer_reservations",
            columns: TenantAndOpening);

        migrationBuilder.AddCheckConstraint(
            name: "ck_transfer_reservation_source",
            table: "purchase_transfer_reservations",
            sql: "(purchase_id IS NULL) <> (opening_id IS NULL)");

        migrationBuilder.AddForeignKey(
            name: "FK_purchase_transfer_reservations_inventory_openings_tenant_id~",
            table: "purchase_transfer_reservations",
            columns: TenantAndOpening,
            principalTable: "inventory_openings",
            principalColumns: TenantAndId,
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.Sql(SourceGuard("""
            OR EXISTS (
                SELECT 1 FROM public.inventory_opening_lines ol
                JOIN public.inventory_openings o ON o.tenant_id = ol.tenant_id AND o.branch_id = ol.branch_id AND o.id = ol.opening_id
                WHERE ol.tenant_id = l.tenant_id AND ol.id = l.source_opening_line_id
                    AND o.id = NEW.opening_id AND o.branch_id = l.branch_id
            )
            """));
        migrationBuilder.Sql(CatalogStockProjection(addPhysical: true));
        migrationBuilder.Sql(OpeningLotGuard(allowReservation: true));
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            SET LOCAL row_security = off;
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM public.purchase_transfer_reservations WHERE opening_id IS NOT NULL) THEN
                    RAISE EXCEPTION 'Cannot downgrade after distribution of inventory openings';
                END IF;
            END $$;
            """);
        migrationBuilder.Sql(SourceGuard(""));
        migrationBuilder.Sql(CatalogStockProjection(addPhysical: false));
        migrationBuilder.Sql(OpeningLotGuard(allowReservation: false));
        migrationBuilder.DropForeignKey(
            name: "FK_purchase_transfer_reservations_inventory_openings_tenant_id~",
            table: "purchase_transfer_reservations");

        migrationBuilder.DropIndex(
            name: "IX_purchase_transfer_reservations_tenant_id_opening_id",
            table: "purchase_transfer_reservations");

        migrationBuilder.DropCheckConstraint(
            name: "ck_transfer_reservation_source",
            table: "purchase_transfer_reservations");

        migrationBuilder.DropUniqueConstraint(
            name: "AK_inventory_openings_tenant_id_id",
            table: "inventory_openings");

        migrationBuilder.DropColumn(
            name: "opening_id",
            table: "purchase_transfer_reservations");

        migrationBuilder.AlterColumn<Guid>(
            name: "purchase_id",
            table: "purchase_transfer_reservations",
            type: "uuid",
            nullable: false,
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);
    }

    private static string SourceGuard(string opening) => $$"""
        CREATE OR REPLACE FUNCTION public.check_purchase_reservation_source() RETURNS trigger
        LANGUAGE plpgsql SET search_path = pg_catalog AS $$
        BEGIN
            IF NOT EXISTS (
                SELECT 1 FROM public.inventory_lots l
                JOIN public.transfers t ON t.tenant_id = l.tenant_id AND t.id = NEW.transfer_id
                WHERE l.tenant_id = NEW.tenant_id AND l.id = NEW.inventory_lot_id
                    AND l.source_transfer_lot_allocation_id IS NULL AND l.business_product_id = NEW.business_product_id
                    AND l.branch_id = t.source_branch_id AND t.status = 'requested'
                    AND (
                        EXISTS (
                            SELECT 1 FROM public.purchase_lines pl
                            JOIN public.purchases p ON p.tenant_id = pl.tenant_id AND p.id = pl.purchase_id
                            WHERE pl.tenant_id = l.tenant_id AND pl.id = l.source_purchase_line_id
                                AND p.id = NEW.purchase_id AND p.branch_id = l.branch_id AND p.status = 'confirmed'
                        )
                        {{opening}}
                    )
            ) THEN RAISE EXCEPTION 'Reservation requires the original intake lot' USING ERRCODE = '23514'; END IF;
            RETURN NEW;
        END $$;
        """;

    private static string CatalogStockProjection(bool addPhysical)
    {
        const string quantity = "sum(l.quantity_available_base - l.reserved_quantity_base) AS quantity";
        const string quantityWithPhysical = quantity + ", sum(l.quantity_available_base) AS physical_quantity";
        const string sellableFilter = "l.quantity_available_base > l.reserved_quantity_base";
        const string physicalFilter = "l.quantity_available_base > 0";
        const string bucket = "''quantityBase'', quantity";
        const string bucketWithPhysical = bucket + ", ''physicalQuantityBase'', physical_quantity";
        var (quantityFrom, quantityTo) = addPhysical ? (quantity, quantityWithPhysical) : (quantityWithPhysical, quantity);
        var (filterFrom, filterTo) = addPhysical ? (sellableFilter, physicalFilter) : (physicalFilter, sellableFilter);
        var (bucketFrom, bucketTo) = addPhysical ? (bucket, bucketWithPhysical) : (bucketWithPhysical, bucket);
        return $"""
            DO $migration$
            DECLARE source text;
            BEGIN
                source := pg_get_functiondef('public.branch_catalog_projections(uuid,uuid,uuid[])'::regprocedure);
                IF strpos(source, '{quantityFrom}') = 0 OR strpos(source, '{filterFrom}') = 0 OR strpos(source, '{bucketFrom}') = 0
                    THEN RAISE EXCEPTION 'Unexpected offline catalog stock projection'; END IF;
                EXECUTE replace(replace(replace(source, '{quantityFrom}', '{quantityTo}'),
                    '{filterFrom}', '{filterTo}'), '{bucketFrom}', '{bucketTo}');
            END $migration$;
            """;
    }

    private static string OpeningLotGuard(bool allowReservation)
    {
        var reservedField = allowReservation ? " - 'reserved_quantity_base'" : "";
        return $$"""
            CREATE OR REPLACE FUNCTION public.guard_inventory_opening_lot() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF OLD.source_opening_line_id IS DISTINCT FROM NEW.source_opening_line_id OR
                    (OLD.source_opening_line_id IS NOT NULL AND
                     (to_jsonb(OLD) - 'quantity_available_base'{{reservedField}}) <>
                     (to_jsonb(NEW) - 'quantity_available_base'{{reservedField}}))
                THEN RAISE EXCEPTION 'Opening lot provenance is immutable' USING ERRCODE = '55000';
                END IF;
                RETURN NEW;
            END $$;
            """;
    }
}
