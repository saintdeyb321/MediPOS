using MediPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MediPOS.Infrastructure.Modules.Notifications.Persistence.Migrations;

// Resolution authority is provisioned explicitly after migrations for the verified runtime role.
[DbContext(typeof(MediPosDbContext))]
[Migration("20261130182500_RestrictNotificationResolutionGrants")]
public sealed class RestrictNotificationResolutionGrants : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $restriction$
        DECLARE grantee record;
        BEGIN
            FOR grantee IN
                SELECT DISTINCT acl.grantee AS oid, role.rolname
                FROM pg_catalog.pg_attribute AS attr
                JOIN pg_catalog.pg_class AS relation ON relation.oid = attr.attrelid
                CROSS JOIN LATERAL pg_catalog.aclexplode(attr.attacl) AS acl
                LEFT JOIN pg_catalog.pg_roles AS role ON role.oid = acl.grantee
                WHERE attr.attrelid = 'public.notifications'::regclass
                    AND attr.attname = 'resolved_at' AND NOT attr.attisdropped
                    AND acl.privilege_type = 'UPDATE' AND acl.grantee <> relation.relowner
            LOOP
                IF grantee.oid = 0 THEN
                    REVOKE UPDATE (resolved_at) ON public.notifications FROM PUBLIC;
                ELSE
                    EXECUTE format('REVOKE UPDATE (resolved_at) ON public.notifications FROM %I', grantee.rolname);
                END IF;
            END LOOP;
        END $restriction$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Rolling back the schema version does not recreate grants inferred from unrelated table privileges.
    }
}
