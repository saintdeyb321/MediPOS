# Estado actual de MediPOS

## Dominio activo

**Fase 02 · Personal y permisos.** Owner confirmó Catalog, alta Gmail, primer ingreso y restricción por horario del corte anterior. El candidato de Personal está instalado y verificado con sesión Owner. Su aceptación formal sigue pendiente. B06-UX conserva su revisión funcional pendiente. [Protocolo v1.3](MEDIPOS_CODEX_PROTOCOLO.md) · [Checkpoint](audit/rfa/CHECKPOINT.md)

## Candidato y evidencia reportada

- **Incidencia de acceso DEV.** Se recuperó PostgreSQL 5434 tras observar readiness 503 sin listener. La excepción del callback original sigue sin acreditarse. La aceptación posterior del candidato anterior fue reportada por Owner. [Evidencia](audit/rfa/VALIDATION.md#fase-01--recuperación-de-acceso-dev)

- **DEV operativo.** Base publicada conocida `64d41aa3e628494649288043bc46d2dda734085f` en `ci/postgres-diagnostics-8bc6b4c` más diff local `22EC4A70…`. Sirve `index-D-8qqF6J.js` con API `D3CDEA53…`. [Corte DEV](audit/rfa/VALIDATION.md#fase-02--personal-y-permisos)
- **Entorno verificado** [DEV HTTPS 7243](https://localhost:7243/), PostgreSQL 18.4 aislado en 5434 con TLS VerifyFull, `medipos_dev`, runtime `medipos_runtime` y esquema 63. Readiness 200, 35 recursos y Service Worker cotejados. Respaldo y rollback ensayados sobre una copia. Se preservaron las huellas de boticas, trabajadores, horarios, catálogo, históricos e ingreso pendiente `22-12-2026-CP0001`.
- **Verificación focal** `b06-expiration` PASS 1/1 en Chrome y PostgreSQL aislado con los artefactos de `7d78f23`. El PASS 2/2 del piloto previo de grilla y reflow pertenece a su corte original. [Evidencia de instalación y pruebas](audit/rfa/VALIDATION.md#b06-ux--corrección-de-aceptación-owner-sobre-a58d433)
- **CI reportado por Owner** [B-02 RUN 51376783121](https://github.com/saintdeyb321/MediPOS/actions/runs/51376783121) finalizado **FAIL 0/6** en `7d78f23`. La causa queda sin investigar en Fase 00. Aceptación funcional Owner y certificación L3 sobre SHA exacto siguen pendientes y se registran por separado.

## Pendientes y restricciones

- **Aceptación por dominio.** Falta la aceptación Owner del nuevo corte de Personal por rol y botica. El primer ingreso y la restricción del turno anteriores constan como reportados por Owner. Lector físico, impresión y matriz integral de accesibilidad quedan por verificar. Los casos históricos F04–F05 de RUN-77 quedan vinculados a la aceptación de Personal. [Checkpoint de Personal](audit/rfa/CHECKPOINT.md#run-77-f01f03)
- **Certificación y operación.** Resolver B-02 en un hito autorizado, acreditar L3 y los controles PostgreSQL/E4 y MB02–MB04 aplicables antes de habilitar capacidades pendientes. Quedan por acreditar rendimiento B8.2, custodia, respaldo, restauración, rollback y RPO/RTO del candidato. Cualquier piloto requiere sus aprobaciones operativa, comercial y tributaria. [Evidencia anterior por SHA](audit/rfa/VALIDATION.md) · [Runbook](BACKUP_RECOVERY_RUNBOOK.md)
- **Protecciones vigentes.** Producción NO-GO. SUNAT/CPE deshabilitado, SUNAT/SIRE y purga física A18 diferidos. Mantener capacidades pendientes bajo sus flags vigentes. S4 solo condiciona una apertura autorizada con datos comerciales vacíos. Mantener `ProductImportRecovery__EnabledAfterWriterDrain` en `false` hasta verificar el drenaje y autorizar la activación. Tras el primer evento `catalog.product_import_interrupted`, conservar esquema compatible y lectores que reconozcan el evento. Las simulaciones con escrituras requieren un destino aislado autorizado.
- **Fuentes y continuidad.** [SPEC](SPEC.md), [ARCHITECTURE](ARCHITECTURE.md) y [ADR](ADR.md) conservan las decisiones canónicas. Las limitaciones de contrato, bloqueos de cortes anteriores y su evidencia completa quedan trazables con `git show 1a587b26de897c2dc02624017504e8852d66ab2e:docs/CURRENT_STATE.md`. Consultar el antecedente concreto al abrir el dominio correspondiente. Los planes y `PROMPT_CODEX` históricos se consultan solo como evidencia.
- **GitNexus.** Su uso en MediPOS queda condicionado a permiso comercial acreditado, exclusiones revisadas e índice vigente. Para este corte, el índice local está atrasado y la navegación puede hacerse con `rg` y referencias locales.

## Roadmap aprobado

0. Organización técnica.
1. Productos y categorías.
2. Personal y permisos.
3. Compras e ingresos.
4. Inventario y transferencias.
5. Cajas y arqueos.
6. Punto de venta.
7. Comisiones.
8. Reportes, notificaciones y auditoría.
9. Configuración, sucursales y plataforma.
10. PWA y certificación integral.

Se trabaja un dominio a la vez, en la secuencia del protocolo v1.3. Los bloqueos críticos detienen el avance dependiente. La reapertura exige un defecto demostrado.

**Siguiente acción.** Aceptación Owner del candidato instalado por rol, botica y sede. El registro de una recepción general como farmacéutico sigue pendiente de un flujo autorizado. Mantener `Commerce__PresentationPricing__Enabled=false`. Su habilitación y verificación en POS, carritos y colas PWA son requisitos antes de certificar POS. L3, B07 y Fase 03 siguen pendientes.
