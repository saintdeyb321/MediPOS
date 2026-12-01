-- Opt-in installation on an approved schema 49 database during a schema-change freeze.
-- psql -X --set=ON_ERROR_STOP=1 --single-transaction -f tenant-retirement-fence.sql
-- The controller stays NOLOGIN until independently provisioned. No runtime grants.
CREATE ROLE medipos_retirement_fence_owner NOLOGIN NOINHERIT NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION;
CREATE ROLE medipos_retirement_controller NOLOGIN NOINHERIT NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE NOREPLICATION;
GRANT USAGE ON SCHEMA public TO medipos_retirement_fence_owner, medipos_retirement_controller;

LOCK TABLE public.tenants IN ACCESS EXCLUSIVE MODE;

CREATE TABLE public.tenant_retirement_state (
    tenant_id uuid PRIMARY KEY REFERENCES public.tenants(tenant_id) DEFERRABLE INITIALLY DEFERRED,
    generation bigint NOT NULL DEFAULT 0 CHECK (generation IN (0, 1)),
    request_id uuid UNIQUE,
    frozen_at timestamptz,
    frozen_by name,
    CHECK ((generation = 0 AND request_id IS NULL AND frozen_at IS NULL AND frozen_by IS NULL)
        OR (generation = 1 AND request_id IS NOT NULL AND frozen_at IS NOT NULL
            AND frozen_by IS NOT NULL AND frozen_by = 'medipos_retirement_controller'))
);
ALTER TABLE public.tenant_retirement_state ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.tenant_retirement_state FORCE ROW LEVEL SECURITY;
CREATE POLICY retirement_state_owner ON public.tenant_retirement_state
    TO medipos_retirement_fence_owner USING (true) WITH CHECK (true);
GRANT SELECT, INSERT, UPDATE (generation, request_id, frozen_at, frozen_by)
    ON public.tenant_retirement_state TO medipos_retirement_fence_owner;
GRANT SELECT (tenant_id, status) ON public.electronic_documents TO medipos_retirement_fence_owner;
CREATE POLICY retirement_dispatch_guard ON public.electronic_documents FOR SELECT
    TO medipos_retirement_fence_owner USING (status IN ('dispatching','manual'));

CREATE FUNCTION public.tenant_retirement_guard() RETURNS trigger
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $body$
DECLARE
    subject uuid;
    current_generation bigint;
BEGIN
    IF TG_OP = 'TRUNCATE' THEN
        RAISE EXCEPTION 'Retirement fence does not authorize truncation' USING ERRCODE='55000';
    END IF;
    IF TG_OP = 'INSERT' AND TG_RELID = 'public.tenants'::regclass THEN
        INSERT INTO public.tenant_retirement_state(tenant_id) VALUES (NEW.tenant_id);
        RETURN NEW;
    END IF;
    IF TG_OP = 'UPDATE' THEN
        IF OLD.tenant_id IS NOT NULL AND OLD.tenant_id IS DISTINCT FROM NEW.tenant_id THEN
            RAISE EXCEPTION 'Retirement fence rejects reassignment' USING ERRCODE='55000';
        END IF;
    END IF;
    IF TG_OP = 'DELETE' THEN subject := OLD.tenant_id; ELSE subject := NEW.tenant_id; END IF;
    -- The creation receipt starts unbound. The same trigger guards its transition to a real tenant.
    IF subject IS NULL AND TG_RELID = 'public.platform_tenant_creation_requests'::regclass THEN
        IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
        RETURN NEW;
    END IF;
    -- Lock the existing row. In an older repeatable-read transaction a concurrent freeze raises
    -- serialization failure rather than admitting a write under a stale snapshot.
    SELECT generation INTO current_generation FROM public.tenant_retirement_state WHERE tenant_id=subject FOR SHARE;
    IF current_generation IS DISTINCT FROM 0 THEN
        RAISE EXCEPTION 'Tenant writes are frozen or retirement state is missing' USING ERRCODE='55000';
    END IF;
    IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
    RETURN NEW;
END;
$body$;

-- The inventory also fails a freeze if a migration adds an unguarded tenant writer.
CREATE FUNCTION public.tenant_retirement_fence_inventory_ok() RETURNS boolean
LANGUAGE sql STABLE SET search_path = pg_catalog, pg_temp AS $body$
    SELECT NOT EXISTS (
        SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
        WHERE n.nspname='public' AND c.relkind IN ('r','p','f')
          AND c.oid <> 'public.tenant_retirement_state'::regclass
          AND EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attname='tenant_id' AND NOT a.attisdropped)
          AND (c.relkind <> 'r' OR c.relispartition OR
              NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid=c.oid AND t.tgname='tenant_retirement_write_fence'
                  AND t.tgfoid='public.tenant_retirement_guard()'::regprocedure AND t.tgtype=31 AND t.tgenabled='A') OR
              NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid=c.oid AND t.tgname='tenant_retirement_truncate_fence'
                  AND t.tgfoid='public.tenant_retirement_guard()'::regprocedure AND t.tgtype=34 AND t.tgenabled='A'))
    );
$body$;

CREATE FUNCTION public.freeze_tenant_retirement(subject uuid, operation_id uuid) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $body$
DECLARE
    existing public.tenant_retirement_state%ROWTYPE;
