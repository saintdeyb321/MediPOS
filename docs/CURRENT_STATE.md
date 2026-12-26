# Estado actual de MediPOS

## Dominio activo

**Fase 01 · Productos y categorías.** Catalog es el único dominio activo. El HEAD publicado revisado es `817602a327ba73dce9bc1b6a61588554e7cf1112` en `ci/postgres-diagnostics-8bc6b4c`. DEV sirve el candidato con el diff local del Drawer. B06-UX conserva su revisión funcional pendiente. Fase 02 y B07 siguen sin iniciar. [Protocolo v1.3](MEDIPOS_CODEX_PROTOCOLO.md) · [Checkpoint](audit/rfa/CHECKPOINT.md)

## Candidato y evidencia reportada

- **Ejecutable DEV verificado.** Base `817602a327ba73dce9bc1b6a61588554e7cf1112` con diff funcional `3F39377A8566D19EF9AD3A95007DB054F86ECAB58FDD7ED8B8C6A5FC31FA72F3`. Sirve `index-Ck-Ukccs.js`, que reemplazó `index-B2BLJFmv.js` del ejecutable `7d78f23`. Flag de precios por presentación apagado. [Corte DEV](audit/rfa/VALIDATION.md#fase-01--drawer-e-instalación-dev)
- **Entorno reportado** [DEV HTTPS 7243](https://localhost:7243/), PostgreSQL 18.4 aislado en 5434 con TLS VerifyFull, `medipos_dev`, runtime `medipos_runtime` y esquema 62. Readiness 200, recursos y Service Worker cotejados. Se preservan boticas, DIGEMID, históricos, saldos y el ingreso `22-12-2026-CP0001`, con dos partidas pendientes y huella idéntica.
- **Verificación focal** `b06-expiration` PASS 1/1 en Chrome y PostgreSQL aislado con los artefactos de `7d78f23`. El PASS 2/2 del piloto previo de grilla y reflow pertenece a su corte original. [Evidencia de instalación y pruebas](audit/rfa/VALIDATION.md#b06-ux--corrección-de-aceptación-owner-sobre-a58d433)
- **CI reportado por Owner** [B-02 RUN 51376783121](https://github.com/saintdeyb321/MediPOS/actions/runs/51376783121) finalizado **FAIL 0/6** en `7d78f23`. La causa queda sin investigar en Fase 00. Aceptación funcional Owner y certificación L3 sobre SHA exacto siguen pendientes y se registran por separado.

## Pendientes y restricciones

- **Aceptación por dominio.** Falta completar recorridos autenticados por rol y botica, aislamiento, revocación, operación comercial, recuperación de acuses y PWA. Lector físico, impresión y matriz integral de accesibilidad quedan por verificar. Personal RUN-77 mantiene abierto el primer ingreso Google del trabajador ya designado, en contexto separado, con verificación de sede, turno, licencia y permisos. F04–F05 de RUN-77 esperan F02. [Checkpoint de Personal](audit/rfa/CHECKPOINT.md#run-77-f01f03)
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

**Siguiente acción.** Aceptación Owner del Drawer y Categorías en el DEV instalado. Mantener los precios por presentación apagados hasta verificar carritos y colas PWA en la sesión Owner y autorizar la habilitación por separado. L3, B07 y Fase 02 pendientes.
