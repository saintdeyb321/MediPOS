# Estado actual de MediPOS

## Dominio activo

**Fase 01 · Productos y categorías.** Owner aceptó Fase 00 y autorizó Catalog como único dominio activo. El candidato local parte de `d9e15d4ca7d6202fde0831c3f0f55f7a1e08d0b5` en `ci/postgres-diagnostics-8bc6b4c`. B06-UX conserva su revisión funcional pendiente. Fase 02 y B07 siguen sin iniciar. [Protocolo v1.3](MEDIPOS_CODEX_PROTOCOLO.md) · [Checkpoint](audit/rfa/CHECKPOINT.md)

## Candidato y evidencia reportada

- **Ejecutable DEV** `7d78f23efb2393ece65a323c0b84db3038adeba2`, instalado el 23/12/2026 para revisión Owner. [B06-UX revisión 2](audit/rfa/B06_UX_ACTIVO.md) implementa R1–R4.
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

**Siguiente acción.** Revisar el candidato y la [evidencia de Catalog](audit/rfa/VALIDATION.md#fase-01--productos-y-categorías) con ChatGPT. Resolver el resultado pendiente de la aserción de saldo vendible antes de aceptar el cierre. La instalación DEV y la aceptación Owner requieren autorización posterior.