BEGIN
    IF session_user <> 'medipos_retirement_controller' OR NOT EXISTS (
        SELECT 1 FROM pg_roles r WHERE r.rolname=session_user
          AND NOT (r.rolsuper OR r.rolbypassrls OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolinherit)
          AND NOT EXISTS (SELECT 1 FROM pg_auth_members WHERE member=r.oid OR roleid=r.oid)
    ) THEN
        RAISE EXCEPTION 'Independent retirement controller required' USING ERRCODE='42501';
    END IF;
    IF operation_id IS NULL OR operation_id='00000000-0000-0000-0000-000000000000'::uuid OR
       current_setting('transaction_isolation') <> 'read committed' OR NOT public.tenant_retirement_fence_inventory_ok() THEN
        RAISE EXCEPTION 'Retirement freeze preflight failed' USING ERRCODE='55000';
    END IF;
    SELECT * INTO existing FROM public.tenant_retirement_state WHERE tenant_id=subject FOR UPDATE;
    IF NOT FOUND THEN RAISE EXCEPTION 'Retirement state is missing' USING ERRCODE='55000'; END IF;
    IF existing.generation = 1 THEN
        IF existing.request_id = operation_id THEN RETURN existing.generation; END IF;
        RAISE EXCEPTION 'Retirement is bound to an earlier request' USING ERRCODE='55000';
    END IF;
    -- Dispatch commits its intent before contacting a provider. The exclusive row lock waits
    -- for that transaction, then rejects freeze while any committed dispatch can be in flight.
    IF EXISTS (SELECT 1 FROM public.electronic_documents WHERE tenant_id=subject AND status IN ('dispatching','manual')) THEN
        RAISE EXCEPTION 'Retirement cannot freeze an unresolved fiscal dispatch' USING ERRCODE='55000';
    END IF;
    UPDATE public.tenant_retirement_state SET generation=1, request_id=operation_id,
        frozen_at=clock_timestamp(), frozen_by=session_user WHERE tenant_id=subject;
    RETURN 1;
END;
$body$;

REVOKE ALL ON FUNCTION public.tenant_retirement_fence_inventory_ok(), public.tenant_retirement_guard(),
    public.freeze_tenant_retirement(uuid, uuid) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION public.tenant_retirement_fence_inventory_ok() TO medipos_retirement_fence_owner;
GRANT CREATE ON SCHEMA public TO medipos_retirement_fence_owner;
ALTER FUNCTION public.tenant_retirement_guard() OWNER TO medipos_retirement_fence_owner;
ALTER FUNCTION public.freeze_tenant_retirement(uuid, uuid) OWNER TO medipos_retirement_fence_owner;
REVOKE CREATE ON SCHEMA public FROM medipos_retirement_fence_owner;
GRANT EXECUTE ON FUNCTION public.freeze_tenant_retirement(uuid, uuid) TO medipos_retirement_controller;

DO $install$
DECLARE
    scope_table record;
BEGIN
    FOR scope_table IN
        SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
        WHERE n.nspname='public' AND c.relkind='r' AND NOT c.relispartition
          AND c.oid <> 'public.tenant_retirement_state'::regclass
          AND EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid=c.oid AND a.attname='tenant_id' AND NOT a.attisdropped)
        ORDER BY c.oid
    LOOP
        EXECUTE format('CREATE TRIGGER tenant_retirement_write_fence BEFORE INSERT OR UPDATE OR DELETE ON public.%I
            FOR EACH ROW EXECUTE FUNCTION public.tenant_retirement_guard()', scope_table.relname);
        EXECUTE format('ALTER TABLE public.%I ENABLE ALWAYS TRIGGER tenant_retirement_write_fence', scope_table.relname);
        EXECUTE format('CREATE TRIGGER tenant_retirement_truncate_fence BEFORE TRUNCATE ON public.%I
            FOR EACH STATEMENT EXECUTE FUNCTION public.tenant_retirement_guard()', scope_table.relname);
        EXECUTE format('ALTER TABLE public.%I ENABLE ALWAYS TRIGGER tenant_retirement_truncate_fence', scope_table.relname);
    END LOOP;
    IF NOT public.tenant_retirement_fence_inventory_ok() THEN
        RAISE EXCEPTION 'Tenant retirement writer inventory is incomplete';
    END IF;
    IF has_schema_privilege('medipos_retirement_fence_owner','public','CREATE') OR
       has_schema_privilege('medipos_retirement_controller','public','CREATE') OR
       has_table_privilege('medipos_retirement_fence_owner','public.tenant_retirement_state','UPDATE,DELETE,TRUNCATE,TRIGGER') OR
       has_any_column_privilege('medipos_retirement_controller','public.tenant_retirement_state','SELECT,INSERT,UPDATE,REFERENCES') OR
       has_table_privilege('medipos_retirement_controller','public.tenant_retirement_state','DELETE,TRUNCATE,TRIGGER') THEN
        RAISE EXCEPTION 'Unexpected retirement role privileges';
    END IF;
END;
$install$;

-- Backfill last: the deferred FK leaves trigger events queued until this transaction commits.
INSERT INTO public.tenant_retirement_state(tenant_id) SELECT tenant_id FROM public.tenants;
