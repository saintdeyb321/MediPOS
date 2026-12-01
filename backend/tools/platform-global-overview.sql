-- Install as a trusted administrator on an explicitly approved database.
-- Usage: psql -X --set=ON_ERROR_STOP=1 --single-transaction -f platform-global-overview.sql
-- Provision LOGIN and its credential only through the separately approved platform connection.
DO $roles$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname='medipos_platform_overview') THEN
        CREATE ROLE medipos_platform_overview NOLOGIN NOINHERIT NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname='medipos_platform_overview_reader') THEN
        CREATE ROLE medipos_platform_overview_reader NOLOGIN NOINHERIT NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION;
    END IF;
    IF EXISTS (
        SELECT 1 FROM pg_catalog.pg_roles r
        WHERE r.rolname IN ('medipos_platform_overview', 'medipos_platform_overview_reader') AND
            (r.rolsuper OR r.rolbypassrls OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolinherit OR
             (r.rolname='medipos_platform_overview' AND r.rolcanlogin) OR
             EXISTS (SELECT 1 FROM pg_catalog.pg_auth_members m WHERE m.member=r.oid OR m.roleid=r.oid))
    ) THEN
        RAISE EXCEPTION 'Unexpected platform overview roles or memberships';
    END IF;
END;
$roles$;
GRANT USAGE ON SCHEMA public TO medipos_platform_overview_reader;
GRANT USAGE, CREATE ON SCHEMA public TO medipos_platform_overview;
GRANT SELECT (tenant_id) ON public.tenants TO medipos_platform_overview;
GRANT SELECT (tenant_id, status, starts_at, expires_at) ON public.licenses TO medipos_platform_overview;
GRANT SELECT (tenant_id, role, is_active) ON public.memberships TO medipos_platform_overview;
GRANT SELECT (tenant_id, status) ON public.initial_owner_invitations TO medipos_platform_overview;

-- Refresh only these policies in the same transaction. FORCE RLS remains active.
DROP POLICY IF EXISTS platform_overview_license_read ON public.licenses;
DROP POLICY IF EXISTS platform_overview_membership_read ON public.memberships;
DROP POLICY IF EXISTS platform_overview_invitation_read ON public.initial_owner_invitations;
CREATE POLICY platform_overview_license_read ON public.licenses FOR SELECT TO medipos_platform_overview USING (true);
CREATE POLICY platform_overview_membership_read ON public.memberships FOR SELECT TO medipos_platform_overview USING (true);
CREATE POLICY platform_overview_invitation_read ON public.initial_owner_invitations FOR SELECT TO medipos_platform_overview USING (true);

CREATE OR REPLACE FUNCTION public.platform_global_overview(p_at timestamptz, p_operational text[])
RETURNS TABLE ("TotalTenants" bigint, "CurrentLicenses" bigint, "ExpiringLicenses" bigint, "ExpiredLicenses" bigint,
               "PendingOwners" bigint, "TenantsWithActiveOwner" bigint)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
SET row_security = on
AS $overview$
    SELECT (SELECT count(t.tenant_id) FROM public.tenants t),
           summary.current_count, summary.expiring_count, summary.expired_count,
           (SELECT count(DISTINCT i.tenant_id) FROM public.initial_owner_invitations i
            WHERE i.status = 'pending' AND NOT EXISTS
              (SELECT 1 FROM public.memberships m WHERE m.tenant_id = i.tenant_id AND m.role = 'owner')),
           (SELECT count(DISTINCT m.tenant_id) FROM public.memberships m WHERE m.role = 'owner' AND m.is_active)
    FROM (
        SELECT count(l.tenant_id) FILTER (WHERE l.starts_at <= p_at AND p_at < l.expires_at) AS current_count,
               count(l.tenant_id) FILTER (WHERE l.starts_at <= p_at AND p_at < l.expires_at AND l.expires_at <= p_at + interval '168 hours') AS expiring_count,
               count(l.tenant_id) FILTER (WHERE l.expires_at <= p_at) AS expired_count
        FROM public.licenses l WHERE l.status = ANY(p_operational)
    ) summary
    WHERE current_user = 'medipos_platform_overview'
      AND EXISTS (SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = current_user
                  AND NOT (r.rolcanlogin OR r.rolsuper OR r.rolbypassrls OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication))
      AND session_user = 'medipos_platform_overview_reader'
      AND EXISTS (SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = session_user
                  AND NOT (r.rolsuper OR r.rolbypassrls OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication)
                  AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_auth_members m WHERE m.member = r.oid))
      AND nullif(current_setting('medipos.tenant_id', true), '') IS NULL
$overview$;
ALTER FUNCTION public.platform_global_overview(timestamptz, text[]) OWNER TO medipos_platform_overview;
REVOKE CREATE ON SCHEMA public FROM medipos_platform_overview;
REVOKE ALL ON FUNCTION public.platform_global_overview(timestamptz, text[]) FROM PUBLIC;
-- Remove all legacy per-role grants on this function, including a previous commercial runtime grant.
DO $grants$
DECLARE prior_grantee name;
BEGIN
    FOR prior_grantee IN
        SELECT DISTINCT r.rolname FROM pg_catalog.pg_proc p
        CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) a
        JOIN pg_catalog.pg_roles r ON r.oid=a.grantee
        WHERE p.oid='public.platform_global_overview(timestamptz,text[])'::regprocedure
          AND a.privilege_type='EXECUTE' AND a.grantee<>p.proowner
    LOOP
        EXECUTE format('REVOKE EXECUTE ON FUNCTION public.platform_global_overview(timestamptz,text[]) FROM %I', prior_grantee);
    END LOOP;
END;
$grants$;
GRANT EXECUTE ON FUNCTION public.platform_global_overview(timestamptz, text[]) TO medipos_platform_overview_reader;

DO $privileges$
BEGIN
    IF EXISTS (
        SELECT 1 FROM pg_catalog.pg_roles r
        WHERE r.rolname IN ('medipos_platform_overview','medipos_platform_overview_reader')
          AND (has_schema_privilege(r.oid,'public','CREATE') OR EXISTS (
              SELECT 1 FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace
              WHERE n.nspname='public' AND c.relkind IN ('r','p','v','m','f') AND
                  (has_table_privilege(r.oid,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') OR
                   has_any_column_privilege(r.oid,c.oid,'INSERT,UPDATE,REFERENCES') OR EXISTS (
                       SELECT 1 FROM pg_catalog.pg_attribute a WHERE a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped
                         AND has_column_privilege(r.oid,c.oid,a.attnum,'SELECT')
                         AND (r.rolname='medipos_platform_overview_reader' OR (c.relname,a.attname) NOT IN
                             (('tenants','tenant_id'), ('licenses','tenant_id'), ('licenses','status'),
                              ('licenses','starts_at'), ('licenses','expires_at'), ('memberships','tenant_id'),
                              ('memberships','role'), ('memberships','is_active'), ('initial_owner_invitations','tenant_id'),
                              ('initial_owner_invitations','status')))
                   ))
          ))
    ) THEN
        RAISE EXCEPTION 'Unexpected effective platform overview privileges';
    END IF;
END;
$privileges$;
