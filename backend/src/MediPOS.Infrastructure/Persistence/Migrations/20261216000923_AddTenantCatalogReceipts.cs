using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MediPOS.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddTenantCatalogReceipts : Migration
{
    private static readonly string[] ReceiptScopeColumns = ["tenant_id", "branch_id", "actor_id", "request_id"];
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $custody$ DECLARE custody_table regclass; fk name;
            BEGIN
                FOREACH custody_table IN ARRAY ARRAY['public.tenant_export_artifacts'::regclass, 'public.tenant_export_parts'::regclass] LOOP
                    SELECT conname INTO STRICT fk FROM pg_catalog.pg_constraint
                    WHERE contype = 'f' AND conrelid = custody_table AND confrelid = 'public.tenant_operation_receipts'::regclass;
                    EXECUTE format('ALTER TABLE %s DROP CONSTRAINT %I', custody_table, fk);
                END LOOP;
            END $custody$;
            """);
        migrationBuilder.DropPrimaryKey(
            name: "PK_tenant_operation_receipts",
            table: "tenant_operation_receipts");

        migrationBuilder.DropCheckConstraint(
            name: "ck_business_products_text",
            table: "business_products");

        migrationBuilder.AlterColumn<Guid>(
            name: "branch_id",
            table: "tenant_operation_receipts",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<Guid>(
            name: "id",
            table: "tenant_operation_receipts",
            type: "uuid",
            nullable: false,
            defaultValueSql: "gen_random_uuid()");

        migrationBuilder.AddPrimaryKey(
            name: "PK_tenant_operation_receipts",
            table: "tenant_operation_receipts",
            column: "id");

        migrationBuilder.CreateIndex(
            name: "ux_receipts_scope_actor_request",
            table: "tenant_operation_receipts",
            columns: ReceiptScopeColumns,
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.Sql("""
            ALTER TABLE public.tenant_export_artifacts ADD CONSTRAINT fk_export_artifact_receipt
                FOREIGN KEY (tenant_id, branch_id, actor_id, request_id)
                REFERENCES public.tenant_operation_receipts(tenant_id, branch_id, actor_id, request_id) DEFERRABLE INITIALLY DEFERRED;
            ALTER TABLE public.tenant_export_parts ADD CONSTRAINT fk_export_part_receipt
                FOREIGN KEY (tenant_id, branch_id, actor_id, request_id)
                REFERENCES public.tenant_operation_receipts(tenant_id, branch_id, actor_id, request_id) DEFERRABLE INITIALLY DEFERRED;
            """);

        migrationBuilder.AddCheckConstraint(
            name: "ck_receipts_tenant_catalog",
            table: "tenant_operation_receipts",
            sql: "branch_id IS NOT NULL OR kind IN ('product-local-v1','product-adoption-v1')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_business_products_text",
            table: "business_products",
            sql: "length(btrim(internal_code)) > 0 AND internal_code = btrim(internal_code) AND length(btrim(name)) > 0 AND (product_type = 'retail' OR length(btrim(brand_or_laboratory)) > 0) AND (barcode IS NULL OR length(btrim(barcode)) > 0)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Tenant receipts and optional brands must be preserved in a reviewed rollback.");
}
