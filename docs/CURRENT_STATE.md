# Estado actual de MediPOS

## Dominio activo

**Fase 03 · Compras e ingresos.** Owner aceptó Personal 20/20 y las correcciones anteriores 14/14. El corte focal de Compras queda verificado en DEV para detalle del ingreso, tipos de ingreso y plantilla Excel guiada. La recepción general farmacéutica y el crédito/pagos del flujo nuevo siguen abiertos. B06-UX conserva su revisión funcional pendiente. [Protocolo v1.3](MEDIPOS_CODEX_PROTOCOLO.md) · [Checkpoint](audit/rfa/CHECKPOINT.md)

## Candidato y evidencia reportada

- **Incidencia DEV.** PostgreSQL 5434 se reanudó tras observar readiness 503 sin listener. La excepción del callback original sigue sin acreditarse. [Evidencia](audit/rfa/VALIDATION.md#fase-01--recuperación-de-acceso-dev)

- **DEV desde fuente.** HEAD local `28e9471d` más diff de trabajo. El proyecto en Development sirve `frontend/dist`, bundle `index-DB6CYQ9g.js`, API `30DAD332…` y Service Worker vigente. [Arranque](../backend/README.md#arrancar-dev) · [Corte focal](audit/rfa/VALIDATION.md#fase-03--cierre-focal-de-compras)
- **Datos DEV.** PostgreSQL 5434 TLS VerifyFull, `medipos_dev`, `medipos_runtime`, esquema 64. El corte de migración conservó doce turnos ligados a sede y ensayó el rollback 63 en un clon restaurado. En la sesión Owner se observó `22-12-2026-CP0001` pendiente y `28-12-2026-CP0001` distribuido. [Migración](audit/rfa/VALIDATION.md#fase-02--migración-64-y-arranque-desde-fuente)
- **Verificación focal** `b06-expiration` PASS 1/1 en Chrome y PostgreSQL aislado con los artefactos de `7d78f23`. El PASS 2/2 del piloto previo de grilla y reflow pertenece a su corte original. [Evidencia de instalación y pruebas](audit/rfa/VALIDATION.md#b06-ux--corrección-de-aceptación-owner-sobre-a58d433)
- **CI reportado por Owner.** B-02 RUN 51376783121 finalizado **FAIL 0/6** en `7d78f23`. Causa sin investigar. Aceptación Owner y certificación L3 sobre SHA exacto siguen pendientes. [B-02](https://github.com/saintdeyb321/MediPOS/actions/runs/51376783121)

## Pendientes y restricciones

- **Pendientes de Compras.** La recepción general autorizada para farmacéutico y la integración de crédito/pagos en el flujo nuevo quedan abiertas. Se conserva el circuito histórico de obligaciones. Lector físico, impresión y matriz integral de accesibilidad quedan por verificar. Los casos históricos F04–F05 de RUN-77 quedan trazados en el checkpoint. [Checkpoint de Personal](audit/rfa/CHECKPOINT.md#run-77-f01f03)
- **Certificación y operación.** Resolver B-02 en un hito autorizado, acreditar L3 y los controles PostgreSQL/E4 y MB02–MB04 aplicables antes de habilitar capacidades pendientes. Quedan por acreditar rendimiento B8.2, custodia, respaldo, restauración, rollback y RPO/RTO del candidato. Cualquier piloto requiere sus aprobaciones operativa, comercial y tributaria. [Evidencia anterior por SHA](audit/rfa/VALIDATION.md) · [Runbook](BACKUP_RECOVERY_RUNBOOK.md)
- **Protecciones vigentes.** Producción NO-GO. SUNAT/CPE deshabilitado, SUNAT/SIRE y purga física A18 diferidos. Mantener capacidades pendientes bajo sus flags vigentes. S4 solo condiciona una apertura autorizada con datos comerciales vacíos. Mantener `ProductImportRecovery__EnabledAfterWriterDrain` en `false` hasta verificar el drenaje y autorizar la activación. Tras el primer evento `catalog.product_import_interrupted`, conservar esquema compatible y lectores que reconozcan el evento. Las simulaciones con escrituras requieren un destino aislado autorizado.
- **Fuentes y continuidad.** [SPEC](SPEC.md), [ARCHITECTURE](ARCHITECTURE.md) y [ADR](ADR.md) conservan las decisiones canónicas. Las limitaciones de contrato, bloqueos de cortes anteriores y su evidencia completa quedan trazables con `git show 1a587b26de897c2dc02624017504e8852d66ab2e:docs/CURRENT_STATE.md`. Consultar el antecedente concreto al abrir el dominio correspondiente. Los planes y `PROMPT_CODEX` históricos se consultan solo como evidencia.
- **GitNexus.** Índice local atrasado. Su uso requiere permiso comercial, exclusiones revisadas e índice vigente.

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

**Siguiente acción.** Revisión Owner del corte focal en DEV. Inventario requiere una instrucción posterior. Mantener `Commerce__PresentationPricing__Enabled=false`. Su habilitación y verificación en POS, carritos y colas PWA son requisitos antes de certificar POS. L3 y B07 siguen pendientes. [Corte focal](audit/rfa/VALIDATION.md#fase-03--cierre-focal-de-compras)
