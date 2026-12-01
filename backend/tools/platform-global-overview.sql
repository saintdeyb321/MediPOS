-- Install as a trusted administrator on an explicitly approved database.
-- Usage: psql -X --set=ON_ERROR_STOP=1 --set=runtime_role=<restricted-runtime> --single-transaction -f platform-global-overview.sql
CREATE ROLE medipos_platform_overview NOLOGIN NOINHERIT NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION;
GRANT USAGE, CREATE ON SCHEMA public TO medipos_platform_overview;
GRANT SELECT (tenant_id) ON public.tenants TO medipos_platform_overview;
GRANT SELECT (tenant_id, status, starts_at, expires_at) ON public.licenses TO medipos_platform_overview;
GRANT SELECT (tenant_id, role, is_active) ON public.memberships TO medipos_platform_overview;
GRANT SELECT (tenant_id, status) ON public.initial_owner_invitations TO medipos_platform_overview;

-- These policies apply only to the function owner. Do not grant the role to the runtime.
CREATE POLICY platform_overview_license_read ON public.licenses FOR SELECT TO medipos_platform_overview USING (true);
CREATE POLICY platform_overview_membership_read ON public.memberships FOR SELECT TO medipos_platform_overview USING (true);
CREATE POLICY platform_overview_invitation_read ON public.initial_owner_invitations FOR SELECT TO medipos_platform_overview USING (true);

CREATE FUNCTION public.platform_global_overview(p_at timestamptz, p_operational text[])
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
      AND nullif(current_setting('medipos.platform_actor_id', true), '') IS NOT NULL
      AND nullif(current_setting('medipos.tenant_id', true), '') IS NULL
$overview$;
ALTER FUNCTION public.platform_global_overview(timestamptz, text[]) OWNER TO medipos_platform_overview;
REVOKE CREATE ON SCHEMA public FROM medipos_platform_overview;
REVOKE ALL ON FUNCTION public.platform_global_overview(timestamptz, text[]) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.platform_global_overview(timestamptz, text[]) TO :"runtime_role";
