using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.Infrastructure.Modules.IdentityAccess.Persistence.Migrations;

[DbContext(typeof(MediPosDbContext))]
[Migration("20261205200000_AddTenantWorkerProfiles")]
public sealed class AddTenantWorkerProfiles : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE public.memberships ADD COLUMN given_names varchar(100), ADD COLUMN family_names varchar(100),
            ADD CONSTRAINT ck_memberships_worker_names CHECK (
                (given_names IS NULL AND family_names IS NULL) OR
                (given_names IS NOT NULL AND family_names IS NOT NULL AND role <> 'owner'
                    AND length(btrim(given_names)) > 0 AND length(btrim(family_names)) > 0));

        ALTER TABLE public.gmail_employee_designations ALTER COLUMN expires_at DROP NOT NULL,
            ADD COLUMN given_names varchar(100), ADD COLUMN family_names varchar(100),
            ADD CONSTRAINT ck_gmail_designations_worker_names CHECK (
                (given_names IS NULL AND family_names IS NULL AND expires_at IS NOT NULL) OR
                (given_names IS NOT NULL AND family_names IS NOT NULL AND expires_at IS NULL
                    AND length(btrim(given_names)) > 0 AND length(btrim(family_names)) > 0)),
            ADD CONSTRAINT ck_gmail_designations_claimed_time CHECK (
                status <> 'claimed' OR (completed_at IS NOT NULL AND completed_at >= created_at
                    AND (expires_at IS NULL OR completed_at < expires_at)));

        DO $worker_profiles$
        DECLARE current_check text;
        BEGIN
            SELECT pg_get_expr(conbin, conrelid) INTO STRICT current_check FROM pg_constraint
                WHERE conrelid = 'public.audit_logs'::regclass AND conname = 'ck_audit_logs_codes';
            ALTER TABLE public.audit_logs DROP CONSTRAINT ck_audit_logs_codes;
            EXECUTE format('ALTER TABLE public.audit_logs ADD CONSTRAINT ck_audit_logs_codes CHECK ((%s) OR (entity_type = %L AND action = %L))',
                current_check, 'membership', 'membership.worker_updated');
        END;
        $worker_profiles$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Downgrading worker profiles would discard tenant names or weaken invitation and audit history.");
}
