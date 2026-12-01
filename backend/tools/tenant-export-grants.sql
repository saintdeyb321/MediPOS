-- Apply separately as a trusted administrator, only on an approved target after the custody migration.
-- psql -X --set=ON_ERROR_STOP=1 --set=runtime_role=<restricted-runtime> --single-transaction -f tenant-export-grants.sql
GRANT SELECT, INSERT ON public.tenant_export_artifacts TO :"runtime_role";
GRANT UPDATE (branch_id, actor_id, request_id, expires_at, protected_content)
    ON public.tenant_export_artifacts TO :"runtime_role";
