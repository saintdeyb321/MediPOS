using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddStockIntakeLineNature : Migration
{
    private static readonly string[] IdentifierColumns = ["tenant_id", "identifier"];
    private static readonly string[] SequenceColumns = ["tenant_id", "intake_date", "identifier_sequence"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_stock_intakes_kind",
            table: "stock_intakes");

        migrationBuilder.AddColumn<string>(
            name: "identifier",
            table: "stock_intakes",
            type: "character varying(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "identifier_sequence",
            table: "stock_intakes",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "stock_intake_lines",
            type: "character varying(10)",
            maxLength: 10,
            nullable: true);

        // The historical value is inherited from the original immutable document.
        // RLS remains forced. Suspend the two expiration-specific triggers only for this backfill.
        migrationBuilder.Sql("""
            ALTER TABLE public.stock_intake_lines DISABLE TRIGGER stock_intake_expiration_revision;
            ALTER TABLE public.stock_intake_lines DISABLE TRIGGER stock_intake_expiration_audit;
            DO $backfill$
            DECLARE tenant uuid;
            BEGIN
                FOR tenant IN SELECT t.tenant_id FROM public.tenants t LOOP
                    PERFORM set_config('medipos.tenant_id', tenant::text, true);
                    UPDATE public.stock_intake_lines l
                    SET kind = i.kind
                    FROM public.stock_intakes i
                    WHERE l.tenant_id = tenant AND i.tenant_id = tenant AND i.id = l.intake_id;
                END LOOP;
                PERFORM set_config('medipos.tenant_id', '', true);
            END $backfill$;
            ALTER TABLE public.stock_intake_lines ALTER COLUMN kind SET NOT NULL;
            ALTER TABLE public.stock_intake_lines ENABLE TRIGGER stock_intake_expiration_audit;
            ALTER TABLE public.stock_intake_lines ENABLE TRIGGER stock_intake_expiration_revision;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_stock_intakes_tenant_id_identifier",
            table: "stock_intakes",
            columns: IdentifierColumns,
            unique: true,
            filter: "identifier IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_stock_intakes_tenant_id_intake_date_identifier_sequence",
            table: "stock_intakes",
            columns: SequenceColumns,
            unique: true,
            filter: "identifier_sequence IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_stock_intakes_identifier",
            table: "stock_intakes",
            sql: "(identifier IS NULL OR identifier ~ '^[A-Za-z0-9][A-Za-z0-9 ./_-]*$' AND identifier = btrim(identifier))\nAND (identifier_sequence IS NULL OR identifier_sequence > 0 AND identifier IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_stock_intakes_kind",
            table: "stock_intakes",
            sql: "kind IN ('purchase','existing') OR (kind = 'mixed' AND identifier IS NOT NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_stock_intake_lines_kind",
            table: "stock_intake_lines",
            sql: "kind = 'existing' OR (kind = 'purchase' AND cost IS NOT NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $rollback$
            DECLARE tenant uuid;
            BEGIN
                FOR tenant IN SELECT t.tenant_id FROM public.tenants t LOOP
                    PERFORM set_config('medipos.tenant_id', tenant::text, true);
                    IF EXISTS (SELECT 1 FROM public.stock_intakes WHERE tenant_id = tenant AND identifier IS NOT NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade after an identified intake has been recorded';
                    END IF;
                END LOOP;
                PERFORM set_config('medipos.tenant_id', '', true);
            END $rollback$;
            """);
        migrationBuilder.DropIndex(
            name: "IX_stock_intakes_tenant_id_identifier",
            table: "stock_intakes");

        migrationBuilder.DropIndex(
            name: "IX_stock_intakes_tenant_id_intake_date_identifier_sequence",
            table: "stock_intakes");

        migrationBuilder.DropCheckConstraint(
            name: "ck_stock_intakes_identifier",
            table: "stock_intakes");

        migrationBuilder.DropCheckConstraint(
            name: "ck_stock_intakes_kind",
            table: "stock_intakes");

        migrationBuilder.DropCheckConstraint(
            name: "ck_stock_intake_lines_kind",
            table: "stock_intake_lines");

        migrationBuilder.DropColumn(
            name: "identifier",
            table: "stock_intakes");

        migrationBuilder.DropColumn(
            name: "identifier_sequence",
            table: "stock_intakes");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "stock_intake_lines");

        migrationBuilder.AddCheckConstraint(
            name: "ck_stock_intakes_kind",
            table: "stock_intakes",
            sql: "kind IN ('purchase','existing')");
    }
}
