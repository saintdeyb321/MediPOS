-- Run with ON_ERROR_STOP, in a single transaction, on the authorized target only.
-- Set the exact restricted runtime role with psql -v runtime=ROLE.
SELECT pg_catalog.set_config('medipos.catalog_search_runtime', :'runtime', true) AS checked_runtime \gset
DO $roles$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_catalog.pg_roles r
        WHERE r.rolname = current_setting('medipos.catalog_search_runtime')
          AND NOT (r.rolsuper OR r.rolbypassrls OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication)
          AND NOT pg_catalog.pg_has_role(r.oid, 'medipos_catalog_reviewer', 'MEMBER')
          AND NOT pg_catalog.pg_has_role(r.oid, 'medipos_catalog_importer', 'MEMBER')
          AND NOT pg_catalog.pg_has_role(r.oid, 'medipos_catalog_publisher', 'MEMBER')
          AND NOT pg_catalog.has_any_column_privilege(r.oid, 'public.official_catalog_publications', 'SELECT')
    ) OR NOT EXISTS (
        SELECT 1 FROM pg_catalog.pg_roles r WHERE r.rolname = 'medipos_catalog_reviewer'
          AND NOT (r.rolcanlogin OR r.rolsuper OR r.rolbypassrls OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication)
          AND NOT pg_catalog.has_schema_privilege(r.oid, 'public', 'CREATE')
    ) THEN
        RAISE EXCEPTION 'Unexpected catalog search roles';
    END IF;
END;
$roles$;

GRANT CREATE ON SCHEMA public TO medipos_catalog_reviewer;
CREATE OR REPLACE FUNCTION public.published_digemid_products(p_code text)
RETURNS TABLE(global_product_id uuid)
LANGUAGE sql STABLE SECURITY DEFINER
SET search_path = pg_catalog, pg_temp
SET row_security = on
AS $lookup$
    SELECT origin.global_product_id
    FROM public.official_catalog_publications origin
    WHERE p_code COLLATE "C" ~ '^[0-9]{1,32}$'
      AND origin.source_code = 'digemid_opm' AND origin.official_identity = p_code
$lookup$;
ALTER FUNCTION public.published_digemid_products(text) OWNER TO medipos_catalog_reviewer;
REVOKE CREATE ON SCHEMA public FROM medipos_catalog_reviewer;
REVOKE ALL ON FUNCTION public.published_digemid_products(text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.published_digemid_products(text) TO :"runtime";
DO $acl$
BEGIN
    IF EXISTS (
        SELECT 1 FROM pg_catalog.pg_proc p
        CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) a
        WHERE p.oid = 'public.published_digemid_products(text)'::regprocedure
          AND a.privilege_type = 'EXECUTE'
          AND a.grantee NOT IN (p.proowner, pg_catalog.to_regrole(current_setting('medipos.catalog_search_runtime'))::oid)
    ) THEN
        RAISE EXCEPTION 'Unexpected catalog search grants';
    END IF;
END;
$acl$;
