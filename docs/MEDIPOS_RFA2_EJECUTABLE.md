# RUN-77 · Radiografía funcional ejecutable

Aplicar [AGENTS](../AGENTS.md) y [protocolo general](MEDIPOS_CODEX_PROTOCOLO.md). Base `67e13091089cb3e84af8cca6eab007b7a957db38` con diferencial RUN-76 conservado. No commit, push, dispatch, reset, reimportación ni cambios LAB/QA/producción. Producción NO-GO.

## Ejecución

Un circuito activo: descubrir superficies/contratos → reconciliar UC afectados → ejecutar variante representativa → corregir defecto demostrado → automatizar brecha → evidencia y checkpoint de seis líneas. No inferir aceptación del histórico ni del índice Nexus (`ecfb687`, 81 commits atrás; búsqueda FTS degradada). Git/rg es la fuente actual.

Inventario ligero: F01 plataforma/admisión (`/plataforma`, Google, with-owner, licencias); F02 selección/onboarding/configuración/personal; F03 productos/catálogo/presentaciones; F04 compras/proveedores; F05 inventario; F06 caja; F07 ventas/ticket; F08 transferencias/mercadería/sencillo; F09 inicio/reportes/comisiones/auditoría; F10 contingencia/sincronización; F11 autorización/CSRF/RLS transversal; F12 primitivas/Blue Studio transversal. Detalle y ejecución inicial solo F01–F03.

## Escenarios conectados

| Circuito | Variantes y comprobaciones |
|---|---|
| F01 | Alta mínima Trial con designación, validación inválida/límites, constancia/replay, reclamo Google verificado, separación Superadmin/Owner, licencia y lecturas de plataforma. |
| F02 | Entidad fiscal y primera sede, segunda sede y cupo, asignación/horario/personal, recarga y denegación por rol/sede/tenant. |
| F03 | Adopción referencial mínima y completa, herencia farmacéutica/categoría, SKU de servidor único por tenant, precios exactos, código de barras opcional, presentaciones explícitas/versionadas; cero costo/stock inventado y consumo operacional. |

Automatización: MediPOS.E2E, BrowserHost, Microsoft.Playwright .NET y PostgreSQL efímero. Nunca escribir pruebas en medipos_dev. Aceptación real: HTTPS 7243, sesión Google autorizada, operaciones del producto y psql de solo lectura TLS. Identidades sintéticas exclusivamente en host de pruebas. Conservar catálogo DIGEMID y datos de aceptación útiles para próximos circuitos.

Auditar solo cadenas relevantes UI → payload → API → handler → PostgreSQL → consumidor. Clasificar atributos obligatorios/opcionales/heredados/automáticos/calculados/contextuales/condicionales/históricos en la evidencia del circuito. No inventar EAN, factores ni datos clínicos. Ante ambigüedad comercial, registrar propuesta y continuar lo independiente.

## Evidencia y continuidad

Reutilizar [MATRIX](audit/rfa/MATRIX.csv), [USE_CASES](audit/rfa/USE_CASES.md), [VALIDATION](audit/rfa/VALIDATION.md) y [CHECKPOINT](audit/rfa/CHECKPOINT.md). Registrar UC | variante | UI | HTTP | PostgreSQL | consumidores | resultado | prueba reutilizable. PASS solo de aserción efectivamente ejecutada con base/diff y entorno; E2 sintético no acredita E4/DEV. Logs locales, capturas representativas y trazas ante fallos. L1 focal y L2 según impacto; no CI full.
