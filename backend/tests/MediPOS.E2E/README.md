# B-02 · Piloto aislado de MediPOS

RUN-77 añade el modo focal `foundations`: alta/admisión, estructura/personal y adopción de referencia/presentaciones/recuperación. Usa el mismo `BrowserHost` y fixture. En Windows puede indicarse `MEDIPOS_E2E_POSTGRES_BIN=C:/Program Files/PostgreSQL/18/bin` para usar los binarios PostgreSQL 18 ya instalados y Chrome instalado, sin Docker ni descargas. El adaptador crea su propio clúster temporal, credenciales aleatorias, base `medipos_e2e_*` y puerto alto solo loopback; nunca acepta un destino externo. Los demás modos conservan Testcontainers por defecto. Fijar `MEDIPOS_E2E_BUILD` y `MEDIPOS_E2E_SHA` como en el piloto; opcionalmente `MEDIPOS_E2E_EVIDENCE` señala una carpeta local para capturas/trazas de fallos sintéticos. El resumen B-02 de los seis modos de certificación no se sustituye por este focal.

Proyecto opt-in fuera de la solución principal. xUnit y Testcontainers reutilizan el fixture PostgreSQL y el seed de estructura de Integración. Playwright .NET 1.64.1 (MIT, NuGet con lockfile) automatiza Chromium y comparte las cookies del contexto con las consultas directas. El código HTTP y comercial es el de MediPOS. La sesión de identidad sintética existe exclusivamente en este ejecutable de pruebas. Usa cookie, keyring, HTTPS y antiforgery reales. [Paquete y licencia](https://www.nuget.org/packages/Microsoft.Playwright/1.64.1)

## Ejecución del operador

En `ci/postgres-diagnostics-8bc6b4c`, GitHub inicia **B-02 isolated browser pilot** si el push cambia el workflow o `backend/tests/MediPOS.E2E/**`. Comprueba el resumen del SHA revisado y evita un segundo dispatch si ya se inició por push. Para otros cambios, ejecuta el dispatch una sola vez si está disponible. Si falta el registro en la rama por defecto, usa el runner aislado descrito abajo. El workflow existente de backend y su gate son independientes. [Regla de dispatch](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow)

Si el workflow aún no se puede despachar, usar el mismo proyecto desde un checkout limpio del SHA revisado en un runner Linux autorizado. Requiere Docker local operativo por socket Unix, Bash, Python 3, PowerShell 7 para el instalador, SDK 10.0.402 activo y Node 24.18.1. Usar un perfil de runner sin credenciales privadas, overrides de ASP.NET/PostgreSQL/Docker ni archivo `.testcontainers.properties`. Descarga de herramientas e imagen oficial solo en ese runner.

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
for mode in legacy direct pricing opening access pwa; do
  export MEDIPOS_E2E_MODE="$mode"
  export MEDIPOS_E2E_BUILD="$run_dir/frontend-$mode"
  flag=false
  if [[ "$mode" == direct || "$mode" == pricing ]]; then flag=true; fi
  (cd frontend && VITE_MB02_DIRECT_POSTING="$flag" npm run build -- --outDir "$MEDIPOS_E2E_BUILD")
  xml="$run_dir/b02-$mode.xml"
  log="$run_dir/b02-$mode.log"
  code=0
  (cd backend && dotnet tests/MediPOS.E2E/bin/Debug/net10.0/MediPOS.E2E.dll -xml "$xml") >"$log" 2>&1 || code=$?
  status=0
  python3 backend/tests/MediPOS.E2E/b02_evidence.py "$xml" "$MEDIPOS_E2E_SHA" "$mode" "$code" || status=$?
  rm -f -- "$xml" "$log"
  test "$status" -eq 0
done
```

El verificador compartido lee únicamente el XML xUnit v3 de la prueba principal. El resumen identifica SHA, manifiesto SHA-256, motor, runtime y etapas permitidas. Ante errores, conserva los hitos permitidos y la primera etapa con una categoría o código fijo. El XML y la consola son temporales y quedan fuera del resumen. Borrar el build temporal al terminar.

El workflow B-02 ejecuta esos cinco modos y pwa en seis jobs aislados sobre el mismo SHA. Usa el bucle como alternativa en el runner de pruebas aislado. Solo `pricing` activa `Commerce:PresentationPricing:Enabled` en el host efímero. El piloto exige lectura de la proyección publicada, 409 de edición/cobro obsoletos, cobro en React, sincronización v2 por HTTP, replay, aislamiento, ticket y reversión. El envío v2 usa la API real del mismo contexto. La cola IndexedDB se caracteriza por separado. Los cinco modos comerciales mantienen bloqueado el Service Worker.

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

El workflow incluye el modo pwa. Para diagnosticarlo por separado, reutiliza el runner efímero, Chromium, Docker y un build del mismo SHA con VITE_MB02_DIRECT_POSTING=true y VITE_MB03_POS_OFFLINE=true. Desde backend, con el directorio absoluto del build en MEDIPOS_E2E_BUILD y el SHA en MEDIPOS_E2E_SHA:

```bash
export MEDIPOS_E2E_MODE=pwa
evidence_dir="$(mktemp -d)"
trap 'rm -f -- "$evidence_dir/test.xml" "$evidence_dir/runner.log"; rmdir -- "$evidence_dir"' EXIT
status=0
dotnet tests/MediPOS.E2E/bin/Debug/net10.0/MediPOS.E2E.dll -xml "$evidence_dir/test.xml" >"$evidence_dir/runner.log" 2>&1 || status=$?
python3 tests/MediPOS.E2E/b02_evidence.py "$evidence_dir/test.xml" "$MEDIPOS_E2E_SHA" "$MEDIPOS_E2E_MODE" "$status"
```

Para aprobar este recorrido, comprueba el SHA, hash del build, modo, motor y runtime en el resumen. Este modo instala el worker real, prueba fallback sin conectividad y rechaza salidas a otro puerto. Usa un proxy sumidero, el único origen efímero y una clave TLS sintética fijada. Un contexto nuevo debe carecer de esa caché. El modo también exige PWA POS START/PASS con preparación automática, F5, pérdida de acuse, replay, conflicto de stock entre dos instalaciones, revocación y efectos leídos en PostgreSQL.

El mismo modo exige PWA POS RESTART/UPGRADE/ONLINE_ACK PASS. Detiene y reinicia la API efímera en el mismo origen conservando PostgreSQL, su TLS y el navegador. La sesión se vuelve a emitir con el fixture, el cursor v1 se verifica inválido para v2 y el outbox conserva UUID, payload y hash. Un acuse de checkout online ocultado después del HTTP real bloquea nuevas ventas offline hasta recuperar el ticket original.
