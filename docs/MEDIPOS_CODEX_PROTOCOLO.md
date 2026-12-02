# MediPOS · Protocolo Codex ligero v1.2

Vigente para Sol y Astra. Reduce contexto y retrabajo, no razonamiento, alcance funcional ni QA. Complementa AGENTS.md; no sustituye SPEC, ARCHITECTURE, ADR ni las decisiones aprobadas. El operador autoriza el trabajo; el paquete activo delimita qué modificar.

## Inicio mínimo

- Verifica `git rev-parse HEAD`, `git status --short` y `git diff --stat`; conserva cambios locales. Aplica AGENTS.md raíz y el de cada ámbito afectado. Lee la sección activa de `docs/audit/rfa/CHECKPOINT.md`, el paquete activo y solo las secciones pertinentes de CURRENT_STATE/SPEC/ARCHITECTURE/ADR. No releer los planes completos, la matriz de 156 UC ni auditorías históricas si el contrato o hallazgo no lo exige.
- Localiza consumidores con `rg`/`git grep` y lee métodos, contratos, tests y diffs relevantes. Evita volcar árboles completos, archivos generados EF, lockfiles, bin/obj, logs completos y documentos extensos. Amplía la lectura cuando una dependencia, invariante o fallo lo justifique; no sacrifiques seguridad por un límite de lectura.
- Usa ub-mode autorizado si aporta al circuito; no importar otros skills, dependencias, ni instrucciones redundantes. Sin subagentes. No rediseñar código que ya satisface el contrato.

## Bucle de trabajo

1. Un circuito cohesivo a la vez: criterio de aceptación → prueba de caracterización/RED cuando proceda → cambio mínimo completo → GREEN. Examina contratos, persistencia, consumidores y fronteras de concurrencia que toque ese circuito.
2. Agrupa cambios relacionados y ejecuta build/pruebas focales según riesgo. Usa restore bloqueado; después `--no-restore`/`--no-build` únicamente cuando la compilación vigente lo permita. No repetir suites idénticas sin cambios ni diagnóstico. Captura el log local; devuelve resumen de conteos y fragmento de primer fallo saneado. Tras un fallo, diagnostica causa antes de reintentar; si no hay nueva hipótesis, registra bloqueo y no hagas bucles de reejecución.
3. Al comenzar cada circuito y al terminar su prueba focal, actualiza una única sección `Ejecución activa` al inicio del CHECKPOINT existente (no duplicarla en cada sesión). Escribe inmediatamente tras un cambio importante, antes de una operación costosa o de abrir otro circuito. Formato de 6 líneas: SHA/base y diff local; circuito/estado; archivos/símbolos; evidencia PASS/FAIL/NOT_RUN y comando; bloqueo/riesgo; siguiente acción exacta. Conserva las secciones históricas y registra evidencia en VALIDATION una sola vez por corte. Actualiza otros docs canónicos solo cuando cambie un contrato o estado verificable.
4. Si el contexto se hace grande, usa compactación nativa si está disponible o inicia otra sesión con el mismo paquete y checkpoint. No asumir acceso a un contador de tokens. No iniciar una segunda transformación crítica sin un punto coherente del primero. No esperar al último mensaje para persistir el avance. Continúa sin nuevo GO mientras el paquete lo autorice y no exista un bloqueo dependiente. Un límite de cuota puede interrumpir incluso un circuito corto: nunca prometer ahorro exacto.

## Niveles de verificación

- **L1.** Pruebas locales focalizadas por cambio. Compilar, comprobar tipos, lint y formato de los ámbitos afectados según riesgo.
- **L2.** Integración selectiva según impacto. Verificar las fronteras de HTTP, navegador o PostgreSQL afectadas con el runner apropiado. Registrar NOT_RUN si no hay runner autorizado.
- **L3.** Certificación integral consolidada al cierre de MF2 y MF5, o ante un riesgo crítico justificado cuyo alcance no cubran L1/L2. No ejecutar CI integral por commit, ni repetir suites backend por cambios exclusivamente visuales. La aceptación final y el release requieren backend-validation y B-02 sobre el mismo SHA exacto, con cero fallos u omisiones y los escenarios afectados realmente ejercitados.

Registrar la evidencia pendiente sin bloquear tareas independientes ni implementación segura bajo flags desactivados. CI pendiente bloquea aceptación, activación y producción. Un defecto demostrado bloquea el trabajo que dependa de la garantía afectada. Registrar SHA, entorno, nivel y resultado de cada evidencia. Los resultados de ancestros pertenecen a esos SHA.

## Invariantes y gates

Mantén las reglas de AGENTS: arquitectura modular, tenant/rol/sede/licencia/turno y RLS, HTTPS/Origin/CSRF, decimal exacto, idempotencia y rollback, históricos y auditoría. Nunca relajar una aserción para pasar CI. DEV y main intactos; sin datos reales, migraciones operativas, bypass, instalaciones, Git mutante ni CI iniciado por Codex. El operador publica y ejecuta gates. PG/E4 sin runner autorizado = NOT_RUN; E2 no equivale a E4. Flags nuevos siguen opt-in hasta evidencia específica y GO. Producción NO-GO hasta certificación y autorización.

## Salida breve

Estado, SHA/base, circuitos terminados y pendientes, evidencia por suite, bloqueos, siguiente acción. No repetir arquitectura ni transcribir código/logs. Mantén trazabilidad de UC afectados sin recrear RFA. Si falta contexto, el checkpoint ya debe permitir retomar. Este protocolo optimiza el proceso; el paquete activo conserva los requisitos y criterios de éxito.
