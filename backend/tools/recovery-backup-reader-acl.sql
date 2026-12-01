-- Apply on a separately approved database after schema migrations and before provisioning the backup reader.
-- psql -X --set=ON_ERROR_STOP=1 --single-transaction -f recovery-backup-reader-acl.sql
-- The historical offline migration's SELECT,INSERT privilege probe matched either privilege.
REVOKE INSERT ON public.offline_sale_conflicts FROM pg_read_all_data;
REVOKE UPDATE (status, resolved_at_utc, resolved_by_membership_id, resolution_code, resolution_note)
    ON public.offline_sale_conflicts FROM pg_read_all_data;

DO $guard$
BEGIN
    IF NOT has_table_privilege('pg_read_all_data','public.offline_sale_conflicts','SELECT') OR
       has_table_privilege('pg_read_all_data','public.offline_sale_conflicts','INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER') OR
       has_any_column_privilege('pg_read_all_data','public.offline_sale_conflicts','INSERT,UPDATE,REFERENCES') THEN
        RAISE EXCEPTION 'Unexpected privileges on offline conflicts for the predefined reader role';
    END IF;
END;
$guard$;
