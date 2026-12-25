---
name: medipos-domain-architect
description: Usar en MediPOS solo ante una solicitud explícita de auditoría de fronteras DDD, transacciones o escritores entre módulos.
---

# Arquitectura de dominio en MediPOS

Limita la auditoría explícita al dominio activo y a sus consumidores afectados según el protocolo v1.3. Aplica las invariantes de AGENTS.md.

1. Fija el SHA, el diff y el paquete autorizado. Usa un índice local solo si corresponde al checkout. Contrasta enlaces de navegación, DI, SQL, RLS y pruebas contra el código.
2. Sigue cada entrada hasta su efecto. Registra UI, contrato, handler, agregado, transacción, escritura PostgreSQL, permisos y consumidores. Busca también las escrituras inversas desde DbSet, mutaciones de entidades, SQL y guardas. Verifica rutas antiguas, recuperaciones pendientes y clientes offline.
3. Distingue experiencia duplicada, lógica equivalente e invariantes compartidas. Clasifica cada pieza según autoridad, consumidores y evidencia. Un adaptador transforma entrada. La decisión de negocio vive en el agregado o caso de uso que posee el efecto. Una proyección nunca es escritura ni autorización.
4. Reutiliza agregados, historial y puertos existentes. Caracteriza los efectos de una entrada representativa y conecta los consumidores. Retira un flujo al demostrar paridad, resolución de intenciones previas y compatibilidad de datos. Mantén explícito el destino de rutas, claves de recibo y datos históricos.
5. Verifica límites de transacción, orden de locks, tenant y sucursal, exactitud decimal, fechas, concurrencia, idempotencia y auditoría. Distingue físico, reservado, vendible y tránsito. Repite pruebas por impacto y propaga la lectura en caché tras la confirmación. Las pruebas que escriben o ejercitan concurrencia usan PostgreSQL efímero autorizado.
6. Registra por separado evidencia de código, ejecución aislada y aceptación real. Documenta el dueño de cada decisión pendiente y su criterio de cierre. La auditoría por sí sola no habilita cambios de runtime ni datos.
