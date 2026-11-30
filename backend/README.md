# MediPOS backend

La solución `MediPOS.sln` usa .NET 10, ASP.NET Core, EF Core, Npgsql y PostgreSQL 18. Consulta el [estado del MVP](../docs/CURRENT_STATE.md) antes de planificar cambios.

## Arrancar DEV

Desde `backend/`, con `frontend/dist` compilado:

```powershell
dotnet build MediPOS.sln
dotnet run --project src/MediPOS.Api --launch-profile https-local
```

Usa el PostgreSQL DEV existente en loopback 5432, `medipos_dev` y el rol restringido `medipos_runtime`. Mantén la conexión, Google OIDC, Data Protection y la allowlist en configuración privada. El perfil sirve la SPA y la API en [HTTPS localhost:7243](https://localhost:7243/) con el certificado local confiable. Verifica que el puerto esté libre antes de iniciar otra instancia. `/health/ready` comprueba conectividad del runtime. Si Plataforma está habilitada, `/platform/session` anónimo devuelve 401.

## Validar cambios

Para un cambio funcional, ejecuta build y pruebas focalizadas (`dotnet test tests/MediPOS.UnitTests --no-build --filter "FullyQualifiedName~Nombre"`). Ejecuta las pruebas de arquitectura cuando cambien dependencias y EF offline cuando cambie el modelo. Usa PostgreSQL real con datos de pruebas y destino aislado autorizado para persistencia, RLS y concurrencia. Las comprobaciones de DEV son de solo lectura salvo autorización expresa.

Contratos HTTP en `src/MediPOS.Api` y OpenAPI de Development. Para recuperación, consulta el [runbook](../docs/BACKUP_RECOVERY_RUNBOOK.md) y el [procedimiento S4 de DEV](../docs/MEDIPOS_AUDITORIA_SUPERADMIN_V2_PLAN_CIERRE.md#9-correctivos-acotados-y-procedimiento-s4-preparado-base-e61cf352-2026-10-30). La [referencia histórica del backend](README.history.md) conserva matrices de API, procedimientos anteriores y resultados fechados.

## Aprovisionamiento opt-in de designaciones Gmail

Solo en un destino aislado autorizado, verifica primero la identidad del destino con `current_database()` y el historial EF. Comprueba que `public.gmail_employee_designations` exista desde la migración 43 con RLS habilitada y forzada, y que el rol runtime tenga LOGIN, carezca de SUPERUSER/BYPASSRLS y sea distinto del dueño de la tabla. Usa la cuenta de aprovisionamiento temporal y confirma el destino y el identificador del rol antes de aprobar el GRANT.

En `psql`, con `qa_runtime` definido mediante `-v qa_runtime=<rol-runtime-del-destino-autorizado>` y `-v ON_ERROR_STOP=1`:

```sql
BEGIN;
GRANT SELECT, INSERT, UPDATE (status, membership_id, completed_at)
    ON TABLE public.gmail_employee_designations TO :"qa_runtime";
SELECT current_database(), relrowsecurity, relforcerowsecurity
FROM pg_class WHERE oid = 'public.gmail_employee_designations'::regclass;
SELECT rolcanlogin, rolsuper, rolbypassrls
FROM pg_roles WHERE rolname = :'qa_runtime';
SELECT has_table_privilege(:'qa_runtime', 'public.gmail_employee_designations', 'SELECT') AS can_select,
       has_table_privilege(:'qa_runtime', 'public.gmail_employee_designations', 'INSERT') AS can_insert,
       has_table_privilege(:'qa_runtime', 'public.gmail_employee_designations', 'UPDATE') AS can_update_table,
       has_table_privilege(:'qa_runtime', 'public.gmail_employee_designations', 'DELETE') AS can_delete,
       has_table_privilege(:'qa_runtime', 'public.gmail_employee_designations', 'TRUNCATE') AS can_truncate;
SELECT attname, has_column_privilege(:'qa_runtime', attrelid, attnum, 'UPDATE') AS can_update
FROM pg_attribute
WHERE attrelid = 'public.gmail_employee_designations'::regclass AND attnum > 0 AND NOT attisdropped
ORDER BY attnum;
```

Confirma con `COMMIT` solo cuando la salida acredite RLS forzada, rol restringido, SELECT/INSERT y UPDATE efectivo únicamente en las tres columnas. Usa `ROLLBACK` ante cualquier discrepancia, incluido un permiso heredado más amplio. Con el runtime y dos tenants aislados, ejecuta `GmailDesignationPostgreSqlTests` para comprobar alcance, reclamo concurrente, revocación y rollback. Verifica el callback OIDC con proveedor sintético y `GoogleAuthenticationHttpTests`. Los escenarios de propiedad y expiración usan `GoogleAuthenticationConfigurationTests` y el host HTTPS de pruebas. Los flags permanecen desactivados hasta la aceptación aislada y el GO independiente.
