using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Modules.Catalog.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPresentationPriceSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "presentation_price_version",
            table: "sale_lines",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "retail_price_per_presentation",
            table: "product_units",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "wholesale_price_mode",
            table: "product_units",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "wholesale_price_per_presentation",
            table: "product_units",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_sale_lines_presentation_price_version",
            table: "sale_lines",
            sql: "presentation_price_version IS NULL OR presentation_price_version BETWEEN 1 AND 4294967295");

        migrationBuilder.AddCheckConstraint(
            name: "ck_product_units_presentation_price",
            table: "product_units",
            sql: "(retail_price_per_presentation IS NULL OR retail_price_per_presentation BETWEEN 0 AND 99999999999999.9999) AND\n(wholesale_price_per_presentation IS NULL OR wholesale_price_per_presentation BETWEEN 0 AND 99999999999999.9999) AND\nwholesale_price_mode IN (0, 1, 2) AND\n(wholesale_price_mode = 1) = (wholesale_price_per_presentation IS NOT NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            SET LOCAL row_security = off;
            DO $presentation_prices$
            BEGIN
                IF EXISTS (SELECT 1 FROM public.sale_lines WHERE presentation_price_version IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM public.product_units WHERE retail_price_per_presentation IS NOT NULL OR wholesale_price_mode <> 0) THEN
                    RAISE EXCEPTION 'Presentation price state exists; automatic downgrade is forbidden';
                END IF;
            END;
            $presentation_prices$;
            """);
        migrationBuilder.DropCheckConstraint(
            name: "ck_sale_lines_presentation_price_version",
            table: "sale_lines");

        migrationBuilder.DropCheckConstraint(
            name: "ck_product_units_presentation_price",
            table: "product_units");

        migrationBuilder.DropColumn(
            name: "presentation_price_version",
            table: "sale_lines");

        migrationBuilder.DropColumn(
            name: "retail_price_per_presentation",
            table: "product_units");

        migrationBuilder.DropColumn(
            name: "wholesale_price_mode",
            table: "product_units");

        migrationBuilder.DropColumn(
            name: "wholesale_price_per_presentation",
            table: "product_units");
    }
}
