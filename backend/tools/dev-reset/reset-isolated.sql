-- One statement for PostgreSQL single-user DEV maintenance. The operator's
-- wrapper pins the stopped PGDATA, system identifier and private allowlist UUID.
DO $reset$
DECLARE
    target_tables constant text[] := ARRAY[{{RESET_TABLES}}]::text[];
    maintainer constant uuid := '{{ADMIN_USER_ID}}';
    target_system constant bigint := {{SYSTEM_IDENTIFIER}};
    target_path constant text := '{{PGDATA}}';
    admin public.users%ROWTYPE;
    names text[];
    trigger_row record;
    table_name text;
    row_count bigint;
BEGIN
    IF current_database() <> 'medipos_dev' OR current_user <> 'postgres' OR inet_server_addr() IS NOT NULL
        OR current_setting('port') <> '5434' OR lower(replace(current_setting('data_directory'), chr(92), '/')) <> lower(target_path)
        OR (SELECT system_identifier FROM pg_control_system()) <> target_system
        OR current_setting('server_version_num')::integer NOT BETWEEN 180000 AND 189999
        OR EXISTS (SELECT FROM pg_database WHERE datname = 'medipos_lab') THEN
        RAISE EXCEPTION 'Unexpected standalone DEV destination';
    END IF;
    SELECT array_agg(relname::text ORDER BY relname::text COLLATE "C") INTO names FROM pg_class
      WHERE relnamespace = 'public'::regnamespace AND relkind = 'r' AND relname <> '__EFMigrationsHistory';
    IF names IS DISTINCT FROM target_tables OR cardinality(names) <> 66
        OR (SELECT count(*) FROM public."__EFMigrationsHistory") <> 49
        OR (SELECT max("MigrationId") FROM public."__EFMigrationsHistory") <> '20261201010000_AddTenantExportParts'
        OR EXISTS (SELECT FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relkind IN ('S','m','f','p','v'))
        OR EXISTS (SELECT FROM pg_event_trigger) OR EXISTS (SELECT FROM pg_publication) OR EXISTS (SELECT FROM pg_foreign_server)
        OR (SELECT array_agg(extname::text ORDER BY extname) FROM pg_extension) <> ARRAY['pg_trgm','plpgsql','unaccent']::text[]
        OR (SELECT count(*) FROM pg_class WHERE relnamespace = 'public'::regnamespace AND relrowsecurity AND relforcerowsecurity) <> 61
        OR EXISTS (SELECT FROM pg_roles WHERE rolname = 'medipos_runtime' AND (rolsuper OR rolbypassrls OR rolcreatedb OR rolcreaterole)) THEN
        RAISE EXCEPTION 'Unreviewed DEV schema or authority';
    END IF;
    SELECT * INTO STRICT admin FROM public.users WHERE id = maintainer AND lower(email) = '{{ADMIN_EMAIL}}'
      AND google_email_verified AND length(google_subject) > 0;
    IF (SELECT count(*) FROM public.users WHERE lower(email) = '{{ADMIN_EMAIL}}' AND google_email_verified) <> 1 THEN
        RAISE EXCEPTION 'Verified Superadmin identity is ambiguous';
    END IF;
    CREATE TEMP TABLE reviewed_truncate_guards ON COMMIT DROP AS
      SELECT c.relname, t.tgname, t.tgenabled FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid
      WHERE c.relnamespace = 'public'::regnamespace AND c.relname = ANY(target_tables) AND NOT t.tgisinternal AND t.tgtype::integer & 32 <> 0;
    IF (SELECT count(*) FROM pg_temp.reviewed_truncate_guards) <> 23 OR EXISTS (SELECT FROM pg_temp.reviewed_truncate_guards WHERE tgenabled <> 'O') THEN
        RAISE EXCEPTION 'Unexpected TRUNCATE guards';
    END IF;
    FOR trigger_row IN SELECT * FROM pg_temp.reviewed_truncate_guards LOOP
        EXECUTE format('ALTER TABLE public.%I DISABLE TRIGGER %I', trigger_row.relname, trigger_row.tgname);
    END LOOP;
    EXECUTE 'TRUNCATE TABLE ' || (SELECT string_agg(format('public.%I', item), ', ') FROM unnest(target_tables) AS tables(item)) || ' RESTRICT';
    FOR trigger_row IN SELECT * FROM pg_temp.reviewed_truncate_guards LOOP
        EXECUTE format('ALTER TABLE public.%I ENABLE TRIGGER %I', trigger_row.relname, trigger_row.tgname);
    END LOOP;
    FOREACH table_name IN ARRAY target_tables LOOP
        EXECUTE format('SELECT count(*) FROM public.%I', table_name) INTO row_count;
        IF row_count <> 0 THEN RAISE EXCEPTION 'Unexpected rows after reset: %', table_name; END IF;
    END LOOP;
    RAISE NOTICE 'Verified 66 empty application tables before identity restoration';
    INSERT INTO public.users SELECT admin.*;
    IF (SELECT count(*) FROM public.users) <> 1 OR NOT EXISTS (SELECT FROM public.users WHERE id = maintainer AND google_email_verified) THEN
        RAISE EXCEPTION 'Verified Superadmin identity was not restored exactly';
    END IF;
    RAISE NOTICE 'Verified one original Google identity and zero commercial rows';
END $reset$;
