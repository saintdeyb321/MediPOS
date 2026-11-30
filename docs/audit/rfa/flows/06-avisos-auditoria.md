# Avisos/auditoría

**Corte vigente.** Las etiquetas por UC incorporan [RUN-10](../VALIDATION.md#run-10). La columna de aserciones delimita el escenario ejecutado. Las recetas AS-IS describen el diagnóstico anterior. [Decisiones de diseño](../TO_BE.md).

[Validación RFA2](../VALIDATION.md) · SC-09. E2 identifica la frontera con dobles o pruebas locales. BLOCKED indica una frontera esencial sin evidencia aislada.

[RUN-42](../VALIDATION.md#run-42) · Candidato MB03. AVI-02/03 comparten las lecturas por sesión, membresía, rol y sede entre campana y bandeja. AVI-04 conserva la lectura independiente del riesgo. AVI-05 muestra una prioridad textual y el lote original. AVI-06 usa la ventana común de 30 días y comprueba fecha exacta en el aviso vigente. AVI-01/07 conservan auditoría y conciliación. Los indicadores actuales de stock y caja provienen del dashboard autorizado para Owner. La persistencia de un nuevo ciclo con igual fecha, las alertas de stock persistentes y la evidencia PostgreSQL del candidato siguen pendientes.

[RUN-43](../VALIDATION.md#run-43) · AVI-02–07. Los episodios de vencimiento y stock quedan separados por tenant/sede y recurso. La lectura es individual y la resolución refleja una observación del escáner. Al reaparecer el riesgo se crea un ID sin trasladar el estado leído anterior. Stock crítico usa el mismo mínimo y stock vendible del dashboard. AVI-01 conserva auditoría detallada. Regresiones locales y migración preparadas. Concurrencia, RLS y EXPLAIN siguen pendientes de PostgreSQL real.

[RUN-44](../VALIDATION.md#run-44) · AVI-02/05 distingue una incidencia de stock detectada al escanear y las existencias actuales del dashboard. AVI-06 conserva el ciclo y exige permiso de resolución aprovisionado explícitamente tras 47. Las regresiones de permisos y rollback quedan pendientes de PostgreSQL real.

La bandeja muestra lectura y riesgo como estados distintos. La auditoría expone metadatos y separa UI comercial de datos sensibles. Ver el [recorrido propuesto](../TO_BE.md).



## UC-AVI-01

GET `/api/tenants/{tenantId}/audit` · `backend/src/MediPOS.Api/Tenant/AuditEndpoints.cs:7`. **E3 · IMPLEMENTADO · BLOCKED**. Como Owner abre Auditoría, filtra periodo y consulta registros. AuditPage.tsx presenta acción/entidad/fecha. AuditEndpoints.cs:7 y GetAuditHistoryHandler.cs:7–25 validan propietario, rango y filtro. AuditHistoryReader.cs:10–16 selecciona tenant para RLS, pagina con orden determinista y devuelve metadatos de audit_logs sin before/after. Repetir la lectura no cambia historial.

## UC-AVI-02

GET `/api/tenants/{tenantId}/notifications` · `backend/src/MediPOS.Api/Tenant/NotificationEndpoints.cs:9`. **E3 · IMPLEMENTADO · BLOCKED**. Abrir avisos y filtrar Todas/No leídas y sede permitida. NotificationsPage.tsx:33–35 consulta lista separada del contador. NotificationHandlers.cs:9–33 reevalúa acceso; NotificationStore.cs:11–21 une notas, lecturas, lotes y productos bajo scope.

## UC-AVI-03

GET `/api/tenants/{tenantId}/notifications/unread-count` · `backend/src/MediPOS.Api/Tenant/NotificationEndpoints.cs:12`. **E3 · IMPLEMENTADO · PASS**. Observar contador del contexto. Hooks comparten notification-count con misma sesión, membresía y sede; NotificationHandlers.cs:40–43 y NotificationStore.cs:24–28 cuentan no leídas y devuelven entero exacto.

## UC-AVI-04

POST `/api/tenants/{tenantId}/notifications/{notificationId}/read` · `backend/src/MediPOS.Api/Tenant/NotificationEndpoints.cs:15`. **E3 · IMPLEMENTADO · PASS**. Marcar una alerta individual. NotificationsPage.tsx:35–52 guarda marcador de intención, invalida tras acuse y mantiene pendiente ante pérdida. NotificationHandlers.cs:53–66 valida sede original; NotificationStore.cs:35–47 escribe lectura de membresía y devuelve fila deduplicada.

## UC-AVI-05

Abrir detalle de aviso. **E2 · IMPLEMENTADO · BLOCKED**. Abrir drawer desde una fila y leer lote, mensaje y riesgo. NotificationsPage.tsx presenta los campos de la respuesta previa; no hay escritura por abrir y el estado accionable no se deduce de leído. [RUN-20](../VALIDATION.md#run-20): detalle acotado al aviso cargado de sede asignada, abrir/cerrar sin GET adicional ni POST (DOM E2); API, RLS y revocación real pendientes.

## UC-AVI-06

Generar alertas periódicas de vencimiento. **E3 · IMPLEMENTADO · BLOCKED**. El operador configura el job; el usuario ve alertas en el centro de avisos. DependencyInjection.cs:144–154 registra scheduler cuando corresponde, ExpirationAlertsScheduler.cs:21 despacha lote y ExpirationAlerts.cs:25–47,73–89 recorre lotes/tenants. ExpirationAlertsStore.cs:12–41 selecciona ámbito, filtra ventana y deduplica por tenant/lote/tipo/fecha mediante ON CONFLICT. Se consulta el aviso en UC-AVI-02; reejecutar el job no agrega ese duplicado. [RUN-30](../VALIDATION.md#run-30) · ExpirationSchedulerTests falla en composición; habilitación explícita, cancelación y exclusión de solapamiento sin revalidar.

## UC-AVI-07

Recuperar lectura ambigua. **E2 · IMPLEMENTADO · BLOCKED**. Volver a Todas, reconsultar y conciliar lectura observada. NotificationsPage.tsx guarda notificationRead en URL; ausencia de fila no acredita resultado y solicitud pendiente bloquea reenvío.


## Fuentes

- [AuditEndpoints.cs](../../../../backend/src/MediPOS.Api/Tenant/AuditEndpoints.cs)
- [GetAuditHistoryHandler.cs](../../../../backend/src/MediPOS.Application/Modules/AuditSupport/GetAuditHistoryHandler.cs)
- [NotificationEndpoints.cs](../../../../backend/src/MediPOS.Api/Tenant/NotificationEndpoints.cs)
- [NotificationsPage.tsx](../../../../frontend/src/features/notifications/NotificationsPage.tsx)
- [NotificationHandlers.cs](../../../../backend/src/MediPOS.Application/Modules/Notifications/NotificationHandlers.cs)
- [NotificationStore.cs](../../../../backend/src/MediPOS.Infrastructure/Modules/Notifications/Persistence/NotificationStore.cs)
- [DependencyInjection.cs](../../../../backend/src/MediPOS.Infrastructure/DependencyInjection.cs)
- [ExpirationAlertsScheduler.cs](../../../../backend/src/MediPOS.Infrastructure/Modules/Notifications/ExpirationAlertsScheduler.cs)
- [Prueba relacionada de la familia](../../../../backend/tests/MediPOS.UnitTests/Api/TenantNotificationHttpTests.cs) · E0 de ejecución, se inventaría por contexto; no atribuir cobertura de todas las variantes.
