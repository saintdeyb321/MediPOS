-- Optional: install after platform-global-overview.sql in one authorized transaction.
-- Reuses the dedicated TLS login; the commercial runtime receives no grants.
DO $roles$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'medipos_platform_directory') THEN
        CREATE ROLE medipos_platform_directory NOLOGIN NOINHERIT NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION;
    END IF;
    IF (SELECT count(*) FROM pg_catalog.pg_roles r WHERE rolname IN ('medipos_platform_directory', 'medipos_platform_overview_reader')
        AND NOT (rolsuper OR rolbypassrls OR rolcreatedb OR rolcreaterole OR rolreplication OR rolinherit)
        AND (rolname = 'medipos_platform_overview_reader' OR NOT rolcanlogin)
        AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_auth_members m WHERE m.member = r.oid OR m.roleid = r.oid)) <> 2 THEN
        RAISE EXCEPTION 'Unexpected platform directory roles or memberships';
    END IF;
END;
$roles$;

GRANT USAGE, CREATE ON SCHEMA public TO medipos_platform_directory;
GRANT SELECT (tenant_id, trading_name, created_at) ON public.tenants TO medipos_platform_directory;
GRANT SELECT (tenant_id, status, starts_at, expires_at) ON public.licenses TO medipos_platform_directory;
GRANT SELECT (tenant_id, role, user_id, created_at, id) ON public.memberships TO medipos_platform_directory;
GRANT SELECT (id, display_name, email) ON public.users TO medipos_platform_directory;
GRANT SELECT (tenant_id, status, normalized_email, created_at, id) ON public.initial_owner_invitations TO medipos_platform_directory;

DROP POLICY IF EXISTS platform_directory_license_read ON public.licenses;
DROP POLICY IF EXISTS platform_directory_owner_read ON public.memberships;
DROP POLICY IF EXISTS platform_directory_invitation_read ON public.initial_owner_invitations;
CREATE POLICY platform_directory_license_read ON public.licenses FOR SELECT TO medipos_platform_directory USING (true);
CREATE POLICY platform_directory_owner_read ON public.memberships FOR SELECT TO medipos_platform_directory USING (role = 'owner');
CREATE POLICY platform_directory_invitation_read ON public.initial_owner_invitations FOR SELECT TO medipos_platform_directory USING (true);

-- Only the botica key and public administrative name leave this function.
CREATE OR REPLACE FUNCTION public.platform_directory_search(p_pattern text, p_status text, p_at timestamptz,
    p_operational text[], p_after uuid, p_limit integer, p_scope text)
RETURNS TABLE (tenant_id uuid, trading_name text, created_at timestamptz)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
SET row_security = on
AS $search$
    WITH admitted AS MATERIALIZED (
      SELECT 1
      WHERE current_user = 'medipos_platform_directory' AND session_user = 'medipos_platform_overview_reader'
        AND p_limit BETWEEN 1 AND 100 AND (p_pattern IS NULL OR length(p_pattern) BETWEEN 3 AND 258)
        AND p_scope IN ('all', 'owners', 'licenses')
        AND nullif(current_setting('medipos.tenant_id', true), '') IS NULL
        AND NOT EXISTS (
          SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname IN (current_user, session_user)
            AND (r.rolsuper OR r.rolbypassrls OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolinherit
              OR (r.rolname = current_user AND r.rolcanlogin)
              OR EXISTS (SELECT 1 FROM pg_catalog.pg_auth_members m WHERE m.member = r.oid OR m.roleid = r.oid))
        )
    )
    SELECT t.tenant_id, t.trading_name, t.created_at
    FROM admitted
    CROSS JOIN public.tenants t
    LEFT JOIN public.licenses l ON l.tenant_id = t.tenant_id
    LEFT JOIN LATERAL (
      SELECT u.id, u.display_name, u.email
      FROM public.memberships m JOIN public.users u ON u.id = m.user_id
      WHERE m.tenant_id = t.tenant_id AND m.role = 'owner'
      ORDER BY m.created_at, m.id LIMIT 1
    ) owner ON l.tenant_id IS NOT NULL
    LEFT JOIN LATERAL (
      SELECT i.normalized_email, i.status
      FROM public.initial_owner_invitations i
      WHERE i.tenant_id = t.tenant_id
      ORDER BY (i.status = 'revoked'), i.created_at DESC, i.id DESC LIMIT 1
    ) invitation ON l.tenant_id IS NOT NULL AND owner.id IS NULL
    WHERE (p_after IS NULL OR t.tenant_id > p_after)
      AND (p_scope = 'all'
        OR (p_scope = 'owners' AND owner.id IS NULL AND invitation.status = 'pending')
        OR (p_scope = 'licenses' AND l.tenant_id IS NOT NULL))
      AND (p_pattern IS NULL OR t.trading_name ILIKE p_pattern ESCAPE '!'
        OR owner.display_name ILIKE p_pattern ESCAPE '!'
        OR coalesce(owner.email, invitation.normalized_email) ILIKE p_pattern ESCAPE '!'
        OR l.status = p_status
        OR (p_status = 'restricted' AND NOT (l.status = ANY(p_operational)))
        OR (l.status = ANY(p_operational) AND (
             (p_status = 'current' AND l.starts_at <= p_at AND p_at < l.expires_at)
          OR (p_status = 'scheduled' AND p_at < l.starts_at)
          OR (p_status = 'expired' AND p_at >= l.expires_at)
          OR (p_status = 'expiring' AND l.starts_at <= p_at AND p_at < l.expires_at AND l.expires_at <= p_at + interval '168 hours'))))
    ORDER BY t.tenant_id LIMIT (CASE WHEN p_limit BETWEEN 1 AND 100 THEN p_limit + 1 ELSE 0 END)
