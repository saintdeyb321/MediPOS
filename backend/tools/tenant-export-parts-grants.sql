-- Apply only on an approved schema 49 target, using a restricted runtime role.
GRANT SELECT, INSERT ON public.tenant_export_parts TO :"runtime_role";
GRANT UPDATE (branch_id, actor_id, request_id, expires_at, protected_content)
    ON public.tenant_export_parts TO :"runtime_role";
