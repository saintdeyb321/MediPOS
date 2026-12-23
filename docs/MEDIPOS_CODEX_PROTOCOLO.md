# MediPOS · Protocolo Codex ligero v1.3

Modelo único GPT-6.2 Sol Medio Standard. Prioridad: terminar implementación profesional y entregar un candidato revisable; certificación integral independiente. Complementa AGENTS.md y mantiene SPEC, ARCHITECTURE, ADR y las decisiones funcionales. No elimina seguridad ni pruebas existentes. Los requisitos de release no se convierten en gates de cada iteración DEV.

## Inicio y ejecución

- Verificar HEAD, status y diff; preservar cambios locales. Leer AGENTS.md aplicables, paquete activo y seis líneas activas de CHECKPOINT. Consultar CURRENT_STATE y contratos canónicos solo por impacto. No releer planes históricos, matriz completa, logs, Designer, lockfiles, bin/obj ni árboles extensos.
- Localizar símbolos, consumidores y contratos con rg/git. Agrupar cambios relacionados; completar cada circuito antes de ampliar el alcance. No rediseñar código correcto, crear abstracciones innecesarias, skills, subagentes o dependencias sin necesidad y autorización.
- Priorizar código y lógica antes de ampliar QA. Prueba RED/characterization cuando sea útil para un defecto o invariante; no exigirla para cada cambio visual. Reusar pruebas y artefactos del candidato si su correspondencia y alcance están comprobados. No transferir un PASS de otro SHA como si fuera del actual.
- Build/checks agrupados por ámbito afectado. Reusar compilación y restore bloqueado; --no-build/--no-restore solo cuando corresponda. Guardar logs localmente, leer conteos y primer error útil saneado. Un fallo no crítico admite un diagnóstico focal; si requiere investigación amplia, registrar y diferir. Un fallo crítico exige resolver o bloquear la operación dependiente; no insistir sin nueva hipótesis. Continuar tareas independientes.

## Verificación por riesgo y etapa

**L1 · Desarrollo ordinario.** Compilación/tipos/lint según ámbito, pruebas focales existentes de conducta modificada. Si es UX puro, inspección del recorrido modificado en escritorio y móvil; no ejecutar backend completo por estilos ni matrices de resolución por modal. No crear pruebas para cada detalle cosmético. Reusar capturas representativas vigentes.

**L2 · Invariantes afectadas / candidato DEV.** Pruebas selectivas de contrato, HTTP, PostgreSQL o navegador solo cuando la frontera cambie o carezca de evidencia. Seguridad, aislamiento, permisos, dinero, stock, concurrencia, idempotencia, recuperación, vencimiento y offline no se aplazan si se altera su garantía. Añadir la regresión mínima necesaria si no existe. Un recorrido representativo puede cubrir varias invariantes. No exigir toda la matriz E2E por una modificación focal. Si falta runner o evidencia crítica, NOT_RUN y bloquear exposición dependiente; nunca inventar PASS.

**L3 · Certificación independiente.** Al hito de release o autorización específica del operador: suites amplias, backend-validation y B-02 exacto SHA, integración PostgreSQL real, migraciones, seguridad, arquitectura, frontend, matrices visuales y aceptación manual aplicables. No repetir L3 en cada MD ni corregir indiscriminadamente fixtures/CI históricos durante desarrollo. Los defectos críticos demostrados se atienden inmediatamente. Sin L3 completo y GO, producción y activación de capacidades no certificadas siguen NO-GO. Conservar casos, aserciones y evidencias; no desactivar tests ni cambiar workflows para aparentar verde.

## Instalación de desarrollo

DEV no equivale a release. Solo si el operador autoriza en el paquete activo: una instalación consolidada, después de build y garantías críticas afectadas verificadas. Verificar respaldo vigente, destino aislado, recuperación, readiness y correspondencia de recursos. Si cambia esquema, ensayo de migración en clon y comprobación de permisos/RLS/triggers/saldos antes de migrar DEV. No exigir CI integral para revisión DEV si no hay fallo crítico relevante ni evidencia crítica faltante. Si los hay, conservar el candidato anterior o aislar la capacidad de forma segura y autorizada; no instalar código crítico no comprobado. Sin escrituras comerciales de prueba en DEV, LAB/QA/prod, reset, reimportación, Git mutante ni CI iniciado por Codex. Las excepciones operativas requieren autorización expresa.

## Checkpoint y cuota

Una sección activa existente, seis líneas útiles: SHA/base y diff; circuito/estado; símbolos modificados; evidencia/comando; riesgo/bloqueo; siguiente comando exacto. Actualizar al terminar un bloque y antes de operación costosa. VALIDATION una vez por corte; otros docs solo por contrato/estado cambiado. Al acercarse un límite, preservar cambios coherentes y siguiente acción. No asumir acceso a contador de cuota ni prometer ahorro exacto.

## Invariantes y salida

Conservar DDD modular, RLS, tenant/rol/sede/licencia/turno, HTTPS/Origin/CSRF, decimal exacto, atomicidad, versiones, auditoría, historia, stock por movimientos, idempotencia y recuperación. Pruebas aisladas autorizadas. Prohibido bypass, datos ficticios productivos, debilitar aserciones o borrar cobertura para ahorrar. SUNAT/CPE separado y deshabilitado según estado vigente. Informe corto: implementación, validación DEV, instalación, aceptación Owner, certificación integral/CI, bloqueos y siguiente acción. Evidencia PASS/FAIL/NOT_RUN/PENDIENTE con SHA y entorno.
