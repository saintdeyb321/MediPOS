using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.Infrastructure.Modules.TenancyLicensing.Persistence.Migrations;

[DbContext(typeof(MediPosDbContext))]
[Migration("20261130220000_AddTenantExportCustody")]
public sealed class AddTenantExportCustody : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE public.tenant_export_artifacts (
            tenant_id uuid NOT NULL,
            slot integer NOT NULL CHECK (slot BETWEEN 1 AND 8),
            branch_id uuid NOT NULL,
            actor_id uuid NOT NULL,
            request_id uuid NOT NULL,
            expires_at timestamptz NOT NULL CHECK (isfinite(expires_at)),
            protected_content bytea NOT NULL CHECK (octet_length(protected_content) BETWEEN 1 AND 8392704),
            PRIMARY KEY (tenant_id, slot),
            UNIQUE (tenant_id, branch_id, actor_id, request_id),
            FOREIGN KEY (tenant_id, branch_id, actor_id, request_id)
                REFERENCES public.tenant_operation_receipts(tenant_id, branch_id, actor_id, request_id)
                DEFERRABLE INITIALLY DEFERRED
        );
        ALTER TABLE public.tenant_export_artifacts ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.tenant_export_artifacts FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_export_artifact_scope ON public.tenant_export_artifacts
            USING (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid)
            WITH CHECK (tenant_id = NULLIF(current_setting('medipos.tenant_id', true), '')::uuid);
        CREATE FUNCTION public.guard_tenant_export_slot() RETURNS trigger
        LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $guard$
        BEGIN
            IF OLD.expires_at > statement_timestamp() OR NEW.tenant_id <> OLD.tenant_id OR NEW.slot <> OLD.slot THEN
                RAISE EXCEPTION 'Live export slot is immutable' USING ERRCODE = '23514';
            END IF;
            RETURN NEW;
        END;
        $guard$;
        CREATE TRIGGER tenant_export_slot_immutable BEFORE UPDATE ON public.tenant_export_artifacts
            FOR EACH ROW EXECUTE FUNCTION public.guard_tenant_export_slot();
        REVOKE ALL ON FUNCTION public.guard_tenant_export_slot() FROM PUBLIC;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Tenant export custody must be preserved in a reviewed rollback.");
}
