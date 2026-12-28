# MediPOS backend

La solución `MediPOS.sln` usa .NET 10, ASP.NET Core, EF Core, Npgsql y PostgreSQL 18. Consulta el [estado del MVP](../docs/CURRENT_STATE.md) antes de planificar cambios.

## Arrancar DEV

Desde la terminal PowerShell de VS Code, con PostgreSQL DEV en ejecución:

```powershell
Set-Location C:\Proyectos\MediPOS
& .\backend\tools\start-dev.ps1
```

El script compila `frontend/dist` y ejecuta el proyecto con el perfil `https-local`, ASP.NET Core Development y `LocalFrontend`. Abre [HTTPS localhost:7243](https://localhost:7243/) con el certificado local confiable. PostgreSQL DEV persiste en `127.0.0.1:5434`, base `medipos_dev`, rol `medipos_runtime` y TLS VerifyFull. Los ajustes de ejecución local de Plataforma conservan su acceso existente dentro de HTTPS loopback. La conexión, Google OIDC, cookies, Data Protection y la allowlist siguen en la configuración privada.

Usa Ctrl+C en esa terminal para detener la API. Para retomar desde VS Code una instancia iniciada en segundo plano, ejecuta `& .\backend\tools\start-dev.ps1 -Stop` y luego el arranque normal. Para iterar sobre C#, el modo `& .\backend\tools\start-dev.ps1 -Watch` usa Hot Reload cuando es compatible y reinicia en los demás casos. Si el cambio requiere esquema, coordina la migración específica antes de iniciar el código que lo consume. Para React, sigue el [README del frontend](../frontend/README.md). Comprueba `/health/ready`, la SPA y el flujo afectado al terminar. Las publicaciones separadas quedan para ensayos o certificación.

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

## Aprovisionamiento de resolución de avisos

Tras aplicar la migración 47 en un destino autorizado, el aprovisionador debe conceder el permiso al runtime verificado. Una coincidencia de permisos en otras tablas ya no otorga autoridad de resolución. Comprueba el destino y exige un rol con LOGIN, sin membresías, SUPERUSER ni BYPASSRLS, distinto del dueño de notifications. Comprueba ENABLE/FORCE RLS y las políticas USING/WITH CHECK antes del cambio.

En psql, con runtime definido por el operador para ese destino:

```sql
GRANT SELECT, INSERT ON public.notifications, public.notification_read_states TO :"runtime";
GRANT UPDATE (resolved_at) ON public.notifications TO :"runtime";
```

Verifica UPDATE por columna solo para resolved_at y ausencia de UPDATE de tabla, DELETE y TRUNCATE. El trigger debe rechazar una segunda resolución, el cambio de contenido y los DELETE. Mantén las lecturas inmutables. Rollback de 47 conserva la revocación de permisos inferidos. El script DEV ya contempla el permiso de columna al detectar esa columna pero requiere autorización separada para ejecutarse.


## Catálogo oficial DIGEMID

La carga de un XLSX exige una exportación aprobada del Observatorio, versión y cobertura identificadas, permiso de reutilización verificable y dos huellas SHA-256. Conservar el original fuera de Git. En la configuración privada de OfficialCatalogWeb, asociar el XLSX mediante OriginalWorkbookSha256 y su salida normalizada mediante Sha256, además de la fuente, versión y evidencia de reutilización. Véase [RUN-69](../docs/audit/rfa/VALIDATION.md#run-69--catálogo-digemid-y-control-dev) para los dos hashes observados en la muestra. Los roles web de carga, revisión y publicación se conceden explícitamente y usan tres credenciales PostgreSQL restringidas distintas de la comercial.

En Plataforma → Catálogo global → Actualizar catálogo DIGEMID, elige la versión autorizada y el XLSX original. Pulsa Validar archivo y revisa los conteos. Si se pierde la respuesta, usa Consultar estado de esta versión. La comparación usa otra versión validada cuando existe. Corrige las excepciones y confirma solo revisiones verificadas. Las operaciones de una página se pueden agrupar en una sola confirmación, y una respuesta incierta exige volver a consultar las mismas revisiones. Los comercios consultan las referencias publicadas desde Productos → Catálogo global y completan localmente precios y presentaciones al adoptar.

La búsqueda por código DIGEMID publicado y las actualizaciones de referencias oficiales ya publicadas desde la interfaz requieren completar y acreditar sus respectivos contratos. El lector global SaaS exige TLS VerifyFull sobre el destino DEV y aprovisionamiento independiente antes de activar sus flags.
