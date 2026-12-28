# MediPOS · Protocolo Codex ligero v1.3

Modelo único GPT-6.2 Sol Medio Standard. ChatGPT dirige investigación, arquitectura y revisión. Codex implementa y verifica. Aplica las invariantes de [AGENTS.md](../AGENTS.md) y los contratos de producto. Entrega un candidato revisable y reserva la certificación integral para su hito.

## Inicio y ejecución

- Verificar HEAD, status y diff y preservar cambios locales. Leer AGENTS aplicables, [CURRENT_STATE](CURRENT_STATE.md), el paquete activo y las seis líneas activas de [CHECKPOINT](audit/rfa/CHECKPOINT.md). Consultar solo contratos y evidencia pertinentes. Recuperar históricos y `PROMPT_CODEX` únicamente cuando se necesite evidencia concreta.
- Trabajar en un único dominio autorizado. Secuencia por dominio: investigación, auditoría focal, casos de uso, simulación autorizada, corrección mínima, verificación, aceptación Owner y congelación. Localizar símbolos, consumidores y contratos con rg/git. Comprobar los consumidores afectados dentro del alcance. Reabrir un dominio cerrado solo por defecto demostrado. No rediseñar código correcto. Crear skills, subagentes o dependencias requiere necesidad y autorización.
- Priorizar código y lógica antes de ampliar QA. Prueba RED/characterization cuando sea útil para un defecto o invariante; no exigirla para cada cambio visual. Reusar pruebas y artefactos del candidato si su correspondencia y alcance están comprobados. No transferir un PASS de otro SHA como si fuera del actual.
- Agrupar comprobaciones por impacto y reutilizar resultados que correspondan al SHA, entorno y alcance. Leer conteos y el primer error útil saneado. Registrar y diferir diagnósticos amplios de fallos no críticos. Ante un bloqueo crítico, detener el trabajo dependiente y la apertura del siguiente dominio. Continuar solo tareas independientes del mismo dominio autorizado.

## Verificación por riesgo y etapa

**L1 · Desarrollo ordinario.** Compilación/tipos/lint según ámbito, pruebas focales existentes de conducta modificada. Si es UX puro, inspección del recorrido modificado en escritorio y móvil; no ejecutar backend completo por estilos ni matrices de resolución por modal. No crear pruebas para cada detalle cosmético. Reusar capturas representativas vigentes.

**L2 · Invariantes afectadas / candidato DEV.** Pruebas selectivas de contrato, HTTP, PostgreSQL o navegador solo cuando la frontera cambie o carezca de evidencia. Seguridad, aislamiento, permisos, dinero, stock, concurrencia, idempotencia, recuperación, vencimiento y offline no se aplazan si se altera su garantía. Añadir la regresión mínima necesaria si no existe. Un recorrido representativo puede cubrir varias invariantes. No exigir toda la matriz E2E por una modificación focal. Si falta runner o evidencia crítica, NOT_RUN y bloquear exposición dependiente; nunca inventar PASS.

**L3 · Certificación independiente.** Al hito de release o autorización específica del operador: suites amplias, backend-validation y B-02 exacto SHA, integración PostgreSQL real, migraciones, seguridad, arquitectura, frontend, matrices visuales y aceptación manual aplicables. No repetir L3 en cada MD ni corregir indiscriminadamente fixtures/CI históricos durante desarrollo. Los defectos críticos demostrados se atienden inmediatamente. Sin L3 completo y GO, producción y activación de capacidades no certificadas siguen NO-GO. Conservar casos, aserciones y evidencias; no desactivar tests ni cambiar workflows para aparentar verde.

## Instalación de desarrollo

Cada tarea funcional deja el árbol actualizado disponible en DEV cuando pasan los controles aplicables y el paquete activo permite la operación. Usar el [arranque desde el proyecto](../backend/README.md#arrancar-dev) con `https-local`. Actualizar `frontend/dist` para cambios React y recompilar o reiniciar la API para cambios de backend. Verificar que proceso, binarios y SPA servida correspondan al árbol local. Un artefacto aislado sirve como evidencia de prueba o certificación.

Cada cambio de esquema requiere autorización específica, respaldo recuperable, ensayo en clon y comprobación de los permisos, RLS e invariantes afectados. Conservar los datos y trabajar sin escrituras comerciales de prueba en DEV. Reservar CI integral para su hito. Owner controla commit y push. Los bloqueos críticos detienen la exposición dependiente.

## Checkpoint y cuota

Una sección activa existente, seis líneas útiles: SHA/base y diff; circuito/estado; símbolos modificados; evidencia/comando; riesgo/bloqueo; siguiente comando exacto. Actualizar al terminar un bloque y antes de operación costosa. VALIDATION una vez por corte; otros docs solo por contrato/estado cambiado. Al acercarse un límite, preservar cambios coherentes y siguiente acción. No asumir acceso a contador de cuota ni prometer ahorro exacto.

## Invariantes y salida

Aplicar las invariantes de [AGENTS.md](../AGENTS.md) y las restricciones vigentes de [CURRENT_STATE](CURRENT_STATE.md). El informe distingue HEAD documental, candidato ejecutable, validación, instalación, aceptación Owner y certificación integral/CI. Registrar PASS/FAIL/NOT_RUN/PENDIENTE con SHA y entorno, bloqueos y siguiente acción.
