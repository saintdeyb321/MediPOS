using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Modules.OfflineSync.Persistence.Migrations;

/// <inheritdoc />
public partial class AddOfflinePresentationPricing : Migration
{
    private const string LegacyUnit = "'isBaseUnit', u.is_base_unit, 'isActive', u.is_active)";
    private const string PricedUnit = """
        'isBaseUnit', u.is_base_unit, 'isActive', u.is_active)
        || CASE WHEN u.retail_price_per_presentation IS NOT NULL OR u.wholesale_price_mode <> 0
            THEN jsonb_build_object('presentationPrice', jsonb_build_object(
                'version', p.price_version, 'retail', u.retail_price_per_presentation,
                'wholesaleMode', CASE u.wholesale_price_mode WHEN 1 THEN 'override' WHEN 2 THEN 'unavailable' ELSE 'legacy' END,
                'wholesale', u.wholesale_price_per_presentation))
            ELSE '{}'::jsonb END
        """;

    private static string ReplaceProjection => BranchCatalogProjectionSql.Up.Replace(
        "CREATE FUNCTION branch_catalog_projections", "CREATE OR REPLACE FUNCTION public.branch_catalog_projections", StringComparison.Ordinal);

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_sync_events_version",
            table: "sync_events");

        migrationBuilder.AddCheckConstraint(
            name: "ck_sync_events_version",
            table: "sync_events",
            sql: "(event_type = 'offline_sale.v1' AND schema_version = 1) OR (event_type = 'offline_sale.v2' AND schema_version = 2)");

        // The same price projection feeds current snapshots and the deferred immutable delta publisher.
        var projection = ReplaceProjection;
        if (!projection.Contains(LegacyUnit, StringComparison.Ordinal))
            throw new InvalidOperationException("Invalid historical catalog projection anchor.");
        migrationBuilder.Sql(projection
            .Replace("SELECT p.*, c.name AS category_name", "SELECT p.*, p.xmin::text::bigint AS price_version, c.name AS category_name", StringComparison.Ordinal)
            .Replace(LegacyUnit, PricedUnit, StringComparison.Ordinal));
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            SET LOCAL row_security = off;
            DO $price_history$
            BEGIN
                IF EXISTS (SELECT 1 FROM public.sync_events WHERE schema_version = 2)
                    OR EXISTS (SELECT 1 FROM public.branch_catalog_changes
                        WHERE jsonb_path_exists(projection, '$.product.units[*].presentationPrice')) THEN
                    RAISE EXCEPTION 'Offline presentation pricing history exists; downgrade is forbidden';
                END IF;
            END;
            $price_history$;
            """);
        migrationBuilder.Sql(ReplaceProjection);
        migrationBuilder.DropCheckConstraint(
            name: "ck_sync_events_version",
            table: "sync_events");

        migrationBuilder.AddCheckConstraint(
            name: "ck_sync_events_version",
            table: "sync_events",
            sql: "event_type = 'offline_sale.v1' AND schema_version = 1");
    }
}
