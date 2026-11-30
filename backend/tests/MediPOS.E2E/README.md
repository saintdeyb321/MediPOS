# B-02 · Piloto aislado de MediPOS

Proyecto opt-in fuera de la solución principal. xUnit y Testcontainers reutilizan el fixture PostgreSQL y el seed de estructura de Integración. Playwright .NET 1.64.1 (MIT, NuGet con lockfile) automatiza Chromium y comparte las cookies del contexto con las consultas directas. El código HTTP y comercial es el de MediPOS. La sesión de identidad sintética existe exclusivamente en este ejecutable de pruebas. Usa cookie, keyring, HTTPS y antiforgery reales. [Paquete y licencia](https://www.nuget.org/packages/Microsoft.Playwright/1.64.1)

## Ejecución del operador

En `ci/postgres-diagnostics-8bc6b4c`, GitHub inicia **B-02 isolated browser pilot** si el push cambia el workflow o `backend/tests/MediPOS.E2E/**`. Comprueba el resumen del SHA revisado y evita un segundo dispatch si ya se inició por push. Para otros cambios, ejecuta el dispatch una sola vez si está disponible. Si falta el registro en la rama por defecto, usa el runner aislado descrito abajo. El workflow existente de backend y su gate son independientes. [Regla de dispatch](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow)

Si el workflow aún no se puede despachar, usar el mismo proyecto desde un checkout limpio del SHA revisado en un runner Linux autorizado. Requiere Docker local operativo por socket Unix, Bash, PowerShell 7 para el instalador, SDK 10.0.402 activo y Node 24.18.1. Usar un perfil de runner sin credenciales privadas, overrides de ASP.NET/PostgreSQL/Docker ni archivo `.testcontainers.properties`. Descarga de herramientas e imagen oficial solo en ese runner.

```bash
set -euo pipefail
test -z "$(git status --porcelain)"
test -S /var/run/docker.sock
test "$(dotnet --version)" = '10.0.402'
test "$(node --version)" = 'v24.18.1'
docker --host unix:///var/run/docker.sock info --format '{{.ServerVersion}}'
export MEDIPOS_E2E_SHA="$(git rev-parse HEAD)"
run_dir="$(mktemp -d)"
(cd frontend && npm ci)
(cd backend &&
  dotnet restore tests/MediPOS.E2E/MediPOS.E2E.csproj --locked-mode &&
  dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore &&
  pwsh tests/MediPOS.E2E/bin/Debug/net10.0/playwright.ps1 install --with-deps chromium)
for mode in legacy direct pricing opening access; do
  export MEDIPOS_E2E_MODE="$mode"
  export MEDIPOS_E2E_BUILD="$run_dir/frontend-$mode"
  flag=false
  if [[ "$mode" == direct || "$mode" == pricing ]]; then flag=true; fi
  (cd frontend && VITE_MB02_DIRECT_POSTING="$flag" npm run build -- --outDir "$MEDIPOS_E2E_BUILD")
  report="$run_dir/b02-$mode.log"
  code=0
  (cd backend && dotnet tests/MediPOS.E2E/bin/Debug/net10.0/MediPOS.E2E.dll -showLiveOutput) >"$report" 2>&1 || code=$?
  grep -Eo 'B02 (SHA [a-f0-9]{40} BUILD [a-f0-9]{64} MODE (legacy|direct|pricing|opening|access)|POSTGRES 18[0-9]{4} ORIGIN https://localhost:[0-9]{1,5} ROLE medipos_test_runtime|P[0-5] START|P[0-2] PASS|P3 PASS CASH_HISTORY_AND_RECOVERY|P4 PASS POS_PAY_TICKET_VOID|P5 PASS CATALOG_SEARCH_WRITE_IMPORT|(PRICING|OPENING|ACCESS) (START|PASS)|DIRECT (RECEIPT|CHECKOUT) (START|PASS)|DIRECT CHECKOUT PHASE (DRAWER|CHOICE|NAVIGATION|NAVTOCASH|NAVTOPOS|CARTRETAINED|UNSENTRELOAD|PAYMENT|LOSTACK|RECOVERY|TICKET|PERSISTENCE|DENIAL|VOIDCLOSE|REVERSED) (START|PASS|FAIL))$' "$report" >"$run_dir/$mode.summary" || true
  rm -f -- "$report"
  cat "$run_dir/$mode.summary"
  test "$code" -eq 0
  grep -Eq "^B02 SHA $MEDIPOS_E2E_SHA BUILD [a-f0-9]{64} MODE $mode$" "$run_dir/$mode.summary"
  grep -Eq '^B02 POSTGRES 18[0-9]{4} ORIGIN https://localhost:[0-9]{1,5} ROLE medipos_test_runtime$' "$run_dir/$mode.summary"
  if [[ "$mode" == legacy ]]; then
    for phase in 0 1 2; do grep -Fxq "B02 P$phase PASS" "$run_dir/$mode.summary"; done
    grep -Fxq 'B02 P3 PASS CASH_HISTORY_AND_RECOVERY' "$run_dir/$mode.summary"
    grep -Fxq 'B02 P4 PASS POS_PAY_TICKET_VOID' "$run_dir/$mode.summary"
    grep -Fxq 'B02 P5 PASS CATALOG_SEARCH_WRITE_IMPORT' "$run_dir/$mode.summary"
  elif [[ "$mode" == direct ]]; then
    grep -Fxq 'B02 DIRECT RECEIPT PASS' "$run_dir/$mode.summary"
    grep -Fxq 'B02 DIRECT CHECKOUT PASS' "$run_dir/$mode.summary"
  elif [[ "$mode" == pricing ]]; then
    grep -Fxq 'B02 PRICING PASS' "$run_dir/$mode.summary"
  elif [[ "$mode" == opening ]]; then
    grep -Fxq 'B02 OPENING PASS' "$run_dir/$mode.summary"
  else
    grep -Fxq 'B02 ACCESS PASS' "$run_dir/$mode.summary"
  fi
done
```

Los hitos identifican SHA, manifiesto SHA-256 (rutas ordenadas y hashes), versión PostgreSQL, origen y última fase completada. El workflow solo publica esos hitos. Al investigar localmente, mantener cualquier salida de fallo bajo control del operador. Borrar el build de la carpeta temporal una vez registrada la evidencia.

El workflow B-02 ejecuta esos cinco modos y pwa en seis jobs aislados sobre el mismo SHA. Usa el bucle como alternativa en el runner de pruebas aislado. Solo `pricing` activa `Commerce:PresentationPricing:Enabled` en el host efímero. El piloto exige lectura de la proyección publicada, 409 de edición/cobro obsoletos, cobro en React, sincronización v2 por HTTP, replay, aislamiento, ticket y reversión. El envío v2 usa la API real del mismo contexto. La cola IndexedDB se caracteriza por separado y este runner mantiene bloqueados los service workers.

El modo `opening` usa React y la API real para revisar y registrar un conteo manual, recuperar la constancia tras perder el acuse, y contrastar lote, costo, movimiento, auditoría y ausencia de una compra nueva. El caso Excel se verifica en DOM y con el analizador existente. La prueba PostgreSQL `OpeningRollsBackPersistedRowsAndReceiptWhenSaveAcknowledgementFailsBeforeCommit` añade la negativa de rollback.

El modo `access` activa únicamente en el host de prueba los flags Gmail y sesiones extendidas. Reutiliza el proveedor OIDC firmado en memoria de las pruebas HTTPS, sin acceso externo, y valida reclamo por callback en PostgreSQL con usuario sin verificar y luego verificado. Exige membresía/horario/rol esperados, rechazo de otra sede y de operaciones Owner, acceso en React y fechas de sesión privilegiada sin renovación por GET. Carrera, revocación y rollback se comprueban en `GmailDesignationPostgreSqlTests`, y los bordes 4h/10h y el fin exclusivo de turno con el reloj de pruebas en la suite .NET focal.

## Fronteras del piloto

- El fixture selecciona un Docker local explícito, crea BD y contenedor propios con credenciales aleatorias y publica PostgreSQL en un puerto efímero ligado a loopback. Antes de migrar valida contenedor, destino, BD y motor. Formula el runtime desde la misma conexión y comprueba sus privilegios antes del seed. Infraestructura productiva conserva interceptor y RLS.
- API en HTTPS loopback y recursos privados temporales. Chromium usa contextos nuevos, bloqueo de WebSocket/service workers y proxy local sin salida, además de filtro de solicitudes por origen exacto. La confianza del TLS de prueba queda en esos contextos. El host corta el backchannel Google y los clientes HTTP registrados, y parte de configuración privada explícita en un content root nuevo. Plataforma y scheduler apagados. El fixture elimina su contenedor y el host elimina navegador, certificado y keyring propios.
- El seed usa tres Owners y un Cajero sintéticos en dos tenants y tres sedes. P0 comprueba React compilado, sesión, 401, 403 y CSRF sin escrituras. P1 abre caja desde React, comprueba 200/open/null y compara la fila con PostgreSQL y negativas por sede/tenant.
- P2 comprueba falta de fondos, pérdida de acuse, constancia y recepción con otra sesión. P3 exige 100→10 con pérdida de acuse de cierre, arqueo por URL y desde Cierres con entrada limpia, una auditoría y ausencia en Activas. P4 cubre POS móvil con teclado/touch, borrador y versión obsoleta, venta mixta con pérdida de acuse, ticket/impresión, anulación, reversiones y negativas/paginación de Cierres.
- P5 usa otro tenant sintético. Comprueba filtro de ingredientes y comodines literales antes de paginar, negativas por rol y tenant, altas local/global, corrección auditada, precios y presentaciones exactos, 409 por versiones obsoletas, recuperación de alta e XLSX parcial con acuses perdidos, paginación de filas y cero movimientos de inventario.

Para añadir recorridos L-06A–I, reutilizar `BrowserHost` y los escenarios de seed mínimos del fixture, y verificar las filas pertinentes desde otro scope runtime. Probar permisos con contextos e identidades distintos. Los escenarios de service worker de L-06I requieren extender el aislamiento del navegador antes de habilitar workers; el piloto actual cubre conexión real y recuperación con recarga. B-03 conserva la aprobación independiente de integraciones externas.

### Piloto aislado con Service Worker

El workflow incluye el modo pwa. Para diagnosticarlo por separado, reutiliza el runner efímero, Chromium, Docker y un build legacy del mismo SHA. Desde backend, con el directorio absoluto del build en MEDIPOS_E2E_BUILD y el SHA en MEDIPOS_E2E_SHA:

```bash
export MEDIPOS_E2E_MODE=pwa
pwa_log="$(mktemp)"
trap 'rm -f -- "$pwa_log"' EXIT
status=0
dotnet tests/MediPOS.E2E/bin/Debug/net10.0/MediPOS.E2E.dll -showLiveOutput >"$pwa_log" 2>&1 || status=$?
summary="$(awk '
  sub(/^[[:blank:]]*MediPOS[.]E2E[.]CashPilotTests[.]CashPilotsOnRealStack \[OUTPUT\] /, "") &&
  /^B02 (SHA [a-f0-9]{40} BUILD [a-f0-9]{64} MODE pwa|POSTGRES 18[0-9]{4} ORIGIN https:\/\/localhost:[0-9]{1,5} ROLE medipos_test_runtime|PWA (START|PASS))$/ {print}
' "$pwa_log")"
printf '%s\n' "$summary"
test "$status" -eq 0 && grep -Fxq 'B02 PWA START' <<< "$summary" && grep -Fxq 'B02 PWA PASS' <<< "$summary"
```

Para aprobar este recorrido, comprueba el SHA, hash del build, modo, motor y runtime en el resumen. Este modo instala el worker real, prueba fallback sin conectividad y rechaza salidas a otro puerto. Usa un proxy sumidero, el único origen efímero y una clave TLS sintética fijada. Un contexto nuevo debe carecer de esa caché. La aceptación del checkout offline integrado se incorpora después del Control MB02.