$search$;
ALTER FUNCTION public.platform_directory_search(text, text, timestamptz, text[], uuid, integer, text) OWNER TO medipos_platform_directory;
REVOKE CREATE ON SCHEMA public FROM medipos_platform_directory;
REVOKE ALL ON FUNCTION public.platform_directory_search(text, text, timestamptz, text[], uuid, integer, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.platform_directory_search(text, text, timestamptz, text[], uuid, integer, text) TO medipos_platform_overview_reader;

DO $privileges$
BEGIN
    IF EXISTS (
        SELECT 1 FROM pg_catalog.pg_proc p
        CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) a
        WHERE p.oid = 'public.platform_directory_search(text,text,timestamptz,text[],uuid,integer,text)'::regprocedure
          AND a.privilege_type = 'EXECUTE'
          AND a.grantee NOT IN (p.proowner, 'medipos_platform_overview_reader'::regrole::oid)
    ) OR EXISTS (
        SELECT 1 FROM pg_catalog.pg_roles r
        WHERE r.rolname IN ('medipos_platform_directory', 'medipos_platform_overview_reader')
          AND (has_schema_privilege(r.oid, 'public', 'CREATE') OR EXISTS (
              SELECT 1 FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
              WHERE n.nspname = 'public' AND c.relkind IN ('r','p','v','m','f')
                AND (has_table_privilege(r.oid,c.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
                  OR has_any_column_privilege(r.oid,c.oid,'INSERT,UPDATE,REFERENCES') OR EXISTS (
                      SELECT 1 FROM pg_catalog.pg_attribute a
                      WHERE a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
                        AND has_column_privilege(r.oid,c.oid,a.attnum,'SELECT')
                        AND (r.rolname = 'medipos_platform_overview_reader' OR (c.relname,a.attname) NOT IN (
                            ('tenants','tenant_id'), ('tenants','trading_name'), ('tenants','created_at'),
                            ('licenses','tenant_id'), ('licenses','status'), ('licenses','starts_at'), ('licenses','expires_at'),
                            ('memberships','tenant_id'), ('memberships','role'), ('memberships','user_id'), ('memberships','created_at'), ('memberships','id'),
                            ('users','id'), ('users','display_name'), ('users','email'),
                            ('initial_owner_invitations','tenant_id'), ('initial_owner_invitations','status'),
                            ('initial_owner_invitations','normalized_email'), ('initial_owner_invitations','created_at'), ('initial_owner_invitations','id'))))
                ))
          )
    ) THEN
        RAISE EXCEPTION 'Unexpected effective platform directory privileges';
    END IF;
END;
$privileges$;
