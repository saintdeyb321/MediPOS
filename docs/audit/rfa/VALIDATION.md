# RFA2 · Validación conductual y persistencia

## B05-FINAL · Congelación comercial

Base auditada `f867d29323984f439f6cf1fca27196076f85dc0c`, árbol inicialmente limpio. Artefactos en `backend/obj/b05/final`.

**F1.** Abastecimiento comparte los campos Blue Studio de alta contextual. El directorio Owner ofrece alta, búsqueda, filtro de inactivos y edición versionada con desactivación y reactivación. La constancia se recupera por intención. Las mutaciones Owner mantienen el lock de licencia compartido con las altas y recepciones. El RUC con comprobantes asociados permanece fijo. Un proveedor inactivo queda fuera del selector y el servidor rechaza nuevos ingresos que lo referencien. Las constancias, costos, obligaciones e historial conservan su vínculo original. El Farmacéutico mantiene únicamente el alta contextual autorizada.

**F2 · Fallos .NET del cierre anterior.** El pase focal ejecutó 11 casos con cero fallos, incluidas las seis aserciones pendientes y los contratos relacionados.

| Casos | Dominio y severidad | Causa conciliada |
| --- | --- | --- |
| `DevelopmentCompositionReusesOfficialRoutes…` y las dos variantes válidas de `LocalCatalogManifestRequires…` | HTTPS de desarrollo y DIGEMID · Media | Dependencia del certificado local del host. Se usa el certificado sintético del fixture para conservar la comprobación de composición TLS y permisos. |
| `CallbackFailureInSecondTenant…` | Admisión Owner · Alta | El contexto sintético carecía de un proveedor de servicios. Se conserva el fallo intencional de la segunda botica y el reclamo idempotente al reintentar. |
| `ValidatedLoginUsesInternalSubjectIdentity…` | Sesión · Alta | Lista exhaustiva de campos anterior a la actividad Owner. Se conserva la lista cerrada y se comprueban la fecha de emisión y el indicador de actividad. |
| `CurrentOfflinePlanPreservesTheHistoricalReviewedPrefix…` | Recuperación · Alta | Conteo fijo de migraciones anterior a B05. Se verifica el prefijo revisado y cada registro posterior en orden, incluida la revisión de proveedores. |

**F2 · 32 aserciones frontend.** El inventario se recuperó de `backend/obj/b05/cierre/frontend-all.json`; la aserción adicional de arquitectura ya estaba corregida en B05-CIERRE.

| Casos | Dominio y severidad | Causa conciliada |
| --- | --- | --- |
| `ProductsPage` (11 pruebas de detalle, precio, estado, versionado, conciliación, tenant y respuesta tardía) | Productos, Presentaciones, Inventario · Alta | Un identificador de sucursal vacío provocaba una excepción al abrir el detalle antes de elegir la sede de lotes. La consulta queda deshabilitada con una clave válida hasta elegir sede. |
| `routes` (1 acceso QF) | Abastecimiento · Media | Rótulo y destino anteriores a la ruta canónica de Abastecimiento. Se comprueba el destino y se mantienen las denegaciones Owner. |
| `PosPage` (2, conservación durante navegación y descarte según identidad/alcance) | POS y contingencia · Alta | El fixture usa ahora la emisión real para distinguir renovación y nueva sesión, y controla una lectura de acceso sin caché. Se conserva la comprobación de descarte por actor, sede, caja o revocación. |
| `CashPage` (1, apertura explícita) y `CashTransfersPage` (7, envío, rechazo, conciliación y cuatro estados HTTP) | Caja y sencillo · Media | Los escenarios de escritura usaban cuatro decimales en PEN. Los fixtures usan importes exactos admitidos y mantienen los casos de precisión inválida. |
| `employees/api` (1, directorio) y `PlatformAdmission` (1, detalle sin refetch redundante) | Personal y plataforma · Baja | Listado con marcador de archivo y ficha accesible vigentes. Se conservan paginación y cantidad de lecturas. |
| `TenantOnboardingPage` (2, alta encadenada y lectura obsoleta) | Configuración Owner · Media | Se distingue el estado del formulario del toast. El doble simula una sola lectura anterior pendiente y permite resolver la siguiente; se conserva la aserción de cancelación. |
| `OwnerDashboard` (2, métricas y foco tras fallo) | Reportes · Media | Vista y revalidación vigentes. Verifica contexto de sucursal y una relectura del mismo recurso sin inventar métricas. |
| `TenantExportPanel` (4, integridad, corrupción, revocación y cancelación) | Custodia de exportación · Alta | El manifiesto simulado venía de otro contexto JavaScript. Se entrega el mismo tipo binario que devuelve HTTP al consumidor. Se conservan commit, abort y verificación de hash. |

**F3 · Evidencia diferencial.** Frontend integral 774/774 y arquitectura .NET 8/8. Playwright sobre PostgreSQL 18.4 efímero verificó el formulario Owner, auditoría y revisión, alta contextual QF, el estado inactivo en compra directa y legado, RUC documental bloqueado, preservación del saldo de S/ 5,00, dos costos históricos, deduplicación y carreras de pagos. Contingencia verificó la venta offline y su conciliación con las flags aisladas. Se reutiliza la evidencia vigente de DIGEMID, archivo UBL y distribución. Testcontainers PostgreSQL completo **NOT_RUN** por ausencia de Docker y de su endpoint local. [Proveedores](../../../backend/obj/b05/final/suppliers.xml) · [Compras y pagos](../../../backend/obj/b05/final/commercial.xml) · [Contingencia](../../../backend/obj/b05/final/pwa.xml) · [Vitest](../../../backend/obj/b05/final/frontend-all.json)

El pase unitario .NET único terminó en 2.829/2.830, sin omitidas. Su único fallo fue la prioridad del ámbito de sucursal al resolver el replay de proveedor. La corrección conserva la constancia de compatibilidad por sucursal y habilita las constancias Owner de tenant. Pasaron las diez comprobaciones de seguimiento, incluidas las rutas protegidas, los replays originales y los dos casos nuevos sin sucursal. El resultado amplio y el seguimiento quedan registrados por separado. [Pase amplio](../../../backend/obj/b05/final/unit-all.xml) · [Seguimiento](../../../backend/obj/b05/final/receipt-delta.xml)

**F4 · DEV PASS técnico.** SQL `20261218221854_AddSupplierDirectoryMaintenance` de 59 a 60, previamente ensayado en el clon 55434. SHA-256 `75385A8D9183C02566CC599624D314D9CCD8911B7BE462DEA0C9C2949A70200B`. Copia final de 1.811 archivos cotejados, conteos y sumas de inventario antes/después con hash idéntico. Dos boticas y 6.437 referencias y perfiles DIGEMID. PostgreSQL 5434 TLS VerifyFull conservó FORCE RLS y guardas, con UPDATE y sin DELETE de proveedores para el runtime. El bundle `index-DhzPg3HR.js` devolvió 200 y coincidieron los 44 hashes HTTPS. Chrome confirmó la recarga bajo `/sw.js` con caché `medipos-shell-0bfe53e0b08b591656df`. Readiness 200, origen omitido 403 y mismo origen sin sesión 401. [Recuperación](../../../backend/obj/b05/final/dev-recovery.json) · [Instalación](../../../backend/obj/b05/final/dev-install.txt) · [Chrome](../../../backend/obj/b05/final/dev-browser.json)

**Aceptación Owner · NOT_RUN.** En Abastecimiento, buscar, crear, editar y desactivar un proveedor de simulación. Comprobar su exclusión de una compra nueva y la consulta de obligaciones e historial antes de reactivarlo. Ejecutar el checklist comercial de B05 para Productos, compra y apertura, reparto y POS en las dos boticas. SUNAT/CPE deshabilitado. Producción NO-GO. [Checklist comercial](B05_ACTIVO.md#aceptación-comercial-en-dev)

## B05-CIERRE · Conciliación, archivo y coherencia operativa

Base `817aedcc75ad6ba3d8d8b13ec396ba7eec22ffa2`, árbol inicialmente limpio. Evidencia de ejecución en `backend/obj/b05/cierre`. El paquete activo sigue siendo [B05](B05_ACTIVO.md).

| Aserciones del pase amplio anterior (`unit-focal.xml`) | Clasificación y resolución |
| --- | --- |
| `ExpirationClassificationIncludesTodayAndDay30ExcludesRetailAndZeroBalances`, `CriticalStockDistinguishesPhysicalSellableUnconfiguredAndConfiguredWithoutLots`, `StockSeparatesPhysicalSellableAndExpiredWithoutImposingPharmaceuticalExpiryOnRetail` | Tres fixtures obsoletos. Venta general con fecha participa en el cálculo de vencimientos. El saldo físico se conserva y lo vencido se excluye de lo vendible, igual que las reservas. Correcciones vigentes en la base auditada. |
| `EveryPublishedTenantRouteRequiresNativeAuthenticationAndNoOtherDomainIsMapped` | Contratos de mutación UBL y unidades sin versión retirados. La validación conserva autenticación, afirma las tres rutas GET de archivo y exige que el archivo solo admita lectura. |
| `FoundationalUseCasesFailClosedBeforeAccessingPersistence` | Fixture obsoleto. Usa una versión válida para que la prueba llegue a verificar el rechazo de la sesión sin acceder a persistencia. Corrección vigente en la base auditada. |
| `ActualApiPublishesOnlyHealthReadinessAndDevelopmentOpenApi`, `ClosedCashHistoryRequiresIdentityCompositionAndRejectsAnAnonymousSession` | Dos regresiones reales de composición DI resueltas en la base auditada, que registra la orquestación de distribución solo en la composición comercial autenticada. |
| `RealCookieOnboardingPurchaseMixedSaleTicketCashCloseAndOwnerReportUseExistingHandlers`, `RevokedMembershipCannotReceiveNewDirectoryResults` (categorías) | Dos fixtures HTTP incompletos. El doble representa el directorio de categorías y el vínculo de custodia documental. Se conservan las aserciones de compra real y revocación, incluido un 403 sin resultados nuevos. |
| `OrdinaryEmployeesStayOwnerAdministrationEvenForOwnerWhoIsSuperadmin` | Regresión real del contrato de personal. Se omite el correo nulo cuando no existe perfil, conservando el Gmail del perfil autorizado cuando existe. Se conserva la aserción original. |
| `EveryTenantPrivateModelHasATenantColumnFilterAndTenantSafeForeignKeys` | Fixture obsoleto para el catálogo de categorías mixto. Conserva las aserciones para entidades privadas y exige FORCE RLS, visibilidad global o propia y guarda de adopción para la referencia especial de productos. |

**Legado y compatibilidad.** El runtime conserva el lector de comprobantes UBL, custodia y deduplicación, enlazado a compras, migraciones, guardas y expedientes existentes. Los escritores históricos y el parser se usan exclusivamente como fixtures. Abastecimiento utiliza recepción directa o apertura para ingresos nuevos. Los contratos de borrador permanecen para compatibilidad y recuperación, incluida la edición y confirmación de expedientes existentes. La interfaz retiró su controlador de creación de borradores.

**Proveedores y frescura.** El directorio Owner filtra por nombre o RUC antes de paginar. El alta contextual conserva las autorizaciones vigentes. El cambio mínimo de administración pendiente consiste en reutilizar el formulario Owner en el directorio. Una futura edición de contacto o desactivación necesitaría un comando Owner versionado y auditado que conserve la historia documental. Tras verificar o recuperar un ingreso, se actualizan Productos, Abastecimiento, Inventario, Costos, Pendientes, POS y Distribución. La liberación y recepción de reservas actualizan POS, Inventario y capital en las sucursales afectadas.

**Batería consolidada.** El primer pase del candidato dio 2.814/2.829 pruebas unitarias .NET, 8/8 de arquitectura .NET y 741/774 pruebas frontend. Las 11 aserciones originales pasan en su forma vigente. La copia aislada del SHA auditado reprodujo los 15 fallos .NET y los 33 frontend del candidato. Los 59 Vitest de seguimiento pasan, incluida la regla de límites entre features. Abastecimiento, Productos, Inventario y sus consumidores vuelven a usar puntos de entrada públicos. Las diferencias restantes de la batería amplia no se declaran aprobadas.

**Seguimiento por impacto.** Reposición usaba una consulta adicional que reconocía vencidos solo en medicamentos. Ahora proyecta físico, vendible y vencido en el mismo agregado de inventario y aplica la fecha a ambos tipos. El importador vuelve a identificar `import.invalid_brand` según la regla vigente de laboratorio obligatorio en medicamentos y longitud máxima para ambos tipos. Pasaron las 25 aserciones adicionales de POS, avisos, precios PEN, Excel, catálogo y exportación de capital y las 27 de reposición, proyecciones y contingencia tras el último cambio. Quedan seis fallos .NET fuera del corte comercial, reproducidos en la base (tres HTTPS de desarrollo por certificado, dos fixtures/contratos de identidad y el inventario histórico del plan de recuperación). En frontend, el seguimiento resolvió la prueba de límites entre features. Las otras 32 aserciones amplias se reprodujeron en la base y quedan abiertas. No se recalculan totales integrales a partir de los pases focales.

**Verificación en PostgreSQL efímero.** Pasaron los pilotos de directorio/alta contextual, reparto y PWA con Chrome y PostgreSQL 18.4. Las carreras de lotes, POS, ajuste, traslado, contingencia, reserva y conciliación usan el runtime restringido. El piloto UBL poblado comprobó el documento y sus líneas en UI, el vínculo con el borrador, el rechazo de otra sede y el SHA-256 de los bytes originales en PostgreSQL. Una nueva recepción con la misma identidad normalizada recibió `purchasing.document_exists` (409) y no generó stock. El fixture Docker de integración completa queda NOT_RUN en este equipo. Se conservan las evidencias de R3–R6 cuyo alcance no cambió. [Archivo](../../../backend/obj/b05/cierre/archive-linked.xml) · [Reparto](../../../backend/obj/b05/cierre/distribution.xml) · [Contingencia](../../../backend/obj/b05/cierre/pwa.xml) · [Proveedores](../../../backend/obj/b05/cierre/suppliers.xml)

**DEV instalado.** `medipos_dev` verificado como `medipos_runtime` en 5434 TLS VerifyFull. Continúa en esquema 59 y el modelo EF no requiere migración. Dos boticas, 6.437 referencias y perfiles DIGEMID y conteos comerciales iguales antes y después. FORCE RLS 7/7, ocho guardas de sucursal y cuatro de pagos/reservas. Readiness 200, 403 sin procedencia y 401 anónimo del mismo origen. HTTPS 7243 sirve `index-ZXlZonSM.js` con 44 hashes coincidentes. Chrome verificó `/sw.js`, caché `medipos-shell-03b9afc6981d93d7fde4` y recarga bajo control del Service Worker. El candidato anterior `index-BzQCNXPy.js` se comprobó antes del corte y permite reversión sin cambio de esquema. [Instalación](../../../backend/obj/b05/cierre/dev-install.txt) · [Navegador](../../../backend/obj/b05/cierre/dev-browser.json)

**Aceptación Owner · NOT_RUN.** El operador debe recorrer Productos y alta contextual, compra/apertura y constancias, costos/pagos, reserva/despacho/recepción, POS/Caja y aislamiento entre boticas. SUNAT/CPE permanece deshabilitado. Producción NO-GO. [Checklist](B05_ACTIVO.md#aceptación-comercial-en-dev)

## B05 · Dominio comercial

- Base `cc3346858a71a309692654a9f49b2a5a694cdc00`, diff inicial vacío. R0–R2 aprobados. R3–R6 autorizados en [B05](B05_ACTIVO.md).
- **L1.** TypeScript, ESLint, Vite y .NET Release correctos. 47 Vitest de Abastecimiento, Inventario, navegación y Reportes. 95 pruebas .NET de dominio, proyecciones y contratos y 34 de composición y rutas protegidas. Incluyen precisión decimal, pérdida de respuesta y recuperación con la intención original.
- **L2.** Los pilotos de distribución de compra, comprobantes y pagos, y proveedores pasaron en PostgreSQL 18.4 efímero. El proveedor se consultó por ID y un Farmacéutico creó desde el formulario contextual con administración denegada. `b04-workbook-verified.xml` confirma compra XLSX, apertura HTTP 201 con lote opcional, detalle persistido, saldo físico 7 y vendible 5, capital reservado S/ 2,50 y luego S/ 2,50 en tránsito, y procedencia de apertura tras la recepción. UBL respondió a GET y rechazó POST con 405. Capturas de apertura a 390, 768 y 1366 px en `backend/obj/b05`.
- **Consumo y contingencia.** `grilla-b05-verificada.xml` comprobó alta DIGEMID contextual, una presentación, cero stock antes de confirmar, dos lotes persistidos y saldo 5 con el bundle DEV. `pwa-flags-verified.xml` comprobó Service Worker, venta offline, reconciliación, reinicio, transición de versiones de cola y recuperación del acuse online. Se conservaron en DEV los flags previos y el checkout directo.
- **Recuperación e instalación.** El ensayo del SQL definitivo restauró 58 y aplicó 59 en 55434. Comparó 1.809 archivos por SHA-256. SHA-256 del SQL `85488e41fc4408f35fb0e695185575b7fb953be9339f746df973e3902339589d`. `medipos_dev` 5434 VerifyFull quedó en 59 con dos boticas, 6.437 referencias DIGEMID y conteos comerciales idénticos. RLS forzado 7/7, ocho guardas de sucursal, cuatro guardas de pagos y reservas y dos de procedencia validadas.
- **Navegador DEV.** Playwright .NET y Chrome cargaron `/assets/index-BzQCNXPy.js` con HTTP 200, `/sw.js` activo, navegación bajo su control y caché `medipos-shell-be8827843a2703a1b1ec`. Los 38 archivos servidos por HTTPS coincidieron en SHA-256. El navegador de trabajo mostró el acceso de Google después del arranque. La aceptación comercial autenticada corresponde al operador.
- **Alcance.** El pase focal final y la instalación se acreditan en `backend/obj/b05`. El corte inicial de pruebas .NET más amplio presentó fallos de fixtures HTTP históricos. El pase focal final cubrió las rutas protegidas y los contratos afectados. DEV no contiene comprobantes UBL históricos poblados. Producción NO-GO.

## B04 · Recuperación C0–C6

Base `94b145d9e603e0b1c6e90ec3e7e9b56a79401e59` con diff local. C4 ejercitó POS, ajuste, traslado ordinario y sincronización offline frente a reservas, el despacho exacto, recepción parcial, cancelación y carreras con POS y desactivación. El seguimiento detectó que el consolidado aún mostraba stock reservado como vendible y que el POS admitía lotes vencidos de venta general. Se corrigieron las consultas, el asignador y la proyección de contingencia. [Piloto inicial C4](../../../backend/obj/b04/consolidated/final-distribution.xml)

Excel y XML se verificaron desde Abastecimiento con Playwright .NET, Chrome y PostgreSQL 18.4 efímero. Excel rechazó fórmulas y dejó por resolver un SKU desconocido y un factor obsoleto. La factura mixta aportó dos lotes de medicamento y una línea de venta general. Se rechazaron el receptor incorrecto y el DTD, el replay recuperó el mismo documento y el stock apareció al confirmar. [Excel](../../../backend/obj/b04/consolidated/final-workbook.xml) · [XML](../../../backend/obj/b04/consolidated/final-xml.xml) · [Grilla XML a 768 px](../../../backend/obj/b04/consolidated/b03-b04-xml-768.png)

La lectura de línea base de DEV confirmó `medipos_dev`, `medipos_runtime`, 5434 TLS VerifyFull, esquema 55, dos boticas y 6.437 referencias y perfiles DIGEMID. El clon de recuperación había verificado 55→58 con 1.796 archivos cotejados por SHA-256. [Recuperación](../../../backend/obj/b04/consolidated/dev-recovery.json)

La prueba comercial final confirmó historial de costos ordenado de S/ 3,00 a S/ 2,00 con la presentación histórica, saldo de S/ 5,00 visible en Pagos pendientes, retiro tras el pago total, reaparición tras reversión, denegación entre boticas y precio minorista de S/ 7,50 en POS global. TypeScript, ESLint, Release, modelo EF sin cambios pendientes y 30 Vitest focales aprobados. Otra ejecución reportó 83 PASS y un selector de detalle que consultaba antes de cargar los datos, corregido y verificado dentro de las 30 pruebas. [Comercial](../../../backend/obj/b04/consolidated/verified-commercial.xml)

El rerun final C4 comprobó 1.000 base físicos, 400 reservados y 600 vendibles en la vista consolidada; verificó los escritores y las carreras en PostgreSQL efímero. Para venta general con fecha, conservó el saldo físico del lote vencido, rechazó su venta y consumió primero el lote vigente con menor fecha. C6 comprobó categorías y conteos, POS global bloqueado para cobro, sedes activas y conservación de historia, además de capturas a 1366×768, 768×1024 y 390×844. [Distribución](../../../backend/obj/b04/consolidated/verified-distribution.xml) · [Lotes a 390 px](../../../backend/obj/b04/consolidated/b03-b04-lotes-390.png)

Instalación única en DEV con `20261217013959_AddPurchaseCommercialTermsAndPayments`, `20261217020051_TrackComparablePurchaseCosts` y `20261217020752_ReservePurchaseDistribution`. Conteos antes y después iguales. Readiness 200, runtime .NET 10.0.16, siete tablas con FORCE RLS y guardas verificadas. Las 39 respuestas de assets coinciden por SHA-256; el navegador cargó `index-Bw6FaY6x.js` y Chrome registró `/sw.js` activo en el ámbito HTTPS 7243. El acceso mostró el inicio Google. La aceptación comercial con el Owner real y F02 Google quedan a cargo del operador. Producción NO-GO. [Instalación](../../../backend/obj/b04/consolidated/dev-install.txt) · [Integridad](../../../backend/obj/b04/consolidated/dev-counts-after.txt)

## B04 · C1 comprobantes y pagos

Base `df91ce5548abae50a309c5f09d4629cb5b642e91`. `b04-commercial` PASS con Chrome, sesión Owner sintética, API .NET 10.0.16 y PostgreSQL 18.4 efímero. Confirmación de crédito y contado, identidad normalizada y duplicado entre sedes de un mismo receptor, replay, saldo tras pago parcial y total, carrera de sobrepago, reversión, lectura desde el detalle y RLS entre boticas. Las 29 pruebas Vitest focalizadas pasaron. La migración incremental se aplicó al fixture y el modelo EF quedó sincronizado. Los pagos son administrativos y el importe acordado se registra explícitamente. Sin cambios en DEV en este corte. [Piloto](../../../backend/obj/b04/acceptance-commercial.xml)

**C2 focal.** `b04-grid` PASS con Chrome y PostgreSQL efímero. Desde Nueva compra se adoptó una referencia DIGEMID no incorporada y se guardó su presentación junto con el alta. PostgreSQL confirmó ausencia de stock antes de recibir, y dos lotes con cinco unidades base tras confirmar. Capturas a 390 y 1366 px. 31 Vitest de Productos y navegación pasaron. Queda pendiente la batería completa de variantes de C2. [Piloto](../../../backend/obj/b04/acceptance-grid.xml)

## B04 · C0 y corte de proveedores e historial de C1

Base `ee57e3ca0af2379f0f7442951aeeaed59abdeabe`, con diff local. C0 confirmó que la recepción directa ya comparte transacción con su constancia y que UBL entrega los borradores a la misma confirmación. C1 pasó TypeScript, ESLint, compilación .NET, 29 Vitest y 27 unitarias focalizadas. Playwright .NET y PostgreSQL 18.4 efímero confirmaron reutilización por RUC y nombre, conflicto ante discordancia, aislamiento entre boticas, búsqueda literal de proveedores y filtro de historial desde la interfaz hasta la compra persistida. Primer intento del navegador falló en el selector del nombre accesible de la tabla. Resultado con .NET 10.0.16 en `backend/obj/b04/acceptance-c1-directory-patched.xml`.

DEV sirve `index-BMsmNhVv.js` en HTTPS 7243 con 38 archivos de hash idéntico, readiness 200 y 401 sin sesión. Se comprobó el runtime cargado .NET 10.0.16, la dependencia corregida `Microsoft.Bcl.Cryptography` 10.0.16 y el restore bloqueado con auditoría activa. NuGet no informó dependencias vulnerables para la API en la consulta focal. PostgreSQL `medipos_dev` 5434 TLS VerifyFull se mantuvo en esquema 55. Los conteos antes y después conservan dos boticas, 6.437 referencias y perfiles DIGEMID, y registros comerciales. Evidencia en `backend/obj/b04/dev-install.txt` y `dev-counts-*.txt`.

C0 PASS de inspección; C1 PASS focal en proveedores e historial y NOT_RUN para comprobantes estructurados, contado/crédito y pagos. C2–C6 NOT_RUN en B04. Aceptación comercial DEV a cargo del operador. Producción NO-GO. [Aviso corregido en DEV](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)

## B03 · Refactorización operativa

Base `b61d3e6ecf985419148c3ff2ca39d2ab53b8f36a` con cambios locales. L1 completó TypeScript, ESLint, compilación .NET y 75 pruebas Vitest focalizadas. Después del ajuste DIGEMID volvieron a pasar las 25 de Productos. El piloto consolidado Playwright .NET pasó con Chrome, PostgreSQL 18.4 efímero y sesión Owner sintética. El manifiesto de assets probado es `70b86e91cd13d8072242ea9b23fa8980737b3bf61a7d52aac8d166cc09f6b634`.

| Bloque | Prueba focal | Evidencia y alcance pendiente |
|---|---|---|
| A | PASS | Configuración 16/16 Vitest, incluido cupo como aviso, errores HTTP y conciliación de altas. En Playwright, el primer dato obligatorio recibió foco, el toast se mantuvo enfocado más de tres segundos y caducó después. Capturas de Producto, POS y recepción a 1366 y 390 px. |
| B | PASS | Edición y desactivación por interfaz. La sede salió de la consulta operativa y del stock global y conservó el movimiento histórico. Se comprobaron URL directa, denegación del alta de dispositivo de contingencia, reactivación, revisión obsoleta, sede principal, caja abierta y botica ajena. Carrera de escritura y sincronización de una cola offline existente quedan NOT_RUN. |
| C | PASS | Alta de venta general sin marca ni sucursal, SKU del servidor y constancia repetible. Se configuró una presentación y se registraron existencias posteriormente. Alta de medicamento por API y adopción DIGEMID por interfaz a 390 px con persistencia del vínculo. La primera siembra de la referencia sintética se corrigió para respetar la política de categorías globales. Alta individual con existencias desde interfaz y concurrencia de SKU quedan NOT_RUN en el piloto integrado. |
| D | PASS | XML y pedido manual por interfaz. Se verificaron rechazo de receptor distinto y DTD, recarga del mismo XML, sugerencia exacta, revisión, conversión repetible, dos lotes de factura y dos lotes manuales, enlaces de procedencia y saldo PostgreSQL. Factura mixta y correspondencias ambiguas quedan NOT_RUN. Se conserva Ingresos para completar la paridad. |
| E | PASS | Precio base S/ 3.50, tarjeta única, stock consolidado y cobro bloqueado en vista global. Venta por sucursal queda NOT_RUN en el piloto B03. |

DEV en `medipos_dev`, 5434 TLS VerifyFull. Migraciones `20261216000103_AddOperationalBranchLifecycle` y `20261216000923_AddTenantCatalogReceipts`, esquema 53→55. Recuperación comprobada en el clon local 55434 y copia fría de 1.795 archivos cotejada con SHA-256. RLS forzado en las cinco tablas comprobadas de sucursales, constancias y UBL, ocho guardas activas y dos referencias de custodia diferidas. Conteos antes y después iguales para ambas boticas y 6.437 referencias y perfiles DIGEMID. HTTPS 7243 sirve `index-qoSUiQx9.js`. Readiness 200, 38 hashes cotejados por HTTPS y API 401 en contexto de mismo origen sin sesión. La primera comprobación esperaba 401 sin contexto de origen y activó la recuperación de B02. La reinstalación acreditó el 403 esperado con origen omitido y el 401 sin sesión bajo el contexto admitido. La activación final de assets mantuvo el esquema 55.

**Owner real en DEV.** Chrome leyó Categorías y Productos en Boticas SAS, abrió el formulario de venta general y consultó paracetamol en DIGEMID. En esa consulta la acción «Usar» de la tabla quedaba fuera del ancho visible. El selector se adaptó a tarjetas y pasó en el piloto aislado. Tras activar el frontend definitivo, Chrome mostraba el acceso Google y la sesión como terminada. La aceptación comercial con escrituras queda pendiente del operador.

La auditoría NuGet detectó CVE-2026-128145 en componentes de .NET del entorno. La compilación aislada usó los paquetes ya bloqueados en caché con auditoría de restauración desactivada solo en la invocación local. Evidencia en `backend/obj/b03/acceptance-final.xml`, `vitest-final.log`, `dev-frontend-effective.txt`, `dev-https-hashes.txt` y `b03-*.png`, incluidas las capturas DIGEMID a 390 y 1366 px. Producción NO-GO. [Aviso de seguridad de Microsoft](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)

## B02 activo · Gestión comercial integrada

Base `b93f3218496a98c8e07f03e5660fd76f492f21b2`, diff multisucursal preservado. Playwright .NET usó Chrome, API HTTPS y PostgreSQL 18.4 efímero con identidades sintéticas firmadas.

| Circuito | Resultado |
|---|---|
| A | POS global con stock vendible y aviso, sin controles de cobro. Selector lateral conserva el shell al pasar a la sede. RUC inválido y razón social numérica rechazados; dos RUC, identidad compartida, corrección previa, duplicación y conflicto de asociación comprobados. La venta retuvo la razón social y RUC de su sede tras un cambio fiscal simulado. |
| B | Alta local con SKU automático, inicio sin stock, configuración de presentación, apertura de perecedero desde Productos y movimiento persistido. La recepción normal conserva el mismo producto, actualiza la sede elegida y deja intacta la otra. Una compra múltiple incluyó venta general y dos lotes de medicamento. Repetir las claves del alta y de la compra devolvió las constancias originales sin duplicar filas ni movimientos. El medicamento sin trazabilidad fue rechazado. |
| C | Estado seleccionado distinguible, cambio con flechas, foco restituido al cerrar el modal y reflow a 1366×768, 768×1024 y 390×844. Se comprobó el modal también a 320×640. |

L1 de los consumidores afectados: 52 Vitest para A, 113 para B, TypeScript, ESLint, Vite y .NET. Vite advirtió que el chunk de entrada supera el umbral de 500 kB. [Piloto A/B](../../../backend/obj/b02-activo/release.xml) · [Replay y compra múltiple](../../../backend/obj/b02-activo/recovery-b.xml) · [Piloto visual C](../../../backend/obj/b02-activo/visual.xml).

DEV conserva dos boticas, 6.437 referencias y perfiles DIGEMID y los conteos comerciales observados. Se aplicaron `20261215183752_CaptureTicketFiscalIdentity` y `20261215185042_ProductStockTraceability`. El SQL incorpora cuatro columnas opcionales sin actualizar filas anteriores. Se verificaron 1.795 archivos de la copia fría por SHA-256, se arrancó la copia de recuperación en 55434 y se ensayó allí el salto 51→53 antes de aplicarlo en 5434. Se comprobaron FORCE RLS, permisos de las columnas nuevas, TLS VerifyFull, readiness 200, directorio anónimo 401 y 39 archivos de la compilación servida. Chrome confirmó `index-C0FH_2mx.js` bajo `/sw.js`. [Recuperación](../../../backend/obj/b02-activo/recovery.txt) · [Lectura DEV](../../../backend/obj/b02-activo/dev-after.txt) · [Instalación](../../../backend/obj/b02-activo/dev-install.txt) · [Chrome DEV](../../../backend/obj/b02-activo/dev-browser.log).

La reasignación de una sede con RUC vigente queda reservada a una transición fiscal que preserve la historia. Los traslados internos nuevos requieren la misma entidad fiscal. La aceptación comercial autenticada corresponde al operador. Producción NO-GO.

## Consolidación multisucursal

Base `b93f3218496a98c8e07f03e5660fd76f492f21b2` con cambios locales. Chrome mediante Playwright .NET verificó la pantalla contra API HTTPS y PostgreSQL 18.4 efímero, con identidades OIDC sintéticas firmadas. Se midió cada cambio de sede con los mismos filtros, observando peticiones y comparando los nodos de los controles antes y después.

| Módulo | GET de admisión antes → después | GET de datos de botica antes → después | Remontajes antes → después | Recargas |
|---|---:|---:|---:|---:|
| Productos | 1 → 1 | 1 → 0 | 1 → 0 | 0 → 0 |
| Categorías | 1 → 1 | 1 → 0 | 1 → 0 | 0 → 0 |
| Comisiones | 1 → 1 | 2 → 0 | 1 → 0 | 0 → 0 |

Productos hace un GET agrupado adicional para mostrar las existencias de la sede elegida. El filtro de catálogo conserva el valor y el mismo control al alternar sede y Vista global. [Medición del candidato](../../../backend/obj/run77-multisite/measurement.xml).

- El Owner entró por defecto a Vista global. La proyección de un producto comercial devolvió cantidades físicas de 1.125000000001 y 2.5, con consolidado físico y vendible de 3.625000000001. Al desactivar el producto conservó el físico y presentó cero vendible. Un Owner de otra botica recibió 403 al solicitar la primera y su propia proyección no devolvió el producto ajeno. [Comparación con la base](../../../backend/obj/run77-multisite/baseline-final.xml).
- El Cajero ingresó al POS de su sede, recibió rechazo al abrir la otra, al abrir directamente la Vista global y al consultar disponibilidad de Owner. Tras quitar su horario en el clúster efímero, la recarga mostró la restricción correspondiente. Los enlaces directos a sede y Vista global mostraron el modal de suspensión en las pruebas de rutas. [Pruebas de suspensión](../../../backend/obj/run77-multisite/license-routes.log).
- El detalle mostró ambas sucursales. El Owner configuró la presentación, eligió la sede y confirmó una recepción con el mismo producto. La sede elegida pasó de 2.5 a 3.5, la otra mantuvo 1.125000000001 y el consolidado pasó a 4.625000000001. El directorio conservó una sola fila. Se comprobaron el formulario y la ausencia de desbordamiento horizontal a 1366, 768, 390 y 320 px. [Playwright](../../../backend/obj/run77-multisite/measurement.xml) · [Escritorio](../../../backend/obj/run77-multisite/multisite-formulario-1366.png) · [Móvil](../../../backend/obj/run77-multisite/multisite-formulario-390.png).
- DEV en `https://localhost:7243` sirve `index-B552onHh.js`. Chrome confirmó `/sw.js` y la caché `medipos-shell-87692fe4da0a249f2ab9`. Readiness 200, directorio anónimo 401 y 34 archivos cotejados por SHA-256. PostgreSQL DEV en 5434, clúster `7715467208234314412`, TLS 1.3 con VerifyFull y 51 migraciones. Las lecturas SQL de antes y después son idénticas. Conservan dos boticas, 6.437 referencias y perfiles DIGEMID, y en RUN-77 dos productos, dos presentaciones, una caja histórica, una licencia, una entidad fiscal, dos sucursales y una membresía activa. [Instalación](../../../backend/obj/run77-multisite/dev-install.txt) · [Chrome DEV](../../../backend/obj/run77-multisite/dev-browser.log) · [SQL de conservación](../../../backend/obj/run77-multisite/dev-after.txt).

L1 pasó TypeScript, Vite, ESLint de archivos modificados, compilación .NET y Vitest focalizado. La aplicación instalada fue verificada desde el acceso público. El recorrido autenticado se ejecutó en la instancia efímera con el mismo bundle. La revisión manual autenticada de DEV permanece pendiente. Producción NO-GO.

## Acceso por vigencia de licencia

Base `27c2c04a4e05c2ce948fdd3b5fa759809a1533de` con el corte local PEN preservado. El directorio proyecta las fechas y el estado efectivo con un único lector por página de membresías activas. Materializa la página autorizada antes de consultar las licencias con el alcance RLS existente. Los selectores y el workspace usan ese estado o la evaluación vigente de acceso. El límite se revalida con los relojes del servidor y el tiempo transcurrido del navegador. No hubo cambio de esquema ni privilegios.

| Comprobación | Resultado |
|---|---|
| Vigente, vencimiento en 1 y 7 días, vencida, suspendida y futura | **PASS aislado.** UI y proyección coincidieron. El aviso rojo dejó abrir caja en la botica vigente. Una cuenta vio cinco boticas propias y pudo entrar en otra vigente |
| Una sola botica Trial que vence durante una sesión | **PASS aislado.** Modal mostrado al instante exacto, sin salto automático a sucursales. Acceso directo, recarga, historial y selector de sede conservaron el bloqueo. El POST de apertura respondió 403 y PostgreSQL quedó sin caja nueva |
| Reconexión y renovación | **PASS aislado.** Continuó el bloqueo al reconectar. La consulta periódica recuperó el workspace en la misma sesión después de que el administrador renovó en el fixture |
| Contingencia | **PASS focal.** El reloj de pared no amplía el plazo monotónico. Una restricción conocida bloquea su botica y conserva la cola. Una recarga offline conserva eventos y requiere reconexión antes de encolar otra venta. El servidor revalida antes de contabilizar |
| Instalación DEV | **PASS.** API PID 21184 en 7243, readiness 200, directorio anónimo 401 y 38 archivos cotejados. Chrome controló `index-B2_y96AW.js` con `/sw.js` y `medipos-shell-12ae4227614e2587c7e6`. La captura de la licencia vencida a 390 px usó lecturas sintéticas sobre el bundle servido. No se usaron licencias reales para simular estados |

**L1.** 95 Vitest focales, TypeScript, ESLint, Vite y compilación .NET. **L2.** Chrome mediante Playwright .NET, API HTTPS, PostgreSQL 18 efímero, usuario OIDC sintético firmado y reloj del servidor controlado. [Playwright](../../../backend/obj/run77-licencia/acceptance-installed.xml) · [Captura aislada](../../../backend/obj/run77-licencia/licencia-vencida-movil.png) · [Captura DEV](../../../backend/obj/run77-licencia/dev-licencia-vencida.png) · [Bundle y Service Worker](../../../backend/obj/run77-licencia/dev-chrome.log).

**Conservación DEV.** Las lecturas antes y después en el clúster `7715467208234314412` (5434, TLS VerifyFull y TLS 1.3) coincidieron. Se conservaron 50 migraciones, 6.437 referencias DIGEMID y los conteos de boticas, licencias, sucursales, productos, presentaciones y membresías comprobados. El perfil publicado conserva la allowlist de plataforma y Gmail activo. El insumo de referencia exclusivo del perfil especial Development queda fuera del arranque publicado. [Agregados DEV](../../../backend/obj/run77-licencia/dev-after.txt) · [Hashes HTTPS](../../../backend/obj/run77-licencia/dev-https-hashes.txt). Producción NO-GO.

## Continuidad funcional y precisión PEN

Base `27c2c04a4e05c2ce948fdd3b5fa759809a1533de`, árbol limpio al inicio. GitNexus estaba 88 commits atrás. El inventario diferencial usó el router y los consumidores vigentes. Se revisaron guardas de permiso, licencia, sucursal y horario, escritura en curso, validación, requisito comercial, resultado incierto y fallos de integración. Se retiró la acción de lectura de notificaciones ya leídas y se convirtió en seleccionable la superficie de las tarjetas de POS, Productos y Personal.

| Flujo | Acción | Bloqueo o defecto | Corrección | Resultado |
|---|---|---|---|---|
| Superadmin, acceso y estructura | Navegar, abrir altas, gestionar licencia, acceder por rol | Validaciones, autorización y alcance | Se conservan las guardas y el flujo vigente | PASS aislado de rutas y formularios en cuatro roles. Altas reales y catálogo oficial quedan pendientes en este corte |
| Personal | Abrir ficha y revisar rol, sedes, horario y estado | Acción repetida en tarjeta | La tarjeta abre la ficha por su acción nativa. Se retiraron del proyecto unitario dos pruebas del códec de tickets que ya había sido eliminado | PASS aislado de navegación, editores y dominio histórico. Reclamo real pendiente |
| Catálogo y presentaciones | Adoptar, editar precio y usar en POS | Escritura nueva con fracciones de céntimo | Campos y API exigen céntimos. El selector enlaza al producto para que Owner decida el reemplazo | PASS aislado. Adopción 201 con coma local. Transición expresa 1.2345 → 1.23 en el fixture |
| Proveedores, compras, inventario y transferencias | Preparar recepción, consultar lotes y despachar | Requisitos de lote, cantidad, sede, permisos y resultado incierto | Se conserva la precisión de costos y cantidades. El sencillo exige céntimos | PASS aislado de consultas, despacho y enlace a recepción. La carga de stock de la venta se preparó con compra contra PostgreSQL efímero |
| Caja y POS | Seleccionar, pagar en dos medios, consultar ticket y cerrar | Importes visibles y exigidos podían superar dos decimales | Redondeo exacto una vez por línea al céntimo par. Vuelto independiente de pagos. Arqueo con ajuste explícito para saldos históricos | PASS aislado. Base 0.125, venta 0.26, efectivo 0.10, Yape 0.16, vuelto 0.90, stock −0.125 y arqueo 100.10 con diferencia cero |
| Comisiones, reportes y auditoría | Consultar reporte y rastrear importes | Riesgo de diferencias por redondeo | El reporte usa los importes contabilizados y conserva la precisión histórica. Se conserva el cálculo interno de comisiones | PASS aislado para el total HTTP y la cifra visible de S/ 0.26. Rutas y editores recorridos |
| Notificaciones e importaciones | Registrar lectura y verificar errores de precio | Acción inejecutable visible e importes de importación incompatibles | Se retira la acción cuando ya está leída. El importador rechaza la fila sin redondearla | Vitest y .NET focal PASS. Publicación DIGEMID real fuera del recorrido |
| Contingencia | Preparar, encolar, recuperar y conciliar | Deben coexistir cálculos históricos y nuevos | Los sobres históricos conservan importe y hash. Los nuevos identifican la política PEN | PASS aislado con reinicio, transición de catálogo, conflicto, revocación, replay y recuperación del cobro directo |

**L1.** TypeScript, Vite, compilación .NET, ESLint y `git diff --check`. Pasaron 179 Vitest y 281 .NET focales. Se verificó compatibilidad del arqueo con un saldo exacto de 101.1234 y cierre nuevo de 101.12, con ajuste de −0.0034 auditado. El esquema mantiene numeric(18,4), numeric(28,4) y los factores existentes. Descuentos monetarios carecen de contrato POS en este corte. Se retiraron dos pruebas del códec de invitaciones eliminado en la base auditada porque impedían compilar el proyecto de pruebas.

**L2.** Playwright y PostgreSQL 18 efímero con sesiones sintéticas. El reporte se cotejó con los pagos, el movimiento de inventario y el mismo ticket. La lectura de la fuente en el editor DIGEMID del recorrido es sintética. El piloto de contingencia usó un bundle de prueba con flags activos y callback OIDC sintético firmado. Su caso de recibo perdido confirmó un único cobro directo de S/ 21.20 y recuperó el ticket. El modo `direct` independiente falló en `SETUP_AUTH` por la aserción de reutilización CSRF del fixture, antes del cobro. [Circuito comercial](../../../backend/obj/run77-continuidad/blue-secondary-installed.xml) · [Adopción](../../../backend/obj/run77-continuidad/blue-layout-final.xml) · [Rutas por rol](../../../backend/obj/run77-continuidad/blue-studio.xml) · [Piloto PWA](../../../backend/obj/run77-continuidad/pwa-current.xml) · [Diagnóstico direct](../../../backend/obj/run77-continuidad/direct-impact.log).

**DEV.** API PID 16376 en HTTPS 7243, readiness 200, POS anónimo 401 con Origin correcto, autorización Gmail activa y 38 archivos HTTPS cotejados por SHA-256. Chrome verificó que `/sw.js` controla un documento nuevo, con la entrada `index-CAst4vz8.js` en `medipos-shell-f0046ba554c7b79551e8`. Las lecturas PostgreSQL DEV de antes y después son idénticas. Clúster `7715467208234314412`, puerto 5434, TLS VerifyFull, 50 migraciones, dos boticas visibles y 6.437 referencias DIGEMID con sus perfiles. RUN-77 conserva la licencia, Owner, entidad fiscal, dos sucursales, dos productos y sus dos presentaciones. Los precios activos incompatibles se concentran en RUN-77. Hay dos minoristas y uno mayorista. Ninguna de las dos boticas mostró ventas, pagos o arqueos con fracciones de céntimo en los conteos de solo lectura. La decisión de reemplazo corresponde al Owner. Producción NO-GO. [Chrome DEV](../../../backend/obj/run77-continuidad/dev-chrome-final.log) · [Hashes HTTPS](../../../backend/obj/run77-continuidad/dev-https-hashes-final.txt) · [PostgreSQL DEV](../../../backend/obj/run77-continuidad/dev-after-final.txt).

## Refinamiento visual Blue Studio

Base auditada `683e542658322f87910e2a10e8cbf3c8f4f6e958`. Las primitivas compartidas usan cabecera azul, cuerpo azul grisáceo, secciones blancas y un pie separado del scroll. Playwright comprobó la acción principal primero en el DOM, la posición centrada con Cancelar a la derecha, Tab desde la acción a Cancelar y retorno de foco con Escape. Se conservan los bloqueos por escritura y la recuperación de operaciones inciertas.

| Superficie | Verificación focal |
|---|---|
| POS | Catálogo y búsqueda con la misma tarjeta. Chrome en 1366×768, 768×1024 y 390×844. La proyección consultó cinco productos con datos PostgreSQL, incluidos medicamento documentado con 7 unidades en la sede y 19 en otra, stock cero, falta de presentación y stock fraccionario insuficiente. Una petición por página y una por selección. La consulta reúne cuatro lecturas de datos por lote de IDs. |
| Selección y Caja | Selector abierto en un clic, incremento y decremento, subtotal exacto y vista completa en escritorio. Al ingresar 0,5 con stock fraccionario, la disponibilidad se actualizó, el subtotal fue S/ 0,50 y la acción quedó habilitada. Playwright confirmó una venta y un arqueo en PostgreSQL aislado. Se comprobaron pie visible y ancho en cobro y anulación móvil. Vitest cubrió foco de escáner, disponibilidad no confirmada ante error de consulta, selección exacta y recuperación. |
| Personal y Productos | Alta Gmail visible, campos nativos de horario, perfil, sucursales, estado y presentaciones. Adopción sin scroll de cuerpo a 1366×768, 1920×1080 y 768×1024, con envío sintético HTTP 201. A 390 y 320 px el pie se mantiene visible mientras se desplaza el cuerpo. |
| Inventario, compras y transferencias | Ajuste, mínimo y apertura, registro de proveedor y validación RUC, preparación y despacho de mercadería, recepción por lote y sencillo. Inventario y proveedor en tablet. |
| Plataforma y demás vistas | Plataforma, selectores y módulos comerciales recorridos por ruta. Comisiones, alta fiscal, licencia y editor oficial con comprobaciones visuales. El editor oficial usó una fuente sintética de solo lectura. |
| Navegación | Escritorio sin fila de cabecera. Una sola campana con contador y bandeja, retorno de foco con Escape y sucursal visible en el lateral contraído. Tablet y móvil conservan el acceso al menú y el contexto. |

**L1 y L2.** Compilación .NET, TypeScript, Vite, ESLint focal y 119 casos Vitest. Playwright con API HTTPS, PostgreSQL 18 efímero y sesiones sintéticas. Adopción y recorrido de rutas pasaron con el paquete anterior al ajuste de la etiqueta fraccionaria. El caso de editores secundarios y POS pasó con el bundle final. Las comprobaciones de Cajero y Químico Farmacéutico del recorrido usaron un host efímero aparte tras alcanzar el límite de autenticación del host principal. [Adopción](../../../backend/obj/run77-refine/blue-layout-final.xml) · [POS y editores secundarios](../../../backend/obj/run77-refine/blue-secondary-final.xml) · [Recorrido de rutas](../../../backend/obj/run77-refine/blue-studio-final.xml).

**DEV.** API en 7243, PID 6564 y readiness 200. El chequeo inicial devolvió HTTP 403 al omitir Origin y activó la recuperación del paquete anterior. La sonda corregida de mismo origen recibió HTTP 401 para el nuevo endpoint sin sesión. Los 34 assets y cuatro archivos de entrada coincidieron por SHA-256. Chrome registró el Service Worker y cargó `index-DMUuejpF.js` bajo `/sw.js` con caché `medipos-shell-0e2eae1a0effacaeeaad`. El ajuste fraccionario se publicó manteniendo la API activa. PostgreSQL `7715467208234314412`, puerto 5434, TLS VerifyFull, 50 migraciones y FORCE RLS en las cinco tablas verificadas. Las lecturas anterior y posterior coinciden. Se conservan dos boticas visibles, 6.437 referencias y perfiles DIGEMID, y en RUN-77 una licencia, una entidad fiscal, dos sucursales, dos productos, dos presentaciones y un Owner. La designación revocada sigue sin membresía. F02 real y F04–F05 permanecen suspendidos. Producción NO-GO.

[Catálogo POS](../../../backend/obj/run77-refine/refine-pos-catalogo-escritorio.png) · [Agregar al ticket](../../../backend/obj/run77-refine/refine-pos-modal-escritorio.png) · [Búsqueda móvil](../../../backend/obj/run77-refine/refine-pos-busqueda-movil.png) · [Añadir empleado](../../../backend/obj/run77-refine/blue-personal-movil.png).

## Composición visual Blue Studio

Base auditada `ed2976d7f62c3180b03836cd991184ded020fdd3`. Playwright midió el paquete anterior `index-CNAeKa_U.js` con la misma ficha sintética que el candidato. A 1366×768, la pantalla de datos de adopción medía 822 px de cuerpo para 596 px visibles. Exigía 226 px de desplazamiento y dos activaciones de acción tras ingresar los precios. La revisión separada medía 473 px. Capturas y traza en `backend/obj/run77-layout/adopcion-antes.*`.

La composición se compartió mediante `Modal`, `FormFooter`, `FormGrid`, `FormSection` y `ReadOnlyFields`. Se conservan la semántica de `Dialog`, la navegación por teclado, la recuperación y las validaciones especializadas. La ficha heredada de adopción y sus campos comerciales quedaron juntos. El alta local conserva la verificación de fuente para medicamentos. Los editores de recepción y transferencia mantienen sus propias páginas.

La adopción final mide 438 px tanto en 1366×768 como en 1920×1080, y 645 px en 768×1024. Los tres tamaños muestran el contenido completo. En 390×844 y 320×768 el desplazamiento interno es de 435 y 563 px, respectivamente. La acción permanece visible y el ancho no desborda. El contraste del cierre es 6,61:1. Tab recorre los controles del diálogo y Escape restaura el foco. Playwright obtuvo HTTP 201, un identificador de intención válido, precio exacto de 1,2345 y código interno automático en PostgreSQL aislado. [Medición y envío aislados](../../../backend/obj/run77-layout/adopcion-instalada.xml).

La lectura DEV en `medipos_dev` con TLS VerifyFull y 5434 confirmó 50 migraciones, 6.437 referencias y perfiles y dos boticas visibles. En RUN-77 se contaron una licencia, dos sucursales, una entidad fiscal, dos productos, dos presentaciones y una membresía. La designación de Kevin sigue revocada y sin membresía. F02 real y F04–F05 permanecen suspendidos.

Instalación efectiva en HTTPS 7243 con API PID 8864 y readiness 200. Los 34 assets y los cuatro archivos de entrada coincidieron por SHA-256. Chrome controlado por `/sw.js` cargó `index-DEKMYeYV.js` con la caché `medipos-shell-5c85cb4ca17956c1f643`. Tras la reanudación del clúster DEV existente, la lectura PostgreSQL repitió los mismos conteos. Evidencia en `backend/obj/run77-layout/dev-https-closure.log`, `dev-chrome-closure.log` y `dev-postgres-secondary.log`.

Compilaciones de TypeScript, Vite y runner .NET, ESLint y diff-check correctos. Vitest focal con 245 casos de consumidores acumulados tras corregir selectores y aserciones de presentación, 7 de POS con reejecución aislada de dos esperas y revalidación de Personal 32/32 tras retirar bordes anidados. Playwright de adopción y recorrido de módulos aprobados en PostgreSQL efímero. El recorrido tras el ajuste de Personal se documenta en `modulos-instalados.xml`. La última revisión conserva el tipo publicado cuando faltan la ficha y el nombre de categoría y pasó su caso de regresión focal.

| Módulo | Superficie | Patrón aplicado | Scroll necesario | Verificación | Estado |
|---|---|---|---|---|---|
| Plataforma | Boticas, propietarios, licencias, categorías, ficha global y carga oficial | Modal S/M, ficha lateral y editor de carga a pantalla completa | Categoría y gestión de licencia sin scroll. La carga de prueba cabe completa | Playwright con administración aislada. Solo los permisos y la fuente de carga usan datos sintéticos de lectura | Cobertura visual focal. Revisión y publicación con lote real fuera de este recorrido |
| Personal | Alta, perfil, sucursales, horario y estado | Rejillas, horario nativo y pie fijo | Mantenimiento sin scroll en escritorio y tablet. En móvil, el alta desplaza el cuerpo | Playwright de alta y cuatro editores secundarios. Vitest de mantenimiento | PASS visual representativo |
| Catálogo | Alta, adopción, corrección, precios y presentaciones | Modal M/L, secciones y pie fijo. Ficha lateral | Alta, precios y dos presentaciones sin scroll a 1366×768 | Medición antes/después y editores secundarios en Playwright. Vitest de cambios y recuperación | PASS visual representativo |
| Compras | Proveedor y editor de recepción | Modal con pie fijo y editor de página con rejilla y tabla | Según líneas. Proveedor comprobado en tablet | Chrome y Vitest | Cobertura representativa |
| Inventario y caja | Aperturas, ajustes, mínimos y arqueo | Fichas, rejillas y pie fijo | Ajuste y mínimo sin scroll a 1366. El conteo con filas desplaza el cuerpo | Playwright de ajuste, mínimo, conteo manual y cierre sintético. Vitest de recuperación | PASS visual representativo |
| POS | Presentación, cobro y anulación | Importes junto a resumen y pie fijo | Selector y anulación sin scroll a 390. Cobro desplaza 84 px con acción visible | Playwright en móvil, con venta confirmada en PostgreSQL aislado. Vitest de anulación | PASS visual representativo |
| Transferencias y comisiones | Solicitud, despacho, recepción, sencillo y reglas | Editor de página con tablas y fichas. Modal para regla y estado | Depende de filas. Nueva regla sin scroll a 1366 | Playwright de despacho sintético, recepción preparada y editor de sencillo. Vitest de transiciones | PASS visual representativo |
| Reportes, auditoría y configuración | Filtros, detalle y alta fiscal | Rejilla, drawer y pie fijo | Alta fiscal sin scroll a 1366 | Playwright y Vitest | Cobertura representativa |
| Importaciones y recuperación | Carga por página, avisos y conciliación | Edición existente y patrón común de cierre | Depende de resultados y registros | Navegación y regresiones con respuestas inciertas en Vitest | Aceptación de incidencias reales diferida |

El recorrido de secundarios pasó en 68,2 s y ejercitó 18 diálogos sobre la SPA publicada con PostgreSQL efímero. En la simulación se confirmó una venta y un cierre de caja. Se visualizó el formulario de anulación y la recepción del traslado tras despacharlo. Las capturas y métricas están en `backend/obj/run77-layout/secundarios-completo.xml`. Los cortes adicionales focales de consumidores pasaron 83 casos de plataforma, comisiones y efectivo tras revalidar la recuperación del XLSX, 15 de flujos afectados y 5 de catálogo compacto.

El paquete final pasó el corte de arqueo y carga oficial en 46,9 s y siete regresiones focales. A 390×844 el arqueo confirmado muestra «Resultado del arqueo», importes y «Cerrar» sin desplazamiento. A 1366×768 el editor oficial muestra la fuente a un lado, el archivo al otro y la acción fija. La prueba usó una respuesta sintética de lectura para la fuente, sin carga ni publicación. [Resultado final Playwright](../../../backend/obj/run77-layout/cierre-visual.xml).

## Consolidación Blue Studio

Base `edecc89d346a474307ade1c0de0f718bcdf5c0b0` más cambios locales. Inventario por router, controles editables, diálogos y consumidores de `shared/ui`. Se conservaron las primitivas de composición. Los controles especializados cubren horarios, fechas y rangos, importes, cantidades, porcentajes, RUC, correo y códigos de barras. El cupo de 1 a 5 sucursales pasa a selector. El contacto de proveedor sigue aceptando texto libre por contrato.

Personal comparte el editor de horario entre alta y edición. Los turnos ordinarios usan hora nativa y muestran duración y cruce de medianoche. Los horarios históricos conservan segundos y fracciones al editar. Nueva botica usa un solo pie de diálogo y lleva el foco al primer dato inválido. El rechazo local de RUC no numérico se verifica en Compras. Quedan pendientes la validación fiscal del RUC y el rechazo equivalente en la API.

Build TypeScript, Vite y .NET, ESLint y diff-check PASS. Vitest focal acumulado 281/281 tras corregir aserciones de copia obsoleta y repetir en serie los casos afectados por esperas. Once casos de creación de plataforma se revalidaron tras unificar el pie del diálogo.

Playwright aislado 1/1 en 81,9 s sobre HTTPS, PostgreSQL y autenticación sintética. Verifica selectores, vistas comerciales, plataforma, acceso inicial de Cajero y Químico, diálogo de nueva botica, proveedor y alta de Personal. El navegador no efectuó escrituras comerciales ni de plataforma. Los escenarios unitarios prueban los payloads afectados. Reporte `backend/obj/run77-blue/blue-final.xml` y capturas `blue-plataforma-escritorio.png`, `blue-inventario-tablet.png` y `blue-personal-movil.png` en esa carpeta. Los editores secundarios y la recuperación con incidencias reales conservan cobertura parcial. La aceptación de operaciones completas queda fuera de este recorrido.

Instalado en DEV HTTPS 7243. API PID 18628, readiness 200. El SHA-256 del manifiesto Playwright del paquete es `17d17533a9fa973601f8af3266f609205c8cc3371166c2403897f2510662bd27`. Los 33 assets y los cuatro archivos de entrada coinciden por SHA-256 con los servidos. El navegador DEV cargó `index-CNAeKa_U.js` tras recargar. Playwright con Chrome verificó que `/sw.js` controla la página y que la caché activa es `medipos-shell-b92571f7990c24e9d922`. Resultado en `backend/obj/run77-blue/dev-browser-worker.log`.

PostgreSQL DEV `7715467208234314412`, puerto 5434, VerifyFull/TLS 1.3 y 50 migraciones. Se conservaron 2 boticas visibles, 6.437 referencias y perfiles, y en RUN-77 1 licencia, 1 entidad fiscal, 2 sucursales, 2 productos y 2 presentaciones. La designación de Kevin ya estaba revocada y sin membresía antes de la consolidación. La lectura posterior confirmó el mismo estado. Reclamo Google real de F02 y F04–F05 suspendidos. Producción NO-GO.

## RUN-76 · Reparación del transporte XLSX y conciliación

Base `67e13091089cb3e84af8cca6eab007b7a957db38`. El trace `0e82ade2d45667c79af5889b1453e1af` registra `BadHttpRequestException` y HTTP 500 (`server.unexpected`) en 24,57 ms. No incluye SQLSTATE. Se verificó que el middleware fija 4 KiB para `/platform` y el XLSX verificado mide 1.137.511 bytes. Tras arrancar el PostgreSQL DEV existente y verificar su identidad física, `psql` en solo lectura por TLS confirmó que la versión `dev-ref-20261203-77c28f67` tiene 0 lotes y 0 filas. No existe lease o `failure_code` de esa versión.

El endpoint autorizado aplica el límite de archivo antes de leer y devuelve 400/413 saneados cuando corresponde. La prueba HTTPS atraviesa el límite anterior con 1.137.511 bytes y llega al rechazo de hash previsto. El caso sobre 16 MiB acredita 413 con `Expect: 100-continue`. La UI consulta la constancia automáticamente, trata un 404 inicial como observación insuficiente y conserva la versión original. El procesador conserva los handlers y acota cada página por reloj y cursor. El staging conserva el lease y el contrato existente, pues el fallo demostrado ocurre antes del procesamiento.

L1 .NET 20/20, Vitest 3/3 focalizado (48 fuera del filtro), build TypeScript/Vite, ESLint y diff-check PASS. La prueba de exceso se corrigió para observar la respuesta previa al envío del cuerpo. El fixture DOM simula pérdida de acuse y verifica un solo POST. Estos ensayos no acreditan carga real.

DEV API PID `8400`, SHA `7ec7808feb5d581af243236cebf2135e4b6b73146a47fc139e168e066bfcd025`, readiness/SPA 200 y plataforma invitado 401. PostgreSQL 18.4 aislado en 5434, PID `8092`. Se verificaron 31 assets del bundle inicial. La sesión Google real de Superadmin creó la categoría general Medicamentos y cargó `catalogoproductos.xlsx` por el selector automatizado y el endpoint oficial. Staging 200 en 22,04 s. Un único intento con `failure_code` nulo. El cliente rechazaba el cursor de publicación antes del primer POST porque aplicaba el decodificador de JSON exacto a un entero JS. Corregido número saliente, respuesta exacta y regresión React 3/3. Instalación únicamente frontend `/assets/index-DHWgqtoJ.js`, 31 assets cotejados y sesión/API conservadas.

El diálogo recuperó el staging sin reenviar el XLSX. Acuse terminal real de `18.460/18.460` filas recorridas, `6.437` publicadas y `12.023` excepciones del recorrido. PostgreSQL por TLS en una sola transacción de solo lectura confirmó 18.460 filas, todas con hash original y código de staging único, 17.255 válidas, 1.205 inválidas, 2.895 señales de coincidencia y 3.901 excepciones combinadas de staging. Las 6.437 publicaciones tienen códigos, productos y perfiles respectivos, con 0 inconsistencias de procedencia. Quedaron 5.739 candidatos en `needs_correction`. Las 12.023 no publicadas incluyen las excepciones previas y las filas apartadas durante la curación conservadora.

Chromium autenticado mostró el catálogo y la columna Código DIGEMID. Nombre `ACITREXOL` y código `47131` después de recargar devolvieron la misma referencia. Adopción NOT_RUN por decisión del operador hasta disponer de una botica autorizada. Catálogo global operativo DEV. Aceptación integral pendiente. Producción NO-GO.

## RUN-76 · DIGEMID referencial privado en DEV

Base `3f4c0f49222d2bfe92d222b0d780222518bc365c`. Documentada la procedencia local `HostUrl` del Observatorio en `Zone.Identifier`, la declaración de descarga del operador y el SHA-256 `77c28f67946410bc8944937ee0f6ea8cb4300ac41e203daf4d6141d062da3584`. La inferencia de alcance interno se limita a atributos factuales, conforme a los arts. 9.d y 78 del DL 822, con prohibición operativa de uso asistencial, redistribución y traslado a producción en el alcance autorizado. Esta decisión interna no acredita aprobación de DIGEMID. Se dejó nula la fecha oficial. El binario del candidato reprodujo el SHA normalizado `64121c0d02fd62230c150bc51f6c981a6eb17b687984dde7d148a817ddaaa1ad` en 8.584.382 bytes. [DL 822](https://www.wipo.int/wipolex/es/legislation/details/3412) · [Observatorio](https://www.digemid.minsa.gob.pe/webDigemid/notas/2025/observatorio-de-precios-de-medicamentos-cuenta-con-catalogo-de-mas-de-16-mil-productos-a-consultar/)

El manifiesto exige Development aislado, `127.0.0.1:5434`, `medipos_dev` y TLS VerifyFull. Se reemplazó el origen sintético en la configuración privada con rollback de API, frontend y configuración. Se conservaron CSRF, límite administrativo, roles dedicados, allowlist y handlers versionados. La publicación referencial por cursor se limita a una carga inicial aprobada, conserva la auditoría del mismo actor y excluye combinaciones, filas incompletas y conflictos. Los códigos del directorio se leen por página mediante el lector dedicado. La aceptación de este recorrido nuevo con datos reales permanece pendiente.

DEV PID `19740`, readiness/SPA 200, plataforma anónima 401, 31 assets por SHA-256. Chromium comprobó `/assets/index-1xsmNT0h.js` y quedó en el ingreso Google. API `494b4bb05842b4b7f9c12fecaf089ff42367c39dccb6b4a2db70cb19066f65f5`. `psql` por TLS en PostgreSQL 18.4 confirmó 0 lotes, 0 filas, 0 excepciones, 0 candidatos, 0 publicaciones, 0 referencias, 0 perfiles y 0 categorías activas Medicamentos antes de la instalación. Carga, publicación, búsqueda autenticada, persistencia tras recarga y adopción NOT_RUN. La intervención pendiente es el login Google del Superadmin.

L1 26/26 .NET, build API y frontend, ESLint y diff-check PASS. Una primera ejecución .NET se anuló por imposibilidad de conectar testhost dentro del sandbox. La primera pasada Vitest en paralelo dejó una espera vencida en la prueba de designación Owner. Esa prueba y cinco casos focales de catálogo pasaron 6/6 en una reejecución sin compilación concurrente. Sin CI integral. Producción NO-GO.

## RUN-75 · Cierre directo y frescura del catálogo

Eliminada la confirmación de descarte en las primitivas y en los editores de Compras y Transferencias. Se mantienen las guardas de escritura activa, conciliación y acciones destructivas. `rg` del árbol frontend verificó ausencia del componente, propiedades y textos retirados. El índice GitNexus estaba 79 commits atrás y sirvió solo para orientar el alcance.

La carga ofrece `Importar catálogo` tanto en vacío como con histórico. La prueba con transporte simulado envía XLSX, confirma publicación, vuelve a leer el directorio y presenta la referencia con el diálogo aún abierto. El canal entre pestañas invalida solo consultas de catálogo y publicaciones. La revisión conserva su versión original durante revalidaciones. Proveedores invalida únicamente las páginas de su directorio en el ámbito actual.

Verificación local. Primer corte 203/203; cortes de navegación, plataforma y compras 88/88 y de catálogo entre pestañas y plataforma 51/51, con solapamiento. El corte de POS, acceso, personal y transferencias tuvo 121/122 por una aserción que todavía exigía bloquear navegación al quitar una línea local. La regresión corregida pasó 1/1 y sigue comprobando el borrador persistido y cero escrituras. Build Vite/TypeScript, ESLint y `git diff --check` PASS.

Instalación frontend únicamente. DEV PID `23792`, API de RUN-75 conservada, readiness y SPA 200, endpoints protegidos 401 sin sesión. 31 assets y entradas cotejados por SHA-256. Bundle `/assets/index-CQiKHxyq.js`, HTML SHA-256 `3C3F7B867DC70A56A8C3051295EA6528FFB618F75E3E370C34A5121EE5D6EA75`.

`psql` comprobó PostgreSQL 18.4 con TLS VerifyFull y transacción de solo lectura en `127.0.0.1:5434`, 49 migraciones y 0 lotes, filas de staging, excepciones, publicaciones, referencias y perfiles. El flag y el permiso de búsqueda numérica están presentes. La respuesta del directorio excluye el dato de código DIGEMID, por lo que la columna no se presenta.

XLSX original `77c28f67946410bc8944937ee0f6ea8cb4300ac41e203daf4d6141d062da3584`. Normalizado RUN-69 `64121c0d02fd62230c150bc51f6c981a6eb17b687984dde7d148a817ddaaa1ad`. Las 18.460 filas, 14.559 altas propuestas y 3.901 excepciones corresponden al ensayo técnico aislado previo. DIGEMID documenta la consulta y el uso del catálogo para reportar precios. Queda por acreditar el origen del archivo exacto y la base aplicable a su incorporación a DEV, separada de reutilización comercial. Carga y publicación DEV NOT_RUN. La fuente RUN-73 queda excluida del diálogo ordinario. [Referencia oficial](https://www.digemid.minsa.gob.pe/Archivos/Resoluciones/DFAU/2021/RD_DFAU_030_2021.pdf#page=3)

## RUN-75 · Admisión privada y Blue Studio

Base `2b83de740f65d7be7a4c1bba4c6cc5776169a41d`, candidato local. La admisión OIDC valida correo verificado y autoridad antes de emitir sesión. El sondeo de invitaciones de un sujeto nuevo revierte el perfil provisional y el reclamo posterior persiste identidad y vínculo en la transacción autorizada. La aceptación legacy por enlace mantiene la aprobación del Owner como requisito para una sesión comercial.

| Frontera | Evidencia | Veredicto |
|---|---|---|
| Admisión y revocación | 81/81 .NET focales, incluido host HTTPS con OIDC sintético, rechazo de sujeto nuevo y revocación de última membresía. | PASS L1. Google real y escrituras de invitación en PostgreSQL NOT_RUN. |
| Formularios y Catálogo | 131/131 Vitest focales, ESLint, build TypeScript/Vite y build API PASS. Chromium mostró el ingreso sin desborde a 390 y 1280 px. | PASS L1 y vista de ingreso real. Formularios autenticados y aceptación por rol NOT_RUN. |
| Instalación | PID DEV `23792`, readiness/SPA 200, plataforma y boticas sin sesión 401, 32 assets cotejados. API SHA-256 `DEB55B99182D05647CFF5F1CACD4F8AB45A1FB821FE1F701E236E66E1E1F9EE3`, HTML `1D0748189FA0B153983A7AD888425D80FF5FD8596F972598D2DDF1C8C1EA73F6`. Chromium mostró `index-DZcWH599.js` tras navegación nueva. | PASS instalación DEV. |
| Reset | Lectura PostgreSQL 18.4 en 5434, 49 migraciones, 66 tablas de aplicación, 61 FORCE RLS, 23 guardas TRUNCATE, usuarios 2, Superadmin verificado 1, boticas 0, categorías 1, medicamentos publicados 0 y lotes sintéticos 0. | Preflight de lectura PASS. Simulaciones autenticadas, reset, conteos finales y limpieza PWA NOT_RUN. |
| DIGEMID real | XLSX cotejado, SHA-256 `77C28F67946410BC8944937EE0F6EA8CB4300AC41E203DAF4D6141D062DA3584`. | BLOCKED por procedencia exacta y base aplicable al uso interno del archivo. Importación y publicación reales NOT_RUN. |

Producción NO-GO.

## RUN-74 · Recuperación funcional de Superadmin

Base `fa015dd460f300826b170292de29a5bdca39c126`. Se contrastó la restricción de cabecera introducida en `d3e4fd4` con el navegador real. El bootstrap por UUID histórico sigue fuera del formulario de Gmail; la regularización reutiliza el cambio de designación bajo el candado de licencia y las políticas existentes.

| Flujo | Evidencia | Veredicto |
|---|---|---|
| Licencias y Propietarios | Ámbitos SQL en 5434 con cero filas, Licencias abrió en sesión real con SmartSearch. Vitest ejerce el alta única con constancia desde ambos vacíos. | PASS lectura PostgreSQL y contrato UI simulado. Alta real y mutaciones NOT_RUN. |
| Regularización | Extensión aditiva de `initial-owner/change` para estado sin fila o revocado. Prueba focal de observación exacta, licencia no operativa, historial, reclamo y fila nueva. Sin migración. | PASS lógica con dobles. Escrituras de regularización y reclamo en PostgreSQL NOT_RUN. |
| Categorías | Alta `Simulación DEV RUN-74` por Chrome, confirmación, recarga y `COUNT=1` con credencial de revisión. | PASS real. |
| Catálogo sintético | Diálogo autenticado mostró fuente RUN-73 y CSV. Selector automatizado expiró antes de elegir archivo. PostgreSQL `0` lotes y `0` publicaciones para el origen. | BLOCKED carga manual. Curación, publicación y adopción NOT_RUN. |
| Candidato | Backend SHA `4BF6E609A3F4A854ECF4B65AE161DEABEC670EDE339A106C780EB66F57ED29C2`, HTML SHA `79137824CA403F5578D609B0F8CA65BCB30BBB7B31FCF1AA53F5A3702B880EBC`. API/SPA 200 y plataforma anónima 401. | PASS instalación. Aceptación autenticada del nuevo bundle pendiente de login. |

L1 123 .NET, 48 Vitest, builds y lint PASS. Se repitió el corte Vitest sin carga de compilación después de cinco fallos en la pasada concurrente; el pase final fue 48/48. No se acreditó una causa individual para las esperas de esa primera pasada. L2 lectura PostgreSQL y categoría real únicamente. XLSX real permanece sin términos de reutilización acreditados para el archivo exacto. Producción NO-GO.

## RUN-73 · Desbloqueo operativo de DEV

Base `0878252da1a25f7b3e4fe5a1c10488ee32b3ec87`, con candidato local diferencial. Respaldo y restore ejecutados con PostgreSQL 18.4. Huellas por tabla y secuencia, 49 migraciones, ownership, DDL, ACL y FORCE RLS reconciliados. Las únicas diferencias textuales del DDL restaurado fueron tres expresiones CHECK con el cast `varchar[] → text[]` desplegado por elemento en el destino y ocho listas de roles RLS con orden invertido. El cotejo exige el mismo contenido después de esas transformaciones específicas. El clúster compartido, LAB y la configuración previa de DEV se conservaron. Bootstrap revocado y rollback privado disponible.

| Frontera | Evidencia y persistencia | Estado |
|---|---|---|
| Corte a 5434 | Loopback, TLS 1.3 y SCRAM. VerifyFull válido y rechazo de CA, SAN y transporte plano. Lector con funciones y sin acceso a tablas comerciales; runtime sin agregado/directorio incluso con GUC impostada. | PASS real PostgreSQL |
| API y SPA | PID 8128, conexión efectiva solo a 5434. `/health/ready` y `/` 200, `/platform/session` y `/platform/official-catalog/sources` anónimos 401. SHA HTML `D0C9310357803CEDA27AF6FB9218C42E0564F60CB5AD4CA4688D9C29DFEBBE8F`. | PASS real HTTPS |
| Propietarios y Licencias | Consultas SQL reales del lector por ambos ámbitos ejecutadas con cero resultados. Falta revalidar API/UI y `ScopeAvailable=true` tras login Google. | PASS SQL, NOT_RUN autenticado |
| Catálogo de simulación | Origen reservado `dev_simulation_run73` con SHA `e7655370cdc6e2e5326c116851273b24113646d94cd4c41cbebf037a701d46d1`, tres credenciales TLS y alcance de la única identidad de plataforma. Rechazo de ese origen fuera de DEV aislado o con credenciales que apunten a otra base. | PASS configuración, NOT_RUN staging/publicación |
| XLSX DIGEMID | Huella cotejada con RUN-69/70. La ausencia de `SourcePublishedAtUtc` es compatible con staging y publicación inicial; no permite establecer orden de actualización frente a una versión previa. Acceso público y fecha declarada de actualización no acreditan autorización del XLSX exacto para carga DEV o reutilización comercial. | BLOCKED para incorporación real |

L1 52/52 .NET, build API sin errores ni advertencias. No se iniciaron CI ni operaciones autenticadas aún. Pendientes Google Superadmin, flujos persistidos de prueba, identidad reclamante y fuente real. Producción NO-GO.

## RUN-72 · Superadmin operativo DEV

Base `d0fe4fcb1074612f9fa1027c66428e8f1e324c77`. PostgreSQL compartido 18.4 en 5432 con `medipos_dev` (49 migraciones, cero boticas y referencias publicadas) y LAB. TLS apagado en el compartido. Puerto 5434 libre en el preflight. Sin cambios de configuración, roles ni datos en el clúster compartido.

| Frontera | HTTP y persistencia | Resultado visual | Estado |
|---|---|---|---|
| Inicio y Boticas | Admisión real Google; conteo DEV de cero boticas. Métricas globales y escrituras pendientes. | Boticas vacía con un buscador. Inicio y navegación accesibles. | Lectura base PASS; métricas y acciones BLOCKED |
| Propietarios y Licencias | Lector no aprovisionado; sin `ScopeAvailable=true` ni cambios persistidos. | Aviso de indisponibilidad visible en ambas rutas. | BLOCKED |
| Medicamentos y Categorías | Sin cambios del catálogo. Sin fuente aprobada ni publicación. | Chromium a 390 y 1280 px, buscador sin recorte con el bundle final; pestañas y vacío de categorías observados. | UX PASS; carga, búsqueda con datos y adopción BLOCKED |
| Candidato y destino | DEV PID 16164, readiness 200, plataforma sin sesión 401. 31 activos locales y 15 respuestas verificadas por hash, HTML `D0C9310357803CEDA27AF6FB9218C42E0564F60CB5AD4CA4688D9C29DFEBBE8F`. | Bundle `index-CzJq0WuH.js` instalado sin pérdida de la sesión original. | Frontend PASS; corte backend, restore y TLS PostgreSQL NOT_RUN |

**L1** Puerta DEV en 5434 RED antes del cambio y 44/44 .NET GREEN después. Plataforma 44/44 Vitest, builds API/React, ESLint y diff check PASS. Se probó en memoria la generación de CA, cadena y SAN IP/DNS; aún falta la conexión PostgreSQL VerifyFull y sus negativas. Se prepararon scripts locales de respaldo, restauración y corte con rollback. La autorización administrativa para respaldo de DEV en 5432 y bootstrap aislado en 5434 quedó solicitada.

**DIGEMID** El SHA del XLSX coincide con RUN-69/70. Pendientes la publicación oficial del archivo exacto y la autorización aplicable a carga DEV y reutilización comercial. Se conserva desactivado `OfficialCatalogWeb`. `RUN72_PARCIAL`, producción NO-GO.

<a id="run-48"></a>
## RUN-48 · Cierre funcional MB03-C

Base `36fb6f437c0c373cb0606330b04815ed4baa735d`, rama diagnóstica, árbol inicial limpio. [Backend 46518361856](https://github.com/saintdeyb321/MediPOS/actions/runs/46518361856) acredita 4361/4361, cero fallos/omisos, únicamente para `69aa72a`. [B-02 46527692094](https://github.com/saintdeyb321/MediPOS/actions/runs/46527692094) acredita legacy, direct, pricing, opening y access en 36fb6f4. PWA job 142233025093 acreditó el recorrido de shell hasta aislamiento y falló en `PWA_POS_PREPARE` con ASSERT. Su primera aserción exacta no está publicada. El arnés ahora distingue seed, sesión, caja y preparación con estados saneados.

| Frontera | Evidencia diferencial |
|---|---|
| Renovación | RED por vigencia que no aumentaba en caja montada. GREEN con preparación cerca del vencimiento, tres reintentos transitorios y espera mínima tras cada acuse. Web Lock, abort de contexto y verificación de sesión, rol, licencia, turno, sede, caja y reloj. Una revalidación temprana puede reducir la vigencia y aplica cambios sin ampliar el plazo. El servidor debe volver a confirmar cualquier renovación. |
| Catálogo | RED por cursor y versión sin actualizar. GREEN con páginas incrementales y resync en una transacción de IndexedDB. La regresión v1→v2 conserva UUID, payload y hash. El decodificador omite el precio opcional ausente para que JSON exacto pueda guardar unidades legacy y unidades v2 con precio heredado. Ese defecto se reprodujo localmente y no se atribuye al ASSERT remoto. |
| E4 por variante | El arnés detiene y reinicia la API HTTPS real conservando origen, PostgreSQL y navegador. Prueba F5 con servidor detenido, reautenticación y v1→v2, y verifica la venta online por constancia tras ocultar el acuse. Comprueba carrito no enviado, falta de un tercer evento offline, stock, pagos, auditoría y ticket. El verificador exige los tres marcadores. Los escenarios previos de ámbito y revocación siguen en el piloto. |

**L1 PASS** 33 Vitest, 11 preflight .NET, 9 pruebas del verificador, build React opt-in, build E2E, ESLint, formato focal y diff check. **E4 NOT_RUN** Docker ausente. **L3 pendiente** para el SHA que publique el operador. Conservar Control MB02, EXPLAIN y alertas reales según RUN-47. Flags off y producción NO-GO.

<a id="run-47"></a>
## RUN-47 · Access y continuidad POS de MB03

Base `69aa72aa250cd7c9697b9074717d84246a0522a8` en `ci/postgres-diagnostics-8bc6b4c`. [B-02 46517311578](https://github.com/saintdeyb321/MediPOS/actions/runs/46517311578) acredita legacy/direct/pricing/opening/PWA en esa base. Access falla en `ACCESS_PERSISTENCE` tras superar ingreso y reclamo. La aprobación integral anterior de RUN-46 pertenece a otro SHA.

| Frente | Evidencia diferencial |
|---|---|
| Access | RED real de EF/Npgsql con `ToQueryString`: EndsNextDay es unmapped. GREEN compila la consulta con `start_time > end_time`, filtrada por membresía y tenant. El piloto conserva la cuenta de 7 turnos nocturnos y verifica las 14 ventanas exactas por día, además de rol, sede, auditoría y sesiones. Formato E2E focal PASS, incluidos los tres diagnósticos del proxy. Read back PostgreSQL de horarios NOT_RUN local. |
| C · Preparación y admisión | POS solo activa contingencia en la ruta canónica sin intención en URL, con ambos flags y ante pérdida de transporte. La lease local conserva cuenta, membresía, sede, caja e instalación. Se prepara tras verificación online, revalida sin extender por polling y puede acortar la vigencia. El shell deja pasar respuestas HTTP sin usarlas para autorizar la contingencia. |
| C · Escrituras | La misma cerradura de navegador protege el cobro directo, la confirmación legacy y la cola POS. Si hay constancia incierta, solo se deja verificar el original. La reserva de saldos exactos se serializa con la escritura IndexedDB. RED: dos pestañas encolaban el último stock. GREEN: una sola entrada. F5 descarta edición, conserva el UUID confirmado localmente y reintenta el mismo payload. Revocación y cambio de cuenta aíslan saldos, eventos y recibos. |
| C · Reconexión y E4 | El coordinador revalida autoridad, concilia por UUID y muestra conflictos/rechazos por ámbito. B-02 PWA conserva shell y aislamiento, incorpora preparación real, F5, pérdida de acuse/replay v2, ticket, conflicto entre dos instalaciones, revocación y lectura de efectos PG. El gate distingue PWA POS del shell. E4 NOT_RUN sin Docker. |

**L1 PASS** 26 Vitest offline en su última ejecución, 78 Vitest de router/POS en verificación focal, 11 preflight .NET, 8 del verificador, build React con ambos flags y build .NET E2E, lint focal, formato focal, YAML y diff check. **RED esperados** traducción EF y reserva concurrente. **L2/L3 pendientes** Access PostgreSQL y aceptación PWA/Chromium/PostgreSQL del candidato. Falta ampliar E4 para reinicio de API, transición legacy v1→v2 en el mismo navegador y pérdida de acuse del checkout online seguida de uso offline. EXPLAIN/alertas reales siguen su gate anterior.

**Siguiente acción** publicar un solo SHA, recoger B-02 automático y ejecutar Backend validation manual sobre ese SHA. Control MB02 y aceptación MB03 separados. Flags off. Producción NO-GO.

<a id="run-46"></a>
## RUN-46 · Candidato para los dos pilotos pendientes

Base `277fc41794e5141cbb7aab7e0d64f22c581ba3d4`, rama diagnóstica, árbol inicial limpio. [Backend 46509300995](https://github.com/saintdeyb321/MediPOS/actions/runs/46509300995) acredita 2745 unitarias, 925 PostgreSQL 18.7, 8 arquitectura y 683 Vitest, todas PASS, cero omitidas, formato integral PASS. [B-02 46505738677](https://github.com/saintdeyb321/MediPOS/actions/runs/46505738677) acredita legacy/direct/pricing/PWA. Opening falló en `OPENING_FORM` con BROWSER tras dos 403 esperados. Access falló en `ACCESS_UNVERIFIED` con ASSERT tras 403/200 de la designación.

| Piloto | RED y cambio | Evidencia diferencial y pendiente |
|---|---|---|
| Opening | El selector parcial de lote resolvía dos controles en Chrome con React compilado (lote y vencimiento). El piloto verifica la ruta y encabezado de Inventario, usa dos etiquetas exactas y comprueba en la tabla el lote, vencimiento, cantidad y costo. | RED por strict mode; GREEN real en Chrome con transporte doble y cero escrituras antes de revisar. Vitest manual/XLSX 2 PASS y 17 fuera del filtro. El piloto conserva el único POST, la pérdida de acuse, la recuperación y las aserciones de inventario y auditoría. E4 de apertura NOT_RUN local. |
| Access | RED sin red: `PostConfigure` dejaba un gestor dinámico ya inicializado. El nuevo preflight pasa al configurar el proveedor sintético antes de que ASP.NET cree el gestor. El piloto reinicia la evidencia PKCE por callback y separa inicio/CSRF, intercambio, sesión, directorio y persistencia con etapas ya admitidas por el verificador. | GREEN preflight 10/10. Probe HTTPS local con ASP.NET, Chrome/Playwright y persistencia sintética: callback y PKCE válidos, identidad guardada con verificación falsa, sesión 200 y cero accesos al descubrimiento de designaciones. Pruebas HTTP de autenticación 6/6. El piloto mantiene las negativas y la comprobación de ausencia de membresía con PostgreSQL. E4 de Access NOT_RUN local. |

Build React y E2E PASS, con 0 errores y 0 advertencias .NET. Diff check PASS. El formato focal en el proyecto E2E (SDK 10.0.401) reportó tres diagnósticos de espaciado en el bloque de proxy idéntico a HEAD. La evidencia local de ambas fronteras no acredita persistencia real de la apertura, reclamo real, RLS ni aceptación E4. No hay Docker local. El candidato modifica solo el arnés de pruebas y este registro. El verificador XML permanece intacto. El operador publica un único SHA y comprueba ambos CI sobre ese SHA. POS offline y MB04 esperan Control MB02. Flags off. Producción NO-GO.

<a id="run-45"></a>
## RUN-45 · Estabilización de MB02/MB03

Base `f544d574ec94174e2290ffb6ef4fd35b5220f298` en `ci/postgres-diagnostics-8bc6b4c`. RUN-41–44 se conservan. Esta ejecución no modifica los niveles de evidencia de los casos de uso.

- [Backend 46462129157](https://github.com/saintdeyb321/MediPOS/actions/runs/46462129157), intento 1. Job 142000919928 en PostgreSQL 18.7: 2738/2742 unitarias, 8/8 arquitectura, 921/924 PostgreSQL y formato FAIL. Job frontend 142000919110: 683/683 y build/lint PASS. Total 4350/4357 y cero omitidas.
- [B-02 46461084352](https://github.com/saintdeyb321/MediPOS/actions/runs/46461084352), intento 1, mismo SHA. Seis jobs fallaron en el paso del piloto. En legacy/direct/pricing, el flujo del gate previo indica exit 0 del ejecutor y fallo de identidad al no publicar marcadores. En opening/access/PWA, el ejecutor devolvió 1 y la primera frontera no quedó visible. 46456829002 intento 2 corresponde a `362feb0`.

| Circuito | Corrección | Frontera de validación |
|---|---|---|
| E1 · Plataforma y sesión | Las cuatro instancias de teorías de plataforma esperan el contrato previo. La ruta de actividad se registra solo con el opt-in de sesiones extendidas. La ruta activa conserva el origen exacto, CSRF, autoridad vigente y límites de sesión. | HTTPS sintético en loopback: 4/4 plataforma. La clase de autenticación pasó 30/31 en la primera ejecución. La única falla correspondió a la prueba nueva sin un directorio de Owner sintético. Se corrigió la composición del fixture y las 3 variantes de la teoría pasaron (omitido, false, true sin permiso). Las otras 28 pruebas de autenticación conservaron su resultado PASS. |
| E1 · Histórico 34→37 | Se parte de una BD efímera migrada hacia 34. El fixture usa SQL parametrizado de ese esquema, con dos tenants, cuatro sedes y compras/stock/ventas/pagos/comisiones/reversiones. Evita el Down expresamente irreversible de la migración 37. Se preservan comparación por contenido, demás upgrades, almacenamiento vacío de invitaciones y sus pruebas de acceso. | SQL 0→34 generado offline y fixture compilado. Persistencia y políticas con PostgreSQL 18 NOT_RUN local. |
| E1 · Inventario y avisos | Expectativa de inventario incluye Gmail como tabla SQL-owned y comprueba la denegación de actor ausente. Las variantes de FK de avisos aíslan las referencias de la unicidad de episodio activo. La colisión 23505 tiene un caso separado. | PostgreSQL 18 NOT_RUN local. La causa exacta del fallo remoto de FK sigue sin SQLSTATE acreditado. |
| E2 · Evidencia B-02 | El gate lee XML xUnit v3 y exige un piloto real, exit 0, cero errores/fallos/omisiones, SHA/build/modo/runtime y marcadores únicos. El XML y log crudos quedan efímeros. Los seis modos y sus aserciones se conservan. | xUnit 4.0.1 retuvo el output en una ejecución PASS y en otra con un fallo deliberado. El verificador leyó los XML reales con identidad sintética en copias de prueba y rechazó el fallo aun con marcador PASS. 7 pruebas del verificador, YAML y sintaxis Bash PASS. |
| E2 · Opening, Access y PWA | Diagnóstico estático de la primera frontera, incluidos fixture/host/P0, UI/decimal/recuperación de apertura, reclamo/autoridad/persistencia/sesión y activación/control/caché/egress/fallback. Publica etapas y códigos permitidos; la excepción real conserva el fallo. | Chromium/PostgreSQL NOT_RUN local. Primera aserción remota por modo todavía sin evidencia. |

**Validación local.** Build de la solución y del arnés E2E PASS, 0 errores y 0 advertencias. Preflight E2E 9/9, verificador 7/7, formato focalizado y diff check PASS. La verificación integral de formato ejecutada una vez con 10.0.401 devolvió exit 2 con diagnósticos ENDOFLINE en archivos ajenos al cambio (LF en el índice, CRLF en el checkout Windows). Gate integral con el SDK de CI 10.0.402 NOT_RUN local. Sin Docker disponible y sin pruebas contra DEV.

**Control.** El operador publica un único SHA y ejecuta Backend validation manual y B-02 automático sobre ese SHA. Exigir backend/frontend y los cinco modos comerciales aprobados, más PWA con evidencia propia. EXPLAIN y validación real de alertas siguen pendientes de destino aislado. C de MB03 y MB04 esperan una base estable. Flags desactivados. Producción NO-GO.

<a id="run-44"></a>
## RUN-44 · Control final MB03

Base 362feb0aade84f3319a7f7574454cc3f8b2e0b72, rama ci/postgres-diagnostics-8bc6b4c. RUN-41–43 se conservan. El operador acreditó legacy/direct en [46451591154](https://github.com/saintdeyb321/MediPOS/actions/runs/46451591154) sobre 444e99a, intento 1, PG18.7, runtime medipos_test_runtime. Direct 141963284600 confirmó recepción, navegación, conservación del carrito, F5, pago, pérdida de acuse y recuperación, ticket, persistencia, denegación, anulación y reversión.

En [46456829002](https://github.com/saintdeyb321/MediPOS/actions/runs/46456829002), atribuido por el MD a la base actual, los cinco jobs fallaron en Run isolated browser scenarios. IDs 141982013406 (legacy), 141982012558 (direct), 141982013205 (pricing), 141982012991 (opening) y 141982013213 (access). El conector entrega estados de jobs y pasos sin salida saneada por escenario. El backend integral de ese SHA sigue sin evidencia disponible. El Control MB02 permanece rojo.

| Circuito | Evidencia y decisión |
|---|---|
| S · Gate B-02 | RED con la salida del runner xUnit real usando ITestOutputHelper, capturada en una prueba sintética aislada. El runner antepone el nombre completo del método y [OUTPUT]. El filtro del SHA auditado rechazó ese prefijo y descartó los marcadores. GREEN elimina solo el envoltorio del método exacto del piloto, aplica la allowlist, exige identidad de SHA/build/modo/runtime, inicio y fin por modo y propaga el exit code. Los escenarios remotos pueden tener fallos adicionales sin evidencia disponible. |
| S · AVI-02/05/06 y REP-07 | La migración publicada 46 otorgaba UPDATE(resolved_at) a logins que cumplían ACL de otras tablas, sin exigir el runtime configurado. La correctiva 47 revoca permisos directos de esa columna para grantees distintos del dueño, preserva RLS y el trigger, y requiere GRANT explícito al runtime aprobado. Down conserva la revocación. La migración 46 y su backfill permanecen intactos. Recovery extiende el historial verificado a 47 sin omitir el payload previo en el cruce por 46. |
| S · Avisos y stock en vivo | RED/GREEN DOM con cero productos críticos en el dashboard y un episodio persistente todavía abierto. La fila y el detalle identifican la observación del escáner. El dashboard presenta existencias actuales y la lectura sigue independiente. Sin umbral ni recálculo de stock adicional. Pruebas PostgreSQL preparadas para resolución única, dos tenants, rollback, denegación tras 47 y conteo de lecturas. |
| S · INT-18 PWA | Sexto job del mismo B-02, build legacy, marcadores propios, aislamiento existente. Los otros cinco modos conservan Service Workers bloqueados. El modo pwa sigue probando el shell, caché aislada y denegaciones, sin acreditar una venta. |
| C · POS offline | Bloqueado por Control MB02. Reanudar solo tras PASS integral de backend y los cinco modos comerciales del mismo SHA. Continuar entonces con prepareOffline, POS habitual, outbox durable y recuperación original bajo las restricciones de la fase. |

**Validación local.** PASS build .NET y arnés E2E, 67 .NET focalizadas, 9 preflight del arnés reconstruido y 14 Vitest de avisos. ESLint, build React legacy y formato whitespace focalizado PASS. Bash/AWK 53/53 incluyendo cinco rechazos esperados del filtro anterior ante salida real con prefijo xUnit, validación de seis modos y entradas hostiles. YAML y diff check PASS. EF sin cambios pendientes, SQL 45→46 idéntico byte a byte a RUN-43. SHA-256 de 46→47 `5637bf43186acdeffdcb79d7da0ee506df5ba5b217941101d8365796567acabf` y 47→46 `a56d207606e10d0c44c417f0a19ad2227189170824893651921a9154498501a3`. Sin cambios de RLS ni datos. PostgreSQL, EXPLAIN y Chromium/PWA real NOT_RUN, con Docker CLI y pipe ausentes.

**Siguiente acción.** El operador publica una sola vez y acredita Backend validation y B-02 sobre el mismo SHA. Para MB02 contar los cinco modos comerciales, con SHA/build/PG, más backend completo y los upgrades históricos incluyendo 45→46→47. Para S acreditar PWA por separado y correr regresiones reales de alertas, RLS y EXPLAIN de ranking/stock/avisos en destino aislado con dataset representativo. El [procedimiento de aprovisionamiento](../../../backend/README.md#aprovisionamiento-de-resolución-de-avisos) requiere permiso de columna explícito después de 47. Producción NO-GO.

<a id="run-43"></a>
## RUN-43 · MB03 episodios, gate en cinco modos y piloto PWA

Base `444e99a0fab0696ed26ffe2402db8ca5d9696842`, rama `ci/postgres-diagnostics-8bc6b4c`. Se aplicaron los principios ub-mode de RUN-20. GitHub Actions [46451591154](https://github.com/saintdeyb321/MediPOS/actions/runs/46451591154), atribuido a esa base por el documento del operador, informa legacy SUCCESS (141963285115) y direct SUCCESS (141963284600), ambos con todos los pasos aprobados. El workflow de esa base exige P0–P5 y RECEIPT/CHECKOUT respectivamente. Este resultado conserva la evidencia D de RUN-42 y acredita el recorrido directo de la base. El conector no suministró versión menor ni resultados por aserción. No hay backend integral ni los modos adicionales acreditados para este candidato.

| Circuito | Resultado local | Frontera pendiente |
|---|---|---|
| B · AVI-02–07 y REP-07 | Mig. 46 preserva payload, UUID y lecturas. Una sola resolución por fila, guardada con UPDATE de columna bajo FORCE RLS. La unicidad parcial da un episodio abierto por lote o por producto/sede. El escaneo ya existente serializa observaciones por tenant en PostgreSQL. Reutiliza el riesgo vendible y mínimos del dashboard, incluso el mínimo explícito 0. Vencimientos de nuevos episodios solo para producto activo y lote disponible en ventana Lima. Los vencidos y cajas abiertas siguen como indicadores. RED DOM comprobó que se rechazaba un aviso sin lote. GREEN muestra stock con campos de lote nulos, estado Resuelta y lectura independiente. | PostgreSQL y EXPLAIN NOT_RUN local. Regresiones aisladas preparadas para concurrencia, dedupe, reapertura, lecturas y 45→46 conservando historial. Los ciclos se observan entre escaneos, no entre transacciones de stock. El estado del aviso de stock refleja el último escaneo. |
| V | B-02 conserva aislamiento y cubre legacy/direct/pricing/opening/access en cinco jobs. Toggle de compilación solo en direct/pricing. Bash/AWK 35/35 sintéticos verifica por modo marcadores, SHA/motor, salida no cero, duplicados, ausencia y filtrado de entradas hostiles. YAML PASS. | Los cinco modos y backend-validation se deben ejecutar para el mismo SHA final. Los resultados del ancestro no cubren el candidato. |
| C · INT-18 | VM confirma instalación del manifiesto público y limpieza exclusiva de cachés de shell antiguas. Piloto `pwa` preparado en el arnés existente: registro real, fallback offline de contingencia, negativas HTTP, caché aislada de un segundo contexto y prueba de denegación de otro puerto. Usa proxy sumidero, excepción local por puerto exacto y certificado efímero fijado. | Chromium con Service Worker y PostgreSQL NOT_RUN. El modo es separado de los cinco gates y se ejecuta según [runbook](../../../backend/tests/MediPOS.E2E/README.md#piloto-aislado-con-service-worker). POS offline integrado espera Control MB02. |

**Sobre la migración.** 45→46 conserva las filas anteriores. Para avisos con fecha sustituida, registra una resolución de mantenimiento y conserva lectura/historia. El soporte de Recovery revalida esa clasificación y compara todos los campos legacy en el cruce a 46. Los respaldos/restores de esquema 46 siguen comprobando toda la fila, incluida la resolución. Down rechaza con datos incompatibles (episodios de stock o fecha de resolución). SQL offline verificado sin cambios pendientes EF ni DDL de extensiones. SHA-256 de subida `ae9eb59357273c265e8afa58ed5877398bf12bd47143162a4ed4e6f68a3d382d` y de bajada `40e2f72e4f210b15abac1d43894cfe47b7ca1b8be17155c9e96b4d5be97733ec`. Un runtime nuevo requiere `SELECT, INSERT` y `UPDATE (resolved_at)` en `notifications` después de aplicar 46. `notification_read_states` conserva `SELECT, INSERT` y FORCE RLS. No se aplicaron migraciones ni GRANT operativos.

**Gates locales** PASS build .NET (SDK 10.0.401), build legacy de React (Node 24.18.1), tipos/ESLint y formato whitespace focalizado. 94/94 .NET focalizadas y recorte final 31/31 que incluye las 28 de Recovery y 3 HTTP sobre HTTPS loopback y persistencia con dobles. Arquitectura 8/8, preflight 9/9, Vitest 22/22 y Bash/AWK 35/35. La comprobación EF identificó inicialmente que el generador perdió el esquema public de pg_trgm/unaccent en metadatos nuevos. Se conservaron las anotaciones originales sin DDL de extensiones y EF confirmó el modelo. YAML y diff check PASS. Las variantes PostgreSQL reales, EXPLAIN y Chromium con/sin SW del candidato quedaron NOT_RUN.

**Siguiente acción.** El operador publica un SHA y ejecuta B-02 una vez (push automático del MD o dispatch si no se registra), y despacha Backend validation - PostgreSQL 18 sobre el mismo SHA. Exigir pruebas reales en cinco modos, upgrades 34→37, 40→41, 43→44, 44→45 y 45→46, reversión de comisión y concurrencia de avisos. Medir EXPLAIN en runner aislado. La aceptación del Service Worker `pwa` se registra aparte. Con MB02 aprobado, reanudar C en preparación automática, venta offline con cola y acuse original, revalidación y prueba de dos instalaciones; mantener flags apagados. Producción NO-GO.

<a id="run-42"></a>
## RUN-42 · MB03 reanudación D, B y C independiente

Base 459d2567b9d11e68e41a9dd8b902826719d1eea3, rama ci/postgres-diagnostics-8bc6b4c. El operador aportó B-02 [46345606405](https://github.com/saintdeyb321/MediPOS/actions/runs/46345606405), intento 1, sobre MB02 90f9cb9f7bb062a1aa67740639347a2c9064a22c, PostgreSQL 18.7. Legacy PASS (141607054765). Direct FAIL (141607055145) después de RECEIPT/DRAWER/CHOICE PASS. NAVIGATION FAIL sin aserción publicada. UNSENTRELOAD y etapas siguientes NOT_RUN. Es evidencia de ese SHA, con pricing/opening/access y backend-validation del Control MB02 aún requeridos. A y RUN-41 conservan su alcance original.

| Circuito y UC | Evidencia nueva | Límite |
|---|---|---|
| D · CAJ-08 y checkout directo opt-in | RED con AppRoutes y consulta diferida al volver de Caja. Se reproduce pérdida de tres líneas durante un nuevo montaje. GREEN conserva las tres líneas y oculta el espacio hasta acreditar el acceso. Recarga, cambio de cuenta/sesión/sede/caja, revocación y logout no arrastran la edición volátil. Renovar el plazo de actividad dentro del mismo login conserva el carrito. Cero POST antes de confirmar. Se corrigió el selector del arnés con el nombre accesible «Arqueos y cajas», destino y retorno comprobados, fases NAVTOCASH/NAVTOPOS/CARTRETAINED saneadas. | Evidencia DOM y preflight. La coincidencia de ambos defectos en el run histórico no está acreditada. El arnés Chromium/HTTPS/PostgreSQL queda NOT_RUN local. |
| B · AVI-01–07 y REP-07 | RED: el aviso de una caducidad anterior seguía accionable. GREEN: la proyección comparte el horizonte de 30 días, exige lote, sede y fecha de la entrada vigente, conserva el historial y el estado leído. Campana por sede con prioridad textual, teclado y una lectura compartida de lista/contador dentro de 30 s. Owner comparte una lectura de dashboard para stock, vencimiento y caja. Auditoría detallada, lectura explícita y conciliación conservan sus contratos. | EF traduce sin conexión y el HTTP loopback usa dobles. Avisos persistentes de stock y un nuevo ciclo para la misma fecha tras recuperación del riesgo siguen pendientes. Caja abierta es un estado informativo. RLS, deduplicación concurrente, stock cero/vencido, dos sedes/tenants y EXPLAIN necesitan validación en PostgreSQL. |
| C · INT-11/18 | RED en VM para rutas no canónicas servidas por el fallback y en DOM para un error tardío de IndexedDB que ocultaba la cola vigente. GREEN: shell solo para rutas SPA canónicas cuando falla la red, 403 real del fetch de prueba intacto, rutas de API/identidad y otras mutaciones fuera del handler. Una lectura descartada no sustituye la vista activa. Se observa el mismo UUID pendiente en IndexedDB sintético y cero escrituras HTTP. La copia del catálogo muestra fecha de preparación. | VM/DOM, no Service Worker real. Leases, protocolo v1/v2, posting y autoridades conservan su semántica. Integración POS, reconexión real, concurrencia y PWA E4 esperan Control MB02. |

**Validación local.** 68/68 .NET focalizadas (incluye 3 HTTPS loopback tras habilitar los sockets de prueba), 8/8 arquitectura y 9/9 preflight del arnés. El intento inicial del HTTP local tuvo 3 fallos de sandbox por conexión a loopback, superados con el mismo binario. Build .NET de unitarias e integración E2E, formato whitespace focalizado, ESLint focalizado, sintaxis YAML y diff comprobados. Vitest 138 casos focalizados PASS entre ejecuciones (POS/rutas, avisos/auditoría/inicio, offline/PWA y arquitectura frontend). El pase combinado inicial tuvo 136/137 y el caso nuevo de carrito se revalidó tras esperar el buscador habilitado. La selección final de POS fue 2/2 y avisos 12/12. Las pruebas fuera de cada filtro no se ejecutaron de nuevo. Build Vite y TypeScript PASS en legacy y direct, con artefactos separados en obj.

**Control MB02 pendiente.** El operador publica este candidato y usa un solo B-02 (push por el workflow modificado o dispatch si el push no lo registró), con ambos modos, y un dispatch de Backend validation - PostgreSQL 18 para el mismo SHA. Ejercitar recuperación y reversión de caja/stock/reportes/comisiones, los upgrades 34→37, 40→41, 43→44 y 44→45 y verificar cero fallos/omisiones. Acreditar aparte los modos pricing, opening y access siguiendo [el runner aislado](../../../backend/tests/MediPOS.E2E/README.md), con SHA/build/modo y sus marcadores PASS. No habilitar flags por un PASS legacy/direct.

**Control MB03 pendiente.** A/B requieren PostgreSQL real con aislamiento/roles, concurrencia del job y plan/consultas de riesgo. D requiere navegador con el nuevo selector, retención, F5 y conciliación hasta final del piloto directo. C requiere aprobar primero MB02, completar el flujo dependiente y acreditar PWA con Service Worker real, red intermitente, scope, replay y cola. El B-02 actual bloquea Service Workers. Sin Docker local, todo E4/PG nuevo queda NOT_RUN. Estado MB03_PARCIAL_CON_BLOQUEOS. Producción NO-GO.

<a id="run-41"></a>
## RUN-41 · MB03 A independiente

HEAD local `90f9cb9f7bb062a1aa67740639347a2c9064a22c`, descendiente de `0520305`. RUN-40 sigue siendo la última evidencia disponible de MB02. Backend validation, B-02 legacy/direct y pricing/opening/access de MB02 permanecen pendientes de acreditar sobre un mismo SHA. B y C de MB03 siguen bloqueados en el control de entrada.

- **UC-REP-03.** Las reglas traen el nombre en la proyección paginada del mismo tenant, incluidas las revisiones inactivas. La prueba DOM con dos productos observó una solicitud de reglas y cero solicitudes de detalle de producto. El cliente conserva el fallback ante el contrato legacy.
- **UC-REP-06 y 09.** El ranking opcional de comisión agrega el neto positivo del filtro completo, agrupa por vendedor y limita a veinte después de ordenar. Conserva el periodo de origen y excluye del ranking los importes totalmente compensados, con el detalle histórico intacto. El rango, compensación y filtros se reutilizan en el mismo snapshot. Ventas por vendedor conserva su dimensión y orden existentes. El proveedor de EF tradujo el ranking a GROUP BY/HAVING/LIMIT sin paginar las entradas. El ranking añade un SELECT cuando se solicita. El lector legacy conserva sus dos SELECT de datos. El conteo y plan de ejecución en PostgreSQL quedan por medir.
- **UC-REP-07–14.** Inicio distingue ventas del día Lima de caja, mínimos y vencimientos actuales, con fecha de actualización. Reportes consulta automáticamente tras 250 ms con filtros válidos, cancela lecturas anteriores y regresa a la primera página. Los selectores adicionales consultan al abrirse. Exportar conserva la acción explícita, los filtros completos y la autorización existente. RED DOM 3/3 confirmó las carencias iniciales. El cambio de consulta se caracterizó con respuesta tardía y ausencia de POST.
- **PASS local.** 203/203 .NET focalizadas, con host HTTPS loopback de identidades y persistencia sintéticas cuando aplica. 8/8 arquitectura y 44/44 Vitest con dobles de transporte. Compilaciones .NET y React, ESLint y formato .NET focalizados, y git diff --check. Matriz de 156 UC, 10 referencias nuevas a este RUN y veredictos históricos intactos.
- **NOT_RUN.** PostgreSQL/RLS, EXPLAIN ANALYZE y E4 sin Docker. Quedó preparada una aserción PostgreSQL de ranking estable entre páginas, consistente con la reversión fuera del periodo. Conciliar también ventas con precios por presentación cuando su gate MB02 lo autorice. La caja solo distingue abierta/cerrada en el contrato actual. El cierre pendiente de conciliación queda en su flujo original.

**Control.** Obtener CI de MB02 del mismo SHA antes de continuar B. C requiere además aprobar precios y checkout directos según el paquete. Git de solo lectura. Producción NO-GO.

<a id="run-40"></a>
## RUN-40 · Control local MB02 A–C

Base `052030547f445404a05cbc81acf51db0cfc533d6` más cambios locales. B-02 46228596666 pertenece a `2655004`. Acredita legacy P0–P5 y recepción directa. Checkout quedó en START. Su aserción fallida sigue indeterminada. El selector de presentaciones del piloto se acotó por nombre accesible y se añadieron fases saneadas sin reducir aserciones.

- **A/B.** El entero de revisión v2 canónico con exponente provocaba dos rechazos locales antes de revisar precio. El lector acepta solo valores enteros exactos dentro del rango. Conserva JSON/hash e interpretación v1. El detalle usa la revisión y las unidades de una sola lectura. La cola procesa v1 y v2 por separado para que la suspensión del segundo no bloquee el primero. Se prepararon los casos reales de delta, checkout obsoleto 409, precio independiente, factor fraccionario, stock, v2/replay y anulación.
- **C.** RED de visualización a dos decimales y GREEN a cuatro en el documento manual y Excel. Ambas pruebas DOM exigen el mismo importe/JSON, ninguna escritura antes de confirmar y un solo POST. Las dos pruebas HTTPS con correo verificado fallaron primero porque el doble de usuario dejaba activo el lector del primer Owner. El doble acotado de consulta permite aislar ese límite. El lote final acredita callback, CSRF, revisión Gmail y sesiones de Owner/allowlist con proveedor sintético. La prueba de apertura PostgreSQL obliga a verificar rollback entre SaveChanges y commit externo.
- **PASS local.** Compilar solución y arnés, 201/201 .NET focalizadas, 8/8 arquitectura, 9/9 preflight del arnés, 49/49 Vitest focalizadas y 2/2 DOM de checkout directo del circuito A. Los lotes finales tienen cero fallos u omitidas. Windows con SDK 10.0.401 y Node 24.18.1. Builds React legacy/direct, ESLint y formato .NET focalizados, YAML con allowlist acotada, sintaxis Bash del runbook y diff check pasaron. Las pruebas DOM usan dobles de transporte. El arnés preflight no conecta al motor.
- **EF offline PASS.** Modelo sin cambios pendientes. 44→45 SHA-256 `6351f5107fea637f1d5bb6709df045a777820e91d74bae39afeaf41a44ca9d6d`. 45→44 `76af842423ec7de5c5d734a3936755a74b9df861ed9554fcacf899806d3d03b4`. Up cambia la restricción y la proyección. Down rechaza eliminar el soporte si existe v2 en el inbox o en los deltas. Regresión preparada de conservación de deltas y de evento v1.
- **NOT_RUN.** No hay Docker local. Pendientes 34→37 y 40→41, reversión de comisión, 43→44 y 44→45, concurrencia y rollback comercial bajo runtime, Gmail/RLS y E4 legacy/direct/pricing/opening/access sobre el SHA final. La prueba `pricing` ejerce el envío v2 por HTTP en el navegador aislado. El modo desconectado con service worker sigue requiriendo verificación PWA propia. El modo `access` usa el callback firmado en memoria, sin Google externo. Sin nueva evidencia E3/E4 para los UC.

**Control MB02.** Publicar un solo SHA. Revisar B-02 automático legacy/direct y despachar una vez backend-validation sobre ese SHA. Ejecutar `pricing opening access` en el runner aislado. Flags desactivados hasta GO. Producción NO-GO. [Operación del arnés](../../../backend/tests/MediPOS.E2E/README.md)

<a id="run-34"></a>
## RUN-34 · Control B de MB01

SHA `a435500cc5f0c0c5911010335317b9a4da891237`, intento 1. Backend validation aprobó 2709 unitarias, 8 de arquitectura, 908 PostgreSQL 18.7 y 654 frontend, con cero fallos u omitidas. B-02 aprobó P0–P5. En CAT-21 el GET y el primer PUT de unidades devolvieron 200. El PUT obsoleto, con el CSRF original, devolvió 409. La relectura mantuvo versión, filas y conteos de auditoría y efectos. RUN-34 revalida F-009, F-010 y las regresiones de Compras ejercitadas en ese SHA. Los endpoints directos corresponden a candidatos posteriores. [Backend validation](https://github.com/saintdeyb321/MediPOS/actions/runs/46155460035) · [B-02](https://github.com/saintdeyb321/MediPOS/actions/runs/46155266263)

<a id="run-35"></a>
## RUN-35 · MB02 B3–B4 sobre 0850958

COM-08–11 y los UC de caja/POS relacionados conservan sus veredictos RFA. Vitest focal final obtuvo 91/91 con un worker. RED de recuperación al remontar antes del cambio y GREEN posterior. Incluye flag activo, recepción con revisión 17, número exacto de POST, 404 que conserva la intención y dos remitentes coordinados. El primer lote concurrente registró tres esperas fallidas de POS, una espera de Compras y un fallo de precisión offline. El redondeo legacy para snapshots fraccionarios se restauró. Una segunda ejecución en paralelo con compilación y formato registró tres esperas fallidas de POS. La ejecución aislada final pasó con los mismos límites y aserciones. .NET focal 192/192, build de la solución y del fixture final, formato del fixture, lint, ambos builds frontend y git diff --check PASS. En Vitest se ejercitó el flag activo en las pruebas nuevas y el flujo legacy en las existentes. UI validada con dobles de transporte y HTTP local con el host de pruebas.

En PostgreSQL quedaron preparados el rechazo fuera de sede, inexistencia de constancia tras rechazo, competencia por stock y la reversión de la venta directa. La prueba contrasta lotes, movimientos originales, pagos mixtos, comisión, reporte neto, ticket, caja y auditoría. PG18/E4 **NOT_RUN** por ausencia de Docker. La lectura local de código confirma que la constancia y los efectos comerciales comparten el commit exterior. Recepción toma licencia y productos ordenados. Checkout toma caja, productos ordenados, venta y lotes. Los resultados de contención y revocación requieren ejecución aislada. B-02 P0–P5 histórico cubre caminos existentes. La aceptación real del candidato requiere también un frontend compilado con `VITE_MB02_DIRECT_POSTING=true` en un destino aislado.

<a id="run-36"></a>
## RUN-36 · Apertura de inventario y B-02 en dos builds

Base `9d5742df5837c8a8f3ba19062f64a4f3fabaf4da`. Apertura Owner por referencia documental de sede y clave de intención. La plantilla acepta códigos, cantidades y costos en texto, lote y fecha. La previsualización valida el archivo completo y la confirmación registra todas las filas, lotes, movimientos, auditoría y constancia en un commit. La migración 41 agrega tablas FORCE RLS y claves de procedencia para ambos orígenes. Conserva el formato de las filas de movimientos históricos. El downgrade rechaza aperturas persistidas. Los GRANT previstos sobre las dos tablas son SELECT e INSERT.

B-02 prepara dos jobs con SHA, hash de build y modo en la salida saneada. Legacy conserva P0–P5. Directo compara filas y movimientos tras recepción y cobro con acuse perdido, conserva el carrito al navegar, lo descarta tras recargar sin enviar y verifica la reversión. El fixture PostgreSQL incluye apertura, traslado con origen original y checkout concurrente en dos cajas. PostgreSQL y E4 **NOT_RUN** local por falta de Docker. [Operación B-02](../../../backend/tests/MediPOS.E2E/README.md)

**Gate local:** 136/136 pruebas .NET focalizadas, 1/1 contrato HTTP local, 9/9 preflight del arnés y 28/28 Vitest. Build solución, arnés y frontend en ambos modos, formato C# focalizado, lint, YAML y diff PASS. El primer ensayo del XLSX rechazó el propio archivo por el nombre fijo de hoja en el validador compartido. GREEN después de parametrizar el nombre esperado por cada plantilla y conservar los límites del analizador.

EF offline sin cambios pendientes. Scripts 40→41 y 41→40 generados bajo `backend/obj/`. Up SHA-256 `82852619d29751d6746dc803639159f0f52b3c24e7670d20ec5ff39b2f649857`. Down SHA-256 `12125a3d2d574ffc1232ddfba64fe1904bc6355ef5ac6f862558205ac33cb717`. Up emite solo DDL y la fila de historial EF. Down aborta si existe una apertura.

<a id="run-37"></a>
## RUN-39 · Fundamentos MB02, segunda reanudación

- Base `1f63e74e3848f9e2c05f9b70efaa33b342f3a2ad` más el candidato local. Build backend/frontend, 245 .NET focalizadas y 8 arquitectura PASS, sin fallos ni omitidas en esos lotes. Incluye un replay offline v1 que conserva precio base, importe, pago y resultado con un precio por presentación configurado. HTTPS de autenticación usa proveedor sintético y loopback. GitHub CI y Chrome real no se ejecutaron desde la sesión.
- Vitest acceso, personal y offline, 107 PASS y 2 tiempos agotados en pruebas existentes de Personal durante compilaciones concurrentes. Reejecutadas aisladamente, ambas PASS. El lote final de Personal pasó 27/27 sin modificar las pruebas tardías. Lint y formato focalizados, YAML, diff, EF sin cambios de modelo pendientes y generación 41→44 offline aprobados.
- Se agregaron casos PostgreSQL para reclamo concurrente, identidad/correo/tenant equivocados, revocación y expiración en commit con rollback. También se preparó 43→44 con ventas legacy. Las pruebas PostgreSQL y E4 siguen NOT_RUN porque Docker no está disponible. Las funciones nuevas de acceso requieren aceptación aislada antes de habilitar sus flags.

## RUN-38 · Fundamentos MB02, validación local

- Base `1f63e74e3848f9e2c05f9b70efaa33b342f3a2ad` más cambios locales. Backend y frontend compilaron. 238 pruebas .NET focalizadas, 44 de autenticación y 8 de arquitectura PASS. El host HTTPS de autenticación usa identidad y persistencia sintéticas, con origen exacto, CSRF y pérdida de elegibilidad comprobados. El primer intento dentro del sandbox no pudo conectar a loopback. La repetición autorizada verificó las aserciones.
- Vitest focalizado, 107/107 PASS en 13 archivos de acceso, empleados, offline y proveedores. ESLint focalizado, formato .NET focalizado, YAML, EF offline y git diff --check PASS. EF generó 41→42 sin conexión y confirmó equivalencia del snapshot con el modelo. La prueba de plan offline preserva el prefijo 34→37.
- La resolución de dominio prueba factor 10.125, precio minorista y mayorista independientes, ausencia explícita de mayorista, fallback y escala exacta. Las ventas persistidas y el offline v1 siguen con snapshot de precio base. PG y E4 del candidato NOT_RUN, Docker ausente. El caso de elegibilidad Owner queda preparado para el rol runtime junto a los upgrades y el turno nocturno. No se promueven niveles RFA por estas comprobaciones locales.

## RUN-37 · CI comercial sobre 1f63e74

CI 46221714296, job PostgreSQL/backend 141217672019. 2714/2714 unitarias, 8/8 arquitectura, 910/912 PostgreSQL 18.7 y 663/663 frontend, cero omitidas. El reporte saneado confirma `42703` desde ConfirmPurchase en la preparación histórica y la aserción de reversión en la línea 515. B-02 46155266263 corresponde a `a435500`. E4 para este candidato queda NOT_RUN. [CI](https://github.com/saintdeyb321/MediPOS/actions/runs/46221714296)

<a id="run-33"></a>
## RUN-33 · MB01 v1.1 · candidato local

Sobre `caa21a581ed61de34ddbba733dbced382fc5725b`. Control A conserva B-02 pendiente. Sin migraciones nuevas.

| Frente | Candidato y límite |
|---|---|
| F-009 · CAT-14 | Los helpers reutilizan el token emitido para el mismo contexto y las mismas cookies de sesión y antiforgery. P0 compara dos GET reales y una reutilización en dos contextos. P5 distingue reutilización de estado HTTP y conserva el 409, código y snapshots postconflicto. |
| B1 · ACC-08/09/11/14–16 | La política de ticket solo permite actualizar a `accepted_pending_approval` y el trigger exige una membresía activa para aprobar. El alta directa requiere contrato versionado y una transacción de reclamo, licencia, sedes, horario, membresía y auditoría, más RLS de reclamo separada de las invitaciones antiguas. Las sesiones globales carecen de ámbito de rol y actividad humana comprobada. Sigue vigente la expiración existente y el fin exclusivo del turno por operación. |
| B1 · PLA-10/14 | Alta y renovación por periodo de calendario, con cambios aditivos y compatibilidad de fechas explícitas. RED HTTP de renovación: 400 ante el nuevo payload. La renovación por periodo exige la expiración observada; una solicitud obsoleta devuelve conflicto. |
| B2 · CAT-04/06/13/14/21 | Owner dispone de un directorio de categorías con acceso a Mis productos filtrados. POS y offline siguen usando el precio base y factor exacto. Activar precios por presentación exige coordinar los contratos de POS y offline con el almacenamiento, preservando snapshots. CAT-21 conserva la revisión de la intención almacenada. |

**Comprobaciones locales:** Restore bloqueado, build backend y E2E, build/lint frontend y YAML PASS. .NET focal 239 + 129 PASS y arquitectura 8 PASS. Vitest 73/73 catálogo/plataforma con un worker y 70/70 personal/carrito/offline. La primera ejecución concurrente de catálogo/plataforma falló en siete esperas/consultas DOM; la ejecución serial pasó con las mismas aserciones. Formato foco: solución PASS; formato final E2E PASS. `git diff --check` PASS y 156 UC/anclas reconciliados. PG18/E4 **NOT_RUN** por ausencia de Docker. Evidencia del corte anterior en [RUN-32](#run-32).

<a id="run-32"></a>
## RUN-32 · Control A con B-02 pendiente

Ambas ejecuciones son del SHA `caa21a581ed61de34ddbba733dbced382fc5725b`, intento 1. [Backend validation 46114780469](https://github.com/saintdeyb321/MediPOS/actions/runs/46114780469): job backend 140886035472 y frontend 140886035271, 2701/2701 unitarias, 8/8 arquitectura, 907/907 PostgreSQL 18.7 y 652/652 frontend. Cero fallos u omitidas, 4268 aprobadas. Restore, build, auditoría, formato y lint PASS. F-010 y Compras COM-11 revalidados en esa base.

[B-02 46114622881](https://github.com/saintdeyb321/MediPOS/actions/runs/46114622881) FAIL. Job 140885546212, build `ccfa07ff17ca7a4ea4de7d3739027d6c8ca025eab806c92fddd0d0f63ed79cca`, PostgreSQL 18.7, runtime `medipos_test_runtime` y HTTPS aislado. P0–P4 y P5 SEED/SEARCH/CREATE PASS. GET y primer PUT de unidades 200, versión cambiada, una auditoría y recuentos operativos iguales. `UNITS_STALE_CSRF HTTP 429` antes del segundo PUT. La cuota concreta y el conflicto de versión siguen sin comprobarse. P5 restante NOT_RUN. La relectura INCONCLUSIVE conserva el diagnóstico del primer fallo.


<a id="run-31"></a>
## RUN-31 · MB01 entrega A

Baseline `3e6c521f84a1d55c8beeb8cf51622e0bad30356e`. El CI complementario del corte `f9ea19e` repitió las seis fallas unitarias y las 17 PostgreSQL de RUN-30: 2694/2700 unitarias, 8/8 arquitectura, 890/907 PostgreSQL 18.7, cero omitidas. Frontend 651/652, con la prueba de confirmación de Compras bajo revisión obsoleta. El 652/652 del primer intento sigue registrado. [CI 46071496143](https://github.com/saintdeyb321/MediPOS/actions/runs/46071496143)

- **F-010 · CAJ-19 y casos transversales.** RED al construir el proveedor validado sin identidad: `GetClosedCashSessionsHandler` dependía de `ResolveAccessContextHandler`, exclusivo del bloque autenticado. La prueba nueva verifica la composición base (reader disponible), la autenticada (handler en scope) y la denegación anónima antes de persistencia. Se movió únicamente ese registro.
- **COM-11.** RED local de la aserción temporal al esperar a que finalice la relectura del 409. La prueba ahora retiene la relectura por promesa y comprueba revisión original, 409, botón bloqueado mientras se reconsulta y revisión actualizada al finalizar. El borrador y los lotes del doble quedan intactos con un solo POST. La aserción PostgreSQL de cero lotes y movimientos permanece en `RecoverableOperationPostgreSqlTests.cs` (RUN-13).
- **F-009 · CAT-13/14.** No hay reproducción local del fallo real. El segundo PUT conserva exactamente el payload obsoleto y las aserciones 409/código y de persistencia. B-02 distingue el status de obtención CSRF y el paso de envío hasta recibir status. Si falla dentro de la llamada sin status, la recepción por el servidor seguirá sin acreditar. No se toca el producto ni se afirma un 429. Las variantes de historial previo y etapas P5 posteriores siguen pendientes.

**Validación local.** Con .NET SDK 10.0.401: build de solución PASS, 130/130 unitarias focalizadas y 8/8 arquitectura PASS, cero fallos u omitidas. Con Node 24.18.1: build, lint y 38/38 pruebas de Compras PASS, cero fallos u omitidas. El formato de solución pasó para los archivos .NET modificados. Formato y compilación del arnés PASS tras ajustes mecánicos en sus dos archivos tocados. YAML PASS y AWK aceptó 11/11 entradas válidas y rechazó 6/6 inválidas. `git diff --check` PASS. La matriz conserva 156/156 IDs y sus niveles/veredictos. PostgreSQL y B-02 P0–P5 **NOT_RUN** local por ausencia de Docker. Los niveles y veredictos acumulados de los UC se conservan.


<a id="run-30"></a>
## RUN-30 · Cierre de la ronda integral

**RFA5A_CIERRE_CON_BLOQUEOS**. Evidencia saneada suministrada por el operador para `f9ea19ebd09e46c1e141000049796fe3ab429448`, rama `ci/postgres-diagnostics-8bc6b4c`, intento 1 en ambos CI. Los resultados corresponden a ese código. Esta revisión documental no ejecutó pruebas.

| Ejecución | Identidad y entorno | Resultado |
|---|---|---|
| [B-02 46070129846](https://github.com/saintdeyb321/MediPOS/actions/runs/46070129846) | Job 140744804457, 21:24:43–21:28:31 UTC, 228 s. Build `ccfa07ff17ca7a4ea4de7d3739027d6c8ca025eab806c92fddd0d0f63ed79cca`. Chromium, HTTPS aislado, PostgreSQL 18.7 (180007), `medipos_test_runtime`. | Checkout, herramientas y builds React/E2E PASS. Piloto exit 1, workflow FAIL. |
| [Backend validation 46071442479](https://github.com/saintdeyb321/MediPOS/actions/runs/46071442479) | 21:36:49–21:51:50 UTC, 901 s. Job frontend 140749067007 PASS, job backend 140749067322 FAIL. PostgreSQL 18.7. Sin artefactos publicados. | Restore, build, diagnósticos, NuGet Audit, arquitectura, formato y preparación de contenedores PASS. Gate NOT_APPROVED. |

| Suite | Ejecutadas | PASS | FAIL | SKIP |
|---|---:|---:|---:|---:|
| Frontend (build y lint PASS) | 652 | 652 | 0 | 0 |
| Unitarias .NET | 2700 | 2694 | 6 | 0 |
| Arquitectura | 8 | 8 | 0 | 0 |
| Integración PostgreSQL | 907 | 890 | 17 | 0 |

**FRONTEND_GATE_PASSED** en este SHA. El 645/646 anterior conserva su causa indeterminada.

| Piloto | Aserción alcanzada | Frontera pendiente |
|---|---|---|
| P0–P4 PASS | Aislamiento del piloto, contrato de caja abierta, Sencillo, historial/recuperación de cierre y cobro/ticket/anulación. Se mantienen los alcances de [RUN-17](#run-17). | Roles, concurrencia y recuperación fuera de las variantes ejecutadas. El incidente DEV sigue sin atribución. |
| P5 SEED/SEARCH/CREATE PASS | Filtros del catálogo. CAT-09/21 tras RFA4B: un clic deliberado, un POST interceptado, 201 con ID válido, aborto del acuse, guarda y conciliación del original tras reentrada. De cero a un producto y una auditoría del Owner, cero lotes y movimientos. E4 en ese recorrido. | CAT-10, pérdida completa del almacenamiento y negativa con otra ficha tienen evidencia distinta. |
| EDIT hasta el primer PUT de unidades | Por orden del arnés, edición de datos, rechazo 409 de su revisión obsoleta y PUT de precios alcanzados. CAT-13 GET 200 con versión contrastada. CAT-14 PUT 200 con versión nueva, dos unidades activas (base 1 y caja 10.125), una auditoría nueva del Owner. Lotes, movimientos y líneas de venta/compra/transferencia conservan sus recuentos. E3, HTTP y relectura DB del mismo tenant. | Precio persistido final sin relectura. El producto empezó sin unidades. La comprobación condicional de identidades previas no ejercitó filas preexistentes. Igual número de filas no certifica su contenido histórico ni el editor del navegador. |
| EDIT FAIL UNITS_STALE | La lectura tras excepción informó VERSION CHANGED, ROWS MANY, AUDIT 1 y EFFECTS SAME respecto del inicio. No se publicó estado HTTP STALE. | La frontera incluye CSRF, envío y evaluación del estado. Recepción del segundo PUT, 409/código y comparación posterior al conflicto sin verificar. INCONCLUSIVE conserva el error original. |
| Resto de P5 | P5 global FAIL. | LEGACY_UNITS, STATUS, ASSOCIATION, IMPORT y PERSISTENCE final NOT_RUN en este intento. |

**Contrastes PostgreSQL** (PASS/total). Aislamiento RLS 19/19, RuntimeRoleHardening 10/10 y SecurityHardening 7/7. Caja: cierre 43/43, sesión 9/9. Sencillo: concurrencia 8/8, aislamiento 11/11, persistencia 9/9 y recuperación 3/3. ProductUnitIntegration 10/10. Compras: workflow 7/7 y aislamiento 20/20. RecoverableOperation 16/16. Confirmación POS: concurrencia 8/8, aislamiento 11/11 y persistencia 17/17. Anulación: persistencia 12/12 y concurrencia 3/3. RecoveryPostgreSql 20/20. B8.6.3.1 8/8, B8.6.3.2 7/7 y B8.6.4 8/8. Cada cifra acredita su suite y frontera de prueba. El contrato HTTP de conflicto, la limpieza de conexión en anulación y el ensayo operativo de restauración se evalúan por separado.

**Diagnósticos fallidos.** Seis casos unitarios en cuatro métodos (incluye parametrización) y 17 casos PostgreSQL. Los identificadores apuntan a estas fronteras de composición. En todos se publicó `UNCLASSIFIED_TEST_FAILURE / System.InvalidOperationException`.

| Suite y frontera | Métodos identificados en el informe |
|---|---|
| ExpirationSchedulerTests (18, 26) | DailySchedulerRequiresExplicitEnablement, StartupRunsInBackgroundAndStoppingCancelsActiveScanWithoutOverlap |
| SecurityCompositionTests (25; Program.cs:43) | ActualApiPublishesOnlyHealthReadinessAndDevelopmentOpenApi |
| ElectronicDeliveryContractTests (181) | NormalDiHasNoSimulatedProviderOrHostedDeliveryAndRequiresTechnicalIdentity |
| TenancyLicensingTests 8/12 (277) | StoreRejectsMismatchedTenantAndLicenseWithoutChanges, ConcurrentRenewalCannotOverwriteExpirationOrAppendPartialHistory, CreationPersistsTenantLicenseHistoryAndStableCodes, MutationSlicesPersistStateHistoryAndPurgeGate |
| BranchesPersistenceTests 1/11 (253) | CompositeForeignKeyRejectsLegalEntityFromAnotherTenant, SuspendedOrExpiredLicenseRejectsBranchCreation, PartialUniqueIndexRejectsTwoMainHubsForSameTenant, LegalEntityAndBranchPersistTenantBoundaryAndUtcDates, MovingHubPreservesOneHubPerTenantAndRejectsForeignTarget, ForeignKeysRejectLegalEntityAndBranchWithoutTenant, UncommittedProvisioningRollsBackAndReleasesLicenseLock, ConcurrentCreationsSerializeAndCannotExceedLicenseLimit, LicensedLimitRejectsCreationAfterLastAvailableSlot |
| SaleVoidIsolationTests 10/11 (128) | ReusedPhysicalConnectionClearsReversalsBeforeUnscopedAndNextTenantReads |
| RuntimeReadinessPostgreSqlTests 0/2 (49) | RuntimeReadinessUsesRestrictedRoleAndDoesNotMutateTenantData, PrivilegedCredentialIsRejectedBeforeReadinessQuery |

Las líneas remiten a construcción del proveedor con validación de registros/ámbitos o al build del host. Dependencia y causa sin identificar. Ningún resultado demuestra por sí solo una fuga entre tenants o un error de saldo. [F-010 y sus límites](FINDINGS.md#f-010) · [Requisitos de release](ROADMAP.md#release).

<a id="run-29"></a>
## RUN-29 · Preparación de la validación integral RFA5A

**RFA5A_CANDIDATO_VALIDACION** sobre el baseline `70a084d4493d2be2cfcc10e79dfd22133a22cf84`. RFA4B aprobada en su alcance. RFA4A cierra su encargo prioritario con pendientes. [RUN-27](#run-27) y [RUN-28](#run-28) conservan sus SHA y alcances históricos.

Para F-009, el arnés distingue GET, versión recibida, primer PUT, 409 y código del conflicto, además de las aserciones de persistencia. Cada snapshot utiliza un contexto runtime nuevo del tenant y una transacción de lectura consistente. El primero compara la versión HTTP con la de PostgreSQL. Tras el PUT se comprueban versión nueva, identidades y factores exactos, y una auditoría adicional del Owner. Tras el 409 se cotejan versión, unidades y auditoría contra el snapshot del PUT. Lotes, movimientos y recuentos de líneas históricas del producto se contrastan en los tres snapshots. La comprobación de referencias históricas preexistentes sigue a cargo de la integración PostgreSQL.

El resumen solo publica etiquetas y categorías enumeradas, conteos acotados y comparaciones. Una lectura tras excepción se publica como INCONCLUSIVE y conserva el fallo primario. AWK real admitió 187/187 entradas sintéticas válidas y omitió 8/8 inválidas. YAML válido y diferencia limitada a cuatro reglas del filtro.

**Validación local.** `dotnet restore tests/MediPOS.E2E/MediPOS.E2E.csproj --locked-mode` PASS tras ejecutar fuera del sandbox. El intento dentro del sandbox terminó con código 1 tras anunciar el inicio de restore. `dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore -p:BaseOutputPath=obj/b02-bin/ -m:1 --disable-build-servers` PASS con cero errores y advertencias. `git diff --check` PASS. El gate frontend integral corresponde al CI coordinado.

**NOT_RUN local** para B-02 y PostgreSQL real por ausencia de Docker. La causa de EDIT/UNITS en RUN-27 sigue indeterminada. El arnés conserva P0–P5, el primer fallo y los gates. Se reserva RUN-30 para los dos resultados reales sobre el mismo SHA publicado. [Gates y acciones del operador](ROADMAP.md#gates-rfa5a)

<a id="run-28"></a>
## RUN-28 · Candidato de cierre RFA4B

Baseline `f5dbea241e8e73d9b2e4cf9356c5db412b096bf2`. Aplicados los principios ub-mode fijados en RUN-20. El CI de [RUN-27](#run-27) corresponde al código publicado antes de esta simplificación.

| Decisión | Evidencia y alcance |
|---|---|
| **SIMPLIFY · CAT-09/10/21** | RED local en alta y edición. El DOM tenía dos paneles montados cuando un modal estaba abierto. `ProductsPage.tsx` monta uno en página, alta o edición según la superficie activa y conserva revisión, código, errores y solicitudes en sus propietarios existentes. Los formularios y las primitivas de foco y cierre conservan su ciclo. En GREEN, volver al directorio y reabrir conserva el borrador, el marcador y el estado de revisión. Las pruebas conservan un solo POST de alta, el bloqueo por ficha ajena, código erróneo y GET 503, y la posibilidad de conciliar el original sin reenviar. Se cubren además alta deliberada, revisión de medicamento y asociación global en DOM. |
| **KEEP · POS** | `matchesSaved` compara cantidad de líneas, producto, presentación, tipo de precio y cantidad exacta con lo persistido. El borrador limpio no marca dirty y vaciar todas las líneas sí lo marca. Ante save incierto, la versión y el ID identifican el borrador y la fase impide otro guardado hasta consultarlo. Se reutiliza la evidencia previa de RUN-16/17 y las aserciones existentes de fallo de lectura y recuperación por GET. No se reejecutó POS al conservar el código. |
| **DEFER** | F-004 requiere decisión sobre un directorio reciente. F-005 requiere medición representativa y presupuesto antes de optimizar. El saldo informativo de Sencillo y las demás ampliaciones comerciales quedan como propuestas. |

Las pruebas de RUN-28 usan DOM y dobles HTTP. B-02, navegador real y PostgreSQL del candidato quedan **NOT_RUN**. Los [gates RFA5A](ROADMAP.md#gates-rfa5a) concentran UNITS, P5 completo, suites integrales y escenarios críticos. RFA5B conserva E5 y la decisión de producción.

**Comprobaciones locales.** Vitest en `ProductsPage.test.tsx`. RED 2 FAIL esperados por panel duplicado y 16 casos fuera del filtro. GREEN 5 PASS y 13 fuera del filtro. Tras ajustar los localizadores de prueba a los tipos de Testing Library, las dos regresiones modificadas volvieron a pasar (2 PASS, 16 fuera del filtro). ESLint sobre página y prueba PASS. `npm.cmd run build -- --outDir node_modules/.cache/rfa4b-build` PASS con aviso de tamaño del bundle. `git diff --check` PASS.

<a id="run-27"></a>
## RUN-27 · Alta y recuperación acreditadas, P5 falla en UNITS

[CI B-02 46061727689](https://github.com/saintdeyb321/MediPOS/actions/runs/46061727689), intento 1, job 140717347226, 27/11/2026 20:09:58–20:13:26 UTC (208 s). SHA `f5dbea241e8e73d9b2e4cf9356c5db412b096bf2`, build `bf5bf4ff882cc0d02ef6fb973652d5d88f30b86b55e4738dbbad6770f7c4e30d` idéntico al de RUN-25. PostgreSQL 18.7 (180007), runtime `medipos_test_runtime`. Preparación PASS, workflow FAIL, salida 1.

| Frontera | Evidencia y límite |
|---|---|
| P0–P4 y P5 SEED/SEARCH | PASS en los recorridos ejecutados. |
| P5 CREATE · CAT-09/21 | PASS en navegador, API y PostgreSQL. Revisión con cero POST e intención, un POST explícito con 201, aborto, guarda, reentrada, GET del original con ID y código correctos, revisión y desbloqueo, marcador eliminado y un POST total. Lectura independiente confirma una fila, una auditoría del Owner y cero lotes y movimientos. F-008 acreditado en alta local. La negativa de ficha ajena de F-007 conserva E2. El PASS de CREATE no identifica la aserción de conciliación que falló en RUN-25 ni prueba recuperación tras pérdida de storage. |
| P5 EDIT · CAT-13/14 | FAIL en UNITS. Según el orden del arnés, antes superó corrección de datos, rechazo 409 de revisión obsoleta y PUT de precios. UNITS abarca GET de configuración, lectura de versión, PUT de base 1 y presentación 10.125, y reenvío de versión obsoleta con 409 esperado. La aserción, el status y la causa exactos quedan por determinar. Persistencia final de precios y efectos de unidades quedan pendientes de RFA5A. |
| Resto P5 | LEGACY_UNITS, STATUS, ASSOCIATION, IMPORT y PERSISTENCE final NOT_RUN. CAT-10 sigue pendiente en B-02. |

RFA4A **CIERRE_CON_PENDIENTES** del encargo prioritario F-008/CAT-21. P5 completo sigue FAIL. CAT-09/21 conservan E4 y el veredicto global BLOCKED por variantes pendientes, incluida la dependencia de sesión de pestaña.

<a id="run-26"></a>
## RUN-26 · Candidato de conciliación CAT-21

**RFA4A_CONCILIACION_CANDIDATA** sobre `55de01125954154f0a67ad61ff5ca812e760f14b`. El GET de la ficha y el GET de Consultar usan la misma ruta. La ficha actualiza su consulta de TanStack Query. Solo la consulta explícita actualiza `observed` y habilita la revisión del resultado. La API y el cliente comparten la forma `{ product, units, revision }`. La guarda exige la intención original, el código observado y la revisión explícita.

El escenario focalizado separa una lectura de ficha en vuelo de una consulta explícita con 503. Mantiene el bloqueo y el código original hasta consultar y verificar correctamente la ficha. Comprueba además la ficha ajena, el código erróneo, el checkbox, la limpieza de URL y storage y un POST total.

La caracterización DOM mostró varias copias del texto y de la etiqueta de revisión en los diálogos cerrados. Se acotó el arnés al texto visible y al campo accesible por rol. Esta ambigüedad del selector se comprobó localmente. La aserción exacta que falló en RUN-25 sigue sin identificar.

El arnés conserva el probe y las aserciones, con once etiquetas estáticas para distinguir clic de consulta, espera de GET, estado HTTP, ID/código, resultado visible, entrada, checkbox, confirmación, desbloqueo, storage y conteo. Espera el resultado de revisión visible antes de completar el formulario. El filtro publica solo esas etiquetas y el runner conserva la excepción original. La espera de respuesta de Playwright aún filtra método y URL. Una respuesta en vuelo puede coincidir con ese filtro y por eso se comprueba también el estado observado por la UI.

**Comprobaciones locales.** Vitest focalizado en `ProductsPage.test.tsx -t 'retains uncertain creation'`. El selector de texto sin acotar falló por tres coincidencias en DOM. Con alcance al panel activo, 1 PASS, 0 FAIL, 17 excluidas por filtro. ESLint del archivo de prueba, build frontend y build E2E PASS. El build frontend conservó el aviso de tamaño del bundle. YAML válido, AWK admitió 11/11 etiquetas previstas y rechazó 6/6 entradas inválidas. `git diff --check` PASS.

P0–P5 **NOT_RUN local** por ausencia de Docker. El operador publica una vez en la rama diagnóstica. El push activa B-02. Revisar el primer fallo saneado o el PASS completo de P5 para el nuevo SHA.

<a id="run-25"></a>
## RUN-25 · F-008 corregido en alta local y frontera CAT-21 pendiente

[CI B-02 46042456650](https://github.com/saintdeyb321/MediPOS/actions/runs/46042456650), job 140653339521, intento 1, 27/11/2026 17:31:04–17:34:29 UTC (205 s). SHA `55de01125954154f0a67ad61ff5ca812e760f14b`, build `bf5bf4ff882cc0d02ef6fb973652d5d88f30b86b55e4738dbbad6770f7c4e30d`. Chromium/API aislados, PostgreSQL 18.7 y runtime `medipos_test_runtime`. Preparación PASS, workflow FAIL, salida 1.

| Frontera | Evidencia |
|---|---|
| P0–P4 y P5 SEED/SEARCH | PASS en las fronteras de los pilotos ejecutados. |
| CAT-09 / F-008 | Cero POST e intención antes del clic Guardar. Un POST deliberado, 201 e ID válido, aborto completado y bloqueo comprobado. La lectura runtime confirma una fila del mismo ID, una auditoría Owner y cero lotes y movimientos. |
| CAT-21 | Se acredita guarda y reentrada con código original. El bloque RECONCILIATION falla antes de terminar la verificación. La aserción exacta y la causa siguen indeterminadas. |
| Gate P5 | FAIL. CAT-10, EDIT, IMPORT y PERSISTENCE final NOT_RUN. El frontend integral histórico 645/646, CAT-19, E5 y las variantes por rol siguen pendientes. |

<a id="run-24"></a>
## RUN-24 · Corrección candidata F-008

**RFA4A_CORRECCION_CANDIDATA** sobre `2248381ffcd808533f2f8204ff8aeece4ce028cd`. En `CreateProductForm`, Continuar cancela su acción por defecto antes de cambiar el paso. Conserva `type="button"` y una identidad DOM distinta de Guardar/Asociar, que siguen siendo controles submit nativos. La validación de los datos, revisión documental de medicamentos y recuperación de la intención se conservan.

| UC | Caso verificado |
|---|---|
| CAT-09 | RED en DOM previo al correctivo. El mismo elemento de Continuar cambia a submit durante el clic y la acción por defecto queda sin cancelar. GREEN local. Nodos distintos, clic cancelado, avance y retroceso sin escritura ni marcador, un POST deliberado, CSRF y decimal exacto. Medicamento mantiene Guardar inactivo hasta su revisión documental y después despacha un POST. |
| CAT-10 | Mismo RED/GREEN de identidad y cancelación en asociación global. Enter sobre Continuar permite revisar sin crear intención y Enter sobre Asociar despacha una sola escritura en DOM con transporte doble. P5 comprueba el POST real de ruta exacta, desde antes de abrir el formulario, cero en revisión, un 201 tras la confirmación con Enter y el vínculo y la restricción de editar la referencia. |
| CAT-21 | El doble de transporte pierde el acuse tras registrar el alta. La recarga conserva el bloqueo. Otra ficha no permite conciliar. La ficha original habilita el cierre con un solo POST total. P5 conserva el probe, la lectura independiente por código y las aserciones de reentrada y conciliación. |

**Límite del RED/GREEN.** Las pruebas DOM caracterizan la reutilización y cancelación del evento y usan dobles HTTP. [RUN-23](#run-23) acredita el alta prematura real. El orden nativo de activación en Chromium queda como explicación respaldada por esas dos observaciones, pendiente de confirmar el comportamiento corregido en el siguiente B-02.

**Comprobaciones locales.** `npm.cmd run test -- src/features/catalog/ProductsPage.test.tsx src/features/catalog/CatalogDirtyState.test.tsx` obtuvo 21 PASS, 0 FAIL, 0 SKIP en GREEN. El filtro `-t 'creates a local general product|associates a selected reference'` obtuvo 2 FAIL esperados en RED y 2 PASS finales, con 16 excluidos por filtro en cada ejecución. ESLint focalizado sobre formulario y prueba PASS. `npm.cmd run build -- --outDir node_modules/.cache/rfa4a-f008-build` PASS, con advertencia de tamaño de chunk. El primer build detectó un error de tipos en la prueba y se corrigió. `dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore -p:BaseOutputPath=obj/b02-bin/ -m:1 --disable-build-servers` desde `backend/` PASS con 0 errores y 0 advertencias.

**P0–P5 del candidato NOT_RUN local** por ausencia de Docker. El operador publica una vez en la rama diagnóstica. B-02 debe acreditar primero la frontera de F-008 y después las restantes etapas de P5. El gate integral frontend 645/646, E5 y producción NO-GO siguen independientes.

<a id="run-23"></a>
## RUN-23 · Alta prematura antes de Guardar

[CI B-02 46019645382](https://github.com/saintdeyb321/MediPOS/actions/runs/46019645382), job 140575642581, intento 1, push del 27/11/2026 14:51:17–14:54:33 UTC (196 s). SHA `2248381ffcd808533f2f8204ff8aeece4ce028cd`, build `e40191caae1b9b7295a27b34b2b3c9489d4a61cc1484178ae3d73c17d0985203`. Chromium/API en HTTPS aislado, PostgreSQL 18.7 (180007) y runtime `medipos_test_runtime`. Preparación PASS, workflow **FAIL**, salida 1.

| Frontera | Evidencia real |
|---|---|
| P0–P4 / P5 SEED y SEARCH | PASS en las fronteras ya descritas en RUN-21. |
| P5 CREATE / REVIEW · CAT-09 E4 histórico | Lectura previa con cero producto, auditoría, lotes y movimientos. Antes de `CLICK` se observó un POST y una intercepción, 201 upstream, ID válido y aborto completado. La lectura runtime posterior confirma una fila con ese ID, una auditoría de creación por el Owner y cero lotes y movimientos. El formulario había escrito antes del clic Guardar. La aserción individual de REVIEW queda sin identificar. |
| CAT-21 y CAT-10 | REENTRY y RECONCILIATION no alcanzadas. EDIT, ASSOCIATION, IMPORT y PERSISTENCE final se mantienen NOT_RUN. El resultado real acredita el defecto del alta local. La aceptación de su corrección y de la recuperación aún está pendiente. |

<a id="run-22"></a>
## RUN-22 · F-008 · candidato diagnóstico local

RFA3 aprobada documentalmente sobre `e1df3ec9e9fb1b346118a1b168450cf832862801`. [RUN-21](#run-21) sigue siendo la última ejecución del piloto en Chromium/API/PostgreSQL. **RFA4A_CANDIDATO**. CAT-09 E3/BLOCKED y CAT-21 E2/BLOCKED. Causa de F-008 indeterminada.

| Frontera en [el piloto de Catálogo](../../../backend/tests/MediPOS.E2E/CashPilotTests.Catalog.cs) | Qué permitirá concluir la ejecución |
|---|---|
| Antes de crear | Un contexto nuevo con el runtime del tenant verifica que el código está libre y que el tenant sembrado carece de lotes y movimientos. Los observadores de solicitud del navegador y de intercepción de la ruta exacta se instalan antes de abrir el formulario. En revisión se exige formulario válido, un botón visible y habilitado, intención libre y ambos contadores a cero. |
| Clic y red | Un único clic normal. Se distinguen el retorno del clic, los POST observados y los interceptados. Ante timeout tras el clic, NO_POST se refiere a la URL exacta; NO_INTERCEPTION significa que el navegador sí emitió esa solicitud. Si el callback sigue en curso, la clasificación es INDETERMINADA. |
| Acuse y guarda | Se distingue categoría de estado upstream, validez del ID, aborto y descarte del recurso. La espera de 20 s termina con el resultado del callback tras su limpieza. Se conserva el primer error y se informa por separado un fallo de limpieza. Un 201 upstream no fue recibido por React si el aborto terminó. Se exige recuperación visible y habilitada con Guardar deshabilitado, y el código original antes y después de reentrar. |
| Conciliación y persistencia | Se contrasta el GET de detalle del mismo ID y código, el desbloqueo y la retirada del marcador. Se vuelve a contar POST e intercepciones. Una lectura runtime nueva, en snapshot repetible, contrasta producto, auditoría de creación del mismo ID y usuario, lotes y movimientos. Ante error de UI se obtiene la lectura por separado conservando la primera excepción. INCONCLUSIVE advierte que aún puede haber una operación en vuelo. Los conteos se publican como 0, 1 o MANY. Una fila por sí sola no acredita recuperación. |

**Comprobaciones locales.** SDK 10.0.401, desde `backend/`: `dotnet restore tests/MediPOS.E2E/MediPOS.E2E.csproj --locked-mode` y `dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore -p:BaseOutputPath=obj/b02-bin/ -m:1 --disable-build-servers`. Build PASS, cero errores y advertencias. YAML analizado y AWK real contra entradas sintéticas. RED del filtro anterior: faltaban 64 de 71 líneas esperadas. GREEN: 71/71 reproducidas sin prefijo y 10/10 entradas inválidas o con información adicional omitidas. La única modificación del workflow amplía su filtro de salida.

**Piloto local NOT_RUN** por ausencia de Docker. Sin RED/GREEN funcional atribuible al producto. El operador publica el candidato en la rama actual. El push activa B-02 una sola vez. Revisar SHA/build, P0–P5, primera frontera fallida y lectura independiente en el resumen saneado. Si falla una etapa posterior, detener la aceptación en esa etapa. Frontend histórico 645/646, E5 y DEV conservan sus límites. Producción NO-GO.

<a id="run-21"></a>
## RUN-21 · Primera frontera fallida de P5

[CI B-02 46015549281](https://github.com/saintdeyb321/MediPOS/actions/runs/46015549281), job 140561621805, intento 1, push del 27/11/2026, 14:23:50–14:27:39 UTC (229 s entre creación y actualización). SHA `1deb4dae9ce5f11c4f9fc0f374837c5d67e1d1d4`, build `e40191caae1b9b7295a27b34b2b3c9489d4a61cc1484178ae3d73c17d0985203`, PostgreSQL 18.7 (180007), origen HTTPS efímero y runtime `medipos_test_runtime`. Checkout, herramientas, React, restore/build E2E y Chromium completados. **Failure**, exit 1 en `Run preflight and P0–P5`. El build coincide con RUN-19. El SHA y las fronteras se registran por ejecución.

| Frontera | Evidencia y aplicación por UC |
|---|---|
| P0–P4 PASS | Reiteran las aserciones delimitadas en [RUN-15](#run-15) y [RUN-17](#run-17), incluidos Caja/POS y Sencillo Owner. |
| P5 SEED PASS | Completó el seed sintético y las sesiones Owner, Cajero y Owner de otro tenant. El alta del seed por handler no acredita el alta del formulario. |
| P5 SEARCH PASS · CAT-06/20 E4 | Primera página de 50 sin coincidencia y segunda página con la única fila restante. En navegador, ingrediente, categoría y estado inactivo encuentran el producto y limpiar restituye la lista inicial. HTTP real acredita comodines literales, negativos por categoría/estado/offset, status inválido 400, Cajero y otro tenant 403 y lectura del producto propio en el segundo tenant. Lista/tarjetas, otros términos y revocación dinámica conservan sus fronteras previas. |
| P5 SEARCH PASS · CAT-04 E4, CAT-01 E3 | Selector de categoría administrativa utilizable en navegador. Exclusión de inactivo para Cajero comprobada por GET operativo real, sin recorrido de grilla ni verificación de stock. |
| P5 CREATE · CAT-09/21 | FORM alcanzado. `CREATE FAIL POST_LOST_ACK` delimita un bloque que incluye clic, solicitud interceptada, comprobación de respuesta, descarte del acuse y guarda posterior. El resumen no acredita envío, HTTP 201, commit, número de escrituras ni estado final de la guarda. Se mantienen E3 histórica del alta y E2 local de F-007. |
| Resto de P5 | REENTRY y RECONCILIATION no alcanzadas. EDIT, ASSOCIATION, IMPORT y PERSISTENCE **NOT_RUN** en este run, incluida la lectura directa de RLS que omite filtros EF y el cotejo final de auditoría/stock. **P5 global FAIL**. |

**RFA2_CIERRE_CON_LIMITACIONES.** Cierre de la investigación acordada, con cobertura funcional parcial. 156 UC en nueve familias: 2 E1, 25 E2, 103 E3, 26 E4 y 0 E5. Se conservan 19 PASS, 135 BLOCKED, 1 NOT_RUN y 1 N/A. RUN-20 mantiene las 6 Vitest y 17 xUnit con dobles y el límite de AVI-05. CAT-22 E1/N/A e INT-16 E1/NOT_RUN. Frontend integral 645/646 de RUN-13, DEV sin atribución y E5 pendiente. El siguiente diagnóstico pertenece a RFA4A. [Primera tarea propuesta](ROADMAP.md#primer-encargo-rfa4a)

<a id="run-20"></a>
## RUN-20 · RFA2_CANDIDATO_CIERRE

HEAD documental `c521e9c5019b25371d45b9a661bb90588554e389`, aplicación `52a5ced168dbef2e80145b4e9d115113f0a63755`. El diff entre ambos solo contiene documentos. Se contrastaron los símbolos y tests pendientes frente a sus cortes de evidencia, sin transferir el resultado de una suite a otro SHA. El encargo local preexistente se conservó. Windows, .NET SDK 10.0.401 y Node 24.18.1. Docker no disponible. PostgreSQL, navegador real y DEV no se iniciaron.

Se leyeron directamente [SKILL.md](https://raw.githubusercontent.com/unclebob/ub-mode/3da62bf3fcfd2034de41f30d920d2739e566171f/SKILL.md) y [LICENSE MIT](https://raw.githubusercontent.com/unclebob/ub-mode/3da62bf3fcfd2034de41f30d920d2739e566171f/LICENSE) de ub-mode fijados en `3da62bf3fcfd2034de41f30d920d2739e566171f`. Se aplicaron sus principios autorizados de reproducir antes de atribuir, observar conducta, conservar invariantes y limitar el alcance. Uso por lectura directa, sin instalación persistente ni herramientas auxiliares.

| Familia | Frontera acreditada | Límite prioritario |
|---|---|---|
| Caja/POS | RUN-17/19, P1/P3/P4. Cierre 100→10, arqueo y reentrada, pago mixto, reversión de stock y auditoría. | Vaciado de borrador queda E2. Impresión física, otros actores y E5 pendientes. |
| Catálogo | RUN-18, filtros/escapes, recuperación F-007, versiones e importación por fronteras locales. CAT-22 E1/N/A, borrado fuera de exposición. | P5 FAIL sin aserción (RUN-19). Falta E4 de búsqueda/alta/XLSX, recuperación sin sesión y CAT-19 con writer drain. |
| Compras/Inventario | RUN-10/13, precondición concurrente, FEFO, constancia y aislamiento persistidos. RUN-20, el lector que devuelve una fila fuera de sede falla cerrado con dobles. | COM-11 sigue NOT_REPRODUCED en el histórico local. Código y prueba de Compras sin diff relevante entre RUN-13 y HEAD. Faltan aserción saneada y E4 financiero. F-004/005 siguen como brecha de consulta y medición, respectivamente. |
| Transferencias | RUN-15/19 acreditan Sencillo Owner y una sola recuperación. RUN-10 acredita mercadería. RUN-20 valida cancelación con motivo/evento y separación origen/destino con revalidación bajo espera, en dobles. | Recepción parcial y competencia de mercadería en navegador, roles operativos de Sencillo y reentrada cruzada pendientes. |
| Reportes/Comisiones | RUN-10, cálculo y reversión originales, alcance persistido. RUN-20, cancelar lecturas al cambiar contexto y descartar respuesta antigua en DOM, y revalidar membresía antes de soltar el reporte con dobles. | Falta conciliación E4 de pantalla/exportación y efecto neto entre sedes. |
| Avisos/Auditoría | RUN-10, lectura por membresía y restricción de metadatos. RUN-20, AVI-05 abre lote/producto de la respuesta asignada, queda no leído, cierra sin GET adicional ni POST. | AVI-05 E2, aislado con doble. Pendiente ver el mismo límite con navegador/API/PostgreSQL y revocación efectiva. |
| Acceso/estructura | RUN-10/13, último Owner y membresía persistida. RUN-19, sesión sintética/negativas. RUN-20, revalidación de identidad, licencia, membresía, horario y sucursal con dobles. | Reclamo, expiración, cambios de membresía y reentrada reales combinados con operación pendiente. |
| Plataforma | RUN-10, autoridad separada y constancia del operador. RUN-20, un 503 de lista no oculta la revocación 403 en DOM. | Falta E4 de acciones de plataforma con identidades sintéticas separadas. Purga real fuera de alcance. |
| Contingencia | RUN-10, constancias/conflictos persistidos. RUN-20, outbox aborta al desmontarse y conserva ámbito, sin mezclar otra sede. Pérdida de acceso al esperar lote bloquea escritura en aplicación con dobles. | INT-16 E1/NOT_RUN. Arranque aislado con PostgreSQL/credenciales sintéticas, PWA real, reconciliación offline y servicios externos pendientes. |

**Ejecuciones focalizadas.**

- Vitest en `frontend/`. `npm.cmd run test -- <caracterización AVI-05> src/features/transfers/TransfersPage.test.tsx src/features/reporting/ReportsPage.test.tsx src/features/platform/PlatformPage.test.tsx src/features/offline/WorkspaceOutboxSync.test.tsx -t 'opens and closes the assigned alert|persistent event|allows only actual endpoints|cancels old report reads|503 list hide|keeps original scope|different branch with the prior scope'`. **6 PASS, 0 FAIL, 50 excluidos por filtro**. La caracterización temporal añadió un solo caso en `src/features/notifications/Rfa2Avi05.temporary.test.tsx`. Reutilizó fixtures y añadió un aviso de otra sede, clic en detalle, lote/producto, estado no leído, cierre y conteo de GET/POST. Primer intento diagnóstico **1 FAIL** del selector exacto, que no encontró texto compartido con la fecha en el mismo párrafo. El selector por fragmento conserva la misma expectativa observable. Se retiró solo ese archivo temporal.
- .NET con dobles. Build de UnitTests y ejecución del runner en proceso con `-filterVSTest` por `BranchLookupCannotAuthorize`, `RevalidatesIdentityLicense`, `SourceAndDestinationAssignments`, `AccessLostDuringLotWait`, `OwnerMembershipIsRevalidatedAfterTheReportRead` y `AStoreReturningRowsOutsideTheAuthorizedBranch`. **17 PASS, 0 FAIL, 0 SKIP**. Sin conexión a BD.
- Arnés. El intento `dotnet restore tests/MediPOS.E2E/MediPOS.E2E.csproj --locked-mode` devolvió 1 localmente sin diagnóstico útil en la salida capturada. Se usaron los assets ya disponibles para `dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore -p:BaseOutputPath=obj/b02-bin/ -m:1 --disable-build-servers`. Build PASS con 0 errores/advertencias. El workflow conserva restore bloqueado, preflight y gates. YAML cotejado con HEAD. El awk real aceptó **52** marcadores sintéticos y descartó **8** entradas no permitidas. P5 instrumentado **NOT_RUN** localmente.

**Diagnóstico de un único run posterior.** La salida admite `B02 P5 DIAG <ESCENARIO> START|PASS` y `B02 P5 DIAG <ESCENARIO> FAIL <PUNTO>` para pares enumerados. Los escenarios son SEED, SEARCH, CREATE, EDIT, ASSOCIATION, IMPORT y PERSISTENCE. El último START sin PASS y el par FAIL identifican la primera frontera y el bloque del test. El arnés relanza la excepción original. El resumen publica exclusivamente las líneas saneadas. El gate previo P0–P5 decide el resultado.

**Siguiente acción.** El operador publica el candidato en `ci/postgres-diagnostics-8bc6b4c`. El push activa **B-02 isolated browser pilot** una sola vez. Entregar el extracto de `Run preflight and P0–P5` en el resumen del run con URL/attempt, SHA/build, versión de PostgreSQL, marcadores P0–P5 y DIAG. Si falta un FAIL diagnóstico, registrar la última frontera alcanzada. Conciliar el extracto antes de dar cierre a RFA2. Frontend integral 645/646, E5 pendiente y producción NO-GO.

<a id="run-19"></a>
## RUN-19 · B-02 del candidato L-06B

[CI 45938999412](https://github.com/saintdeyb321/MediPOS/actions/runs/45938999412), job 140308706593, intento 1, 183 segundos. Extracto sanitizado suministrado por el operador. SHA `52a5ced168dbef2e80145b4e9d115113f0a63755`, build `e40191caae1b9b7295a27b34b2b3c9489d4a61cc1484178ae3d73c17d0985203`, PostgreSQL 18.7 y rol `medipos_test_runtime`. Conclusión **failure**, código de salida **1**.

| Frontera | Resultado e impacto en la matriz |
|---|---|
| P0–P4 | PASS. Corrobora los recorridos ya vinculados en [RUN-15](#run-15) y [RUN-17](#run-17). Se conservan los límites por aserción y rol. |
| P5 `CATALOG_SEARCH_WRITE_IMPORT` | START sin PASS. Aserción fallida desconocida y sin artefacto recuperable. **FAIL del piloto**. Sus aserciones individuales son **no acreditadas**. |
| L-06B | Mantiene la evidencia local de [RUN-18](#run-18). No se promueve ningún UC de Catálogo por P5 ni se atribuye un fallo al producto, a F-003 o a F-007. |

La matriz conserva 156 UC. Las variantes de CAT-19 con writer drain, recuperación de altas sin la sesión original y E5 siguen pendientes. El gate frontend integral de RUN-13 (645/646) es independiente. Fase RFA2 parcial, correcciones suspendidas y producción NO-GO.

<a id="run-18"></a>
## RUN-18 · L-06B candidato

Base `5a94de91a17592d5d3739426db8ec08223976758`. RUN-04 caracteriza la falsa ausencia de un producto que estaba en la página 2. El primer RED del candidato falla porque la vista solo ofrecía filtro por página. El GREEN exige un GET filtrado de offset cero, coincidencia, estado/categoría, vacío, limpieza y cero mutaciones. F-007 se reproduce por separado. El RED permite confirmar tras recarga con otra ficha. El GREEN conserva el código original y mantiene bloqueada la escritura hasta revisar el producto correcto.

| Control | Comando / selección | Resultado |
|---|---|---|
| Vitest focalizado | En frontend, `npm.cmd run test -- src/features/catalog/ProductsPage.test.tsx src/features/catalog/api.test.ts src/features/catalog/CatalogDirtyState.test.tsx src/features/product-import/ImportPage.test.tsx` | 47 PASS, 0 FAIL, 0 SKIP. E2 con dobles. Reentrada limpia verificada después con un PASS adicional del mismo caso de recuperación. |
| .NET traducción | Runner xUnit en proceso, `-filterVSTest 'FullyQualifiedName~CatalogDirectorySqlTests'` | 1 PASS. Npgsql traduce el ingrediente, escape literal, ámbito, predicados, orden y página. SQL generado offline. |
| .NET HTTP | Mismo runner, `-filterVSTest 'FullyQualifiedName~CatalogDirectoryBindsOptionalFiltersAndDiscardsResultsWhenAccessChanges'` | 1 PASS. Loopback temporal con dobles, arreglo compatible, filtros normalizados, seis 400 y 403 al revocar durante la lectura. |
| Builds y lint | `dotnet build <proyecto UnitTests o E2E> --no-restore -p:BaseOutputPath=obj/b02-bin/ -m:1 --disable-build-servers`. `npm.cmd run build -- --outDir node_modules/.cache/medipos-l06b-build` y ESLint de los cinco archivos TS/TSX modificados. | PASS. Vite mantiene el aviso de chunk mayor de 500 kB. |
| Reconciliación estática | YAML con PyYAML, comparación contra el workflow del baseline, matriz/fichas y `git diff --check`. | PASS. Controles P0–P4 preservados, START/PASS de P5 obligatorios y 41/41 fichas CAJ/CAT alineadas. |
| P5 real | [Guía B-02](../../../backend/tests/MediPOS.E2E/README.md) y workflow `b02-browser-pilot.yml` | NOT_RUN, Docker ausente. Exige START y PASS `CATALOG_SEARCH_WRITE_IMPORT` además de P0–P4. |

| UC | Decisión | Evidencia y límite |
|---|---|---|
| CAT-01 | KEEP | Lectura operativa por sucursal. P5 exige que Cajero no vea el inactivo. Stock de sede conserva evidencia previa. |
| CAT-02 | KEEP | Categorías operativas conservan admisión ProductSearch. Sin variante nueva de navegador. |
| CAT-03 | KEEP | Corrección local revisada y auditada. P5 prepara 409 por versión y referencia global, mismo ID y auditoría. Snapshots históricos mantienen evidencia anterior. |
| CAT-04 | KEEP | DOM distingue error de categorías y bloquea alta inválida. P5 carga y elige una categoría real. |
| CAT-05 | KEEP | DOM verifica directorio global vacío y asociación. P5 carga la referencia sintética existente. |
| CAT-06 | FIX | FR-CAT-010, HTTP E2 y traducción Npgsql offline; P5 prepara ingrediente, literal, inactivos, páginas, roles, dos tenants y RLS efectivo. E3 anterior corresponde al listado sin filtros. |
| CAT-07 | KEEP | DOM protege ante una respuesta tardía de otra ficha. P5 exige relectura del mismo ID tras edición. |
| CAT-08 | KEEP | RUN-17 P4 E4 busca por código y elige presentación con stock real. Variantes de ingrediente y disponibilidad conservan sus pruebas anteriores. |
| CAT-09 | FIX | Alta conserva código y bloqueo tras recarga. DOM exige exactitud y un solo POST. P5 pierde el acuse tras el commit y coteja la única fila. |
| CAT-10 | KEEP | DOM verifica asociación y vínculo. P5 coteja 201, ID global, auditoría y ausencia de stock. |
| CAT-11 | KEEP | E2 conserva el literal minorista 1.2345 y el mayorista nulo. P5 coteja 2.5678/1.2345 y auditoría vía HTTP/PostgreSQL. |
| CAT-12 | KEEP | DOM conserva comportamiento ante 403 de estado. P5 comprueba la desactivación vía HTTP y fila persistida. |
| CAT-13 | KEEP | DOM usa la versión que abrió el editor. P5 requiere GET autoritativo de configuración. |
| CAT-14 | KEEP | DOM protege edición y versión tras 409/pérdida. P5 compara persistencia, factor 10.125 y 409 de la revisión vieja. |
| CAT-15 | KEEP | Ruta legacy fuera del editor. P5 prepara no-op y 409 al intentar un cambio efectivo mediante HTTP. |
| CAT-16 | KEEP | DOM descarga el archivo sin POST. P5 descarga la plantilla oficial de la API aislada. |
| CAT-17 | KEEP | DOM conserva constancia y un envío. P5 prepara XLSX real, 22 filas, 1 importada y 21 inválidas. |
| CAT-18 | KEEP | DOM conserva job y cursor. P5 recupera tras perder el acuse, pagina y verifica 403 cruzado. |
| CAT-19 | VALIDATE | DOM y fixtures previos preservados. Variante real de recuperación interrumpida BLOCKED por gate de writer drain. |
| CAT-20 | FIX | RED/GREEN verifica filtro aplicado a todo el catálogo, reset, vacío y compatibilidad de paginación. P5 pendiente. |
| CAT-21 | FIX | RED/GREEN tras reentrada: otra ficha no habilita la conciliación. El código guardado habilita verificar el original sin repetir el POST. Un alta antigua sin referencia verificable requiere soporte. |
| CAT-22 | N/A | Desactivar conserva la historia y no se expuso borrado físico. |

La traducción offline y los dobles acotan el candidato local. P5 aún debe demostrar las aserciones contra PostgreSQL real. La aceptación E5 y el gate frontend completo siguen pendientes. Conservar RUN-17 de L-06A por SHA y la falta de atribución en DEV.

<a id="run-17"></a>
## RUN-17 · Gate de L-06A y entrada de L-06B

[CI B-02 45935935713](https://github.com/saintdeyb321/MediPOS/actions/runs/45935935713), job 140299036413, intento 1, 199 s. El operador confirmó GO y suministró el extracto sanitizado de todos los pasos SUCCESS. SHA `5a94de91a17592d5d3739426db8ec08223976758`, manifiesto `d8375f0dc06b550c21627bf0f60c215e1c43d86088b2ce2d8bb3de8331f86dd0`, PostgreSQL 18.7 (180007), origen HTTPS efímero y `medipos_test_runtime`. P0–P2 PASS, P3 `CASH_HISTORY_AND_RECOVERY` PASS y P4 `POS_PAY_TICKET_VOID` PASS.

| UC | Aserciones acreditadas en el SHA del run |
|---|---|
| CAJ-01/08/09 | P4 crea un borrador desde Cobrar, verifica vendedor, caja y versión y reentra a la venta por su ID. Confirma que el mismo ID se vuelve a consultar tras perder el acuse de confirmación. La pérdida del acuse al crear el borrador conserva evidencia anterior. |
| CAJ-02/03/04 | P1 mantiene apertura por UI y GET 200/open/null, con negativas. P4 abre 10.0001 desde móvil, lee el mismo importe inicial vía GET de caja propia y acredita rechazo de apertura duplicada. |
| CAJ-05/06/07/16/17 | P3 verifica el arqueo real 100→10 y −90, fila y auditoría únicas, ausencia en Activas, acuse perdido después del commit, un solo cierre desde UI y rechazo de una segunda escritura explícita. Recupera en la URL original tras recarga y por Cierres desde entrada limpia, con el mismo ID. |
| CAJ-10/14 | P4 busca por código, elige la presentación con teclado y agrega con touch. Comprueba base 10, total 21.25 y 409 con revisión anterior. El vaciado y la protección al salir tienen evidencia DOM de RUN-16. |
| CAJ-11/18 | P4 cobra 5.0001 en efectivo y 16.2499 en Yape, verifica ambos pagos persistidos y stock 25→15, pierde el acuse después del commit y recupera la venta sin reenviarla. La elección de otro vendedor sigue pendiente. |
| CAJ-12/15 | P4 recupera el ticket confirmado y luego anulado. La acción de impresión llama una vez a la función del navegador sin escribir y también permite volver sin imprimir. La impresión física queda pendiente. |
| CAJ-13 | P4 anula y verifica dos reversiones de pagos, retorno de 10 al mismo lote, reversión ligada al movimiento original, caja neta 10.0001 y auditorías por actor. La lectura de la venta desde otro tenant devuelve 403. |
| CAJ-19 | P3 valida vacío histórico, rango 400, tenant ajeno 403 y acceso al arqueo desde Cierres. P4 acredita cierres propios del Cajero, exclusión de sede no asignada y páginas diferentes para Owner. Pharmacist y demás variantes del calendario siguen pendientes. |

P0–P2 refuerzan las aserciones de RUN-15 de sesión/aislamiento y Sencillo Owner. Los resultados de P3/P4 acreditan L-06A para el alcance ejecutado y habilitan L-06B. Gate integral frontend 645/646, incidente DEV sin atribución, variantes restantes y aceptación del operador preservados.

<a id="run-16"></a>
## RUN-16 · L-06A candidato

Base `c26ee5090ebbc2d48a27bb25b8817554f6ec7adf`. RED focalizado en `PosPage.test.tsx` confirmó que vaciar un borrador dejaba el registro dirty en false. GREEN con la protección local corregida. Las dos pruebas de descarte de Caja verifican una confirmación tras editar, cierre ordinario sin cambios y apertura confirmada. El cierre del diálogo de apertura se verifica después de limpiar su marca, pues la caja puede aparecer abierta durante la transición.

| Verificación | Comando / selección | Resultado |
|---|---|---|
| Vitest RED / GREEN | Desde frontend, `npm.cmd run test -- src/features/pos/PosPage.test.tsx -t 'protects removal of the last persisted draft line'`, después `npm.cmd run test -- src/features/cash/CashPage.test.tsx src/features/pos/PosPage.test.tsx`. | RED 1 FAIL esperado, 42 excluidos. GREEN 57 PASS, 0 FAIL, 0 SKIP. Dos caracterizaciones de diálogos agregadas después, 1/1 cada una por filtro. Tras pasar el detalle histórico a solo lectura, 2/2 comprobaciones focalizadas. |
| HTTP con dobles | xUnit en proceso sobre `MediPOS.UnitTests.dll` con `-filterVSTest` para `RealCookieOnboardingPurchaseMixedSaleTicketCashCloseAndOwnerReportUseExistingHandlers` y `EveryPublishedTenantRouteRequiresNativeAuthenticationAndNoOtherDomainIsMapped`. | 2 PASS. Historial, rango 400, auditoría inalterada y 401 anónimo. |
| Aplicación con puertos dobles | `dotnet tests/MediPOS.UnitTests/obj/b02-bin/Debug/net10.0/MediPOS.UnitTests.dll -filterVSTest "FullyQualifiedName~ClosedDirectory"`. | 4 PASS. Lima semiabierto, alcance por rol y denegación tras revocar la asignación durante lectura. |
| Compilación y análisis | `dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore -p:BaseOutputPath=obj/b02-bin/ -m:1 --disable-build-servers` y mismo comando para `tests/MediPOS.UnitTests`. ESLint de archivos tocados y `npm.cmd run build -- --outDir node_modules/.cache/medipos-l06a-build`. | PASS. Vite advierte un chunk mayor de 500 kB. |
| Formato y workflow | `dotnet format whitespace --verify-no-changes --no-restore --include <archivos C# modificados>`, lectura YAML y cotejo de alcance con el baseline, `git diff --check`. | PASS. Los cuatro archivos C# editados que quedaron con CRLF se guardaron en LF, como sus blobs del baseline. |
| PostgreSQL y navegador del candidato | [Guía](../../../backend/tests/MediPOS.E2E/README.md), workflow B-02 con P3 `CASH_HISTORY_AND_RECOVERY` y P4 `POS_PAY_TICKET_VOID`. | NOT_RUN. Docker ausente. P0–P2 conservados. |

| UC | Decisión | Evidencia o aserción |
|---|---|---|
| CAJ-01 | KEEP | DOM lee la venta original tras acuse perdido. P4 exige el mismo ID confirmado. |
| CAJ-02 | KEEP | P1 histórico abre desde UI; P4 añade apertura decimal y rechazo duplicado. |
| CAJ-03 | KEEP | Lectura actual existente; P4 exige importe inicial exacto por sesión. |
| CAJ-04 | KEEP | P1 histórico 200/open/null con negativas por sede y tenant. |
| CAJ-05 | KEEP | P3 histórico arqueo autoritativo por ID. P3 candidato lo abre desde historial. |
| CAJ-06 | KEEP | P3 histórico 100→10 y conflicto al repetir. DOM verifica edición, cierre y protección. |
| CAJ-07 | KEEP | P3 histórico excluye cerradas de Activas y P3 candidato conserva esta aserción. |
| CAJ-08 | KEEP | Vitest recupera la constancia del borrador original. P4 cuenta una sola venta. |
| CAJ-09 | KEEP | DOM recupera líneas/versiones tras recarga. P4 exige lectura del borrador real antes del cobro. |
| CAJ-10 | FIX | RED/GREEN para vaciar borrador sin perder la edición local al salir; P4 exige 409 con versión anterior. |
| CAJ-11 | KEEP | Vitest cubre cobro incierto y una sola escritura. P4 induce pérdida tras commit real y controla efectivo/Yape y stock. |
| CAJ-12 | KEEP | DOM y E3 existentes. P4 identifica venta, presentación y estado en ticket. |
| CAJ-13 | KEEP | Reversión existente y negativa DOM. P4 exige dos reversiones de pago, restitución de lote y auditoría. |
| CAJ-14 | KEEP | Vitest cubre búsqueda, selección y edición. P4 prepara teclado y touch en viewport de 390 px. |
| CAJ-15 | KEEP | DOM y P4 verifican imprimir opcional y volver sin imprimir. P4 intercepta solo la llamada local a impresión y comprueba cero escrituras al usarla. |
| CAJ-16 | VALIDATE | Vitest verifica GET fallido/open/closed tras pérdida. P3 candidato pierde acuse de un cierre confirmado y verifica arqueo sin segundo POST UI. |
| CAJ-17 | FIX | Brecha del baseline en RUN-15. Vitest verifica entrada limpia a Cierres, arqueo por ID y cero POST. P3 real pendiente. |
| CAJ-18 | KEEP | Vitest distingue vendedor de la membresía, montos y pagos. P4 verifica vendedor autorizado y el efectivo neto tras anulación. |
| CAJ-19 | FIX · capacidad aditiva | GET Cierres por sede, membresía, días de Lima, orden y página. HTTP con dobles y DOM PASS. P3/P4 deben verificar la consulta real. |

Variantes físicas de impresión, vistas adicionales y aceptación del operador siguen pendientes. Sin cambios en lógica financiera. Estado `L-06A_CANDIDATO`, gate frontend integral pendiente y RFA2 parcial.

<a id="run-15"></a>
## RUN-15 · B-02 acreditado del baseline

[CI 45933239638](https://github.com/saintdeyb321/MediPOS/actions/runs/45933239638), intento 1, push, job browser 140290452309, todos los pasos PASS (180 s). SHA `c26ee5090ebbc2d48a27bb25b8817554f6ec7adf`, manifiesto `fd2acf2f5191c7b7d25baae58e8c4c006db56209e5ca4c1135d3cf636cb83c23`, PostgreSQL 18.7 (180007), runtime `medipos_test_runtime`, puerto efímero 43297. Evidencia saneada del MD del operador.

| Fase | Aserción del SHA ejecutado |
|---|---|
| P0 PASS | React compilado, ACC-15/17 identidad sintética y directorio, INT-02 readiness, 401 sin sesión, 403 de otro tenant, CSRF 400 y cero cajas en ambos tenants. |
| P1 PASS | CAJ-02 apertura por UI y CAJ-04 HTTP 200 con ID/sede/membresía, open y JSON null, fila real y negativas. |
| P2 PASS | TRA-01/03/04/13 rechazo de fondos sin efecto, despacho de 1.0001, acuse perdido después del commit, GET de la constancia, sesión destino distinta, una recepción, detalle y dos auditorías. LEDGER verificado por cierre API. |
| P3 PASS | CAJ-05/06/07/17 cierre 100→10 y diferencia −90, fila y auditoría única, ausencia en activas, reconsulta por URL, segundo cierre rechazado. `F001_CLEAN_ENTRY_GAP_OBSERVED` acredita la brecha de descubrimiento en la entrada limpia del baseline. P3 en este SHA recibió el acuse normal. |

B-02 validado para estos escenarios y SHA. L-01 acredita corrección E4 para Owner, con variantes restantes por rol y gate general pendientes. F-001 demuestra persistencia y la brecha en navegador aislado; incidente DEV sin atribuir. La matriz alcanza 156 casos con el nuevo UC-CAJ-19. 3 E1, 33 E2, 111 E3 y 9 E4. 19 PASS, 135 BLOCKED, 1 NOT_RUN y 1 N/A. El FAIL histórico de Sencillo conserva su evidencia E2 y su variante Owner ya verificada pasa a BLOCKED por alcance residual. Frontend conserva 645/646 de RUN-13.

<a id="run-14"></a>
## RUN-14 · B-02 · Candidato local

Baseline `781277c0032e8d4f364893191137254b3e024c2e`. Se implementó [un proyecto E2E opt-in](../../../backend/tests/MediPOS.E2E/README.md) fuera de la solución principal. Reutiliza la API con sus guardas reales y el fixture PostgreSQL 18. El workflow manual separado prepara Chromium y registra SHA, manifiesto, motor, origen, rol y fases.

| Control | Resultado local |
|---|---|
| NuGet | `dotnet restore tests/MediPOS.E2E/MediPOS.E2E.csproj --locked-mode`, PASS con lockfile. |
| Compilación | `dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore -p:BaseOutputPath=obj/b02-bin/ -m:1 --disable-build-servers`, PASS, 0 errores y 0 advertencias. |
| Preflight local | Runner xUnit en proceso, filtro `FullyQualifiedName~MediPOS.E2E.BrowserPreflightTests`. 9 PASS / 0 FAIL / 0 SKIP. Rechazo de overrides ambientales y admisión de entradas propias. |
| React | `npm.cmd run build -- --outDir node_modules/.cache/medipos-b02-build`, PASS. Vite avisó que un chunk superó 500 kB después de minificar. |
| Runner manual | YAML, límites y permisos revisados localmente. Ejecución GitHub pendiente. Se requiere registro en rama por defecto para dispatch, o la alternativa de runner aislado de la guía. |

| Piloto implementado | UC y frontera | Estado |
|---|---|---|
| P0 | ACC-15/17, INT-02, sesión real con identidad sintética, React compilado, readiness, 401/403 y CSRF, cero cajas creadas en ambos tenants | NOT_RUN |
| P1 | CAJ-02/04, apertura desde UI, 200/open/null de la misma caja y fila real, rechazo por sede/tenant | NOT_RUN |
| P2 | TRA-01/03/04/13, fondos insuficientes sin efecto, acuse perdido inducido, constancia original, única recepción y saldos auditados | NOT_RUN |
| P3 | CAJ-05/06/07/17, cierre 100→10, −90, rechazo de segundo cierre, una auditoría, reentrada con/sin URL | NOT_RUN |

Docker no está instalado en el host de esta sesión. El piloto necesita el entorno conjunto para iniciar y no aporta una ejecución E3/E4 nueva. Se conservan los niveles/veredictos de la matriz y los resultados de RUN-13. El FAIL de Compras permanece separado, sin resultado de reejecución suministrado. Estado `B02_CANDIDATO_PENDIENTE_RUNNER`.

<a id="run-13"></a>
## RUN-13 · CI y diagnóstico local de Compras

[Run 45915477001](https://github.com/saintdeyb321/MediPOS/actions/runs/45915477001), intento 1, `e2ffd12f577234c943237e71361a8ee0716a8eb8`, rama `ci/postgres-diagnostics-8bc6b4c`. Importado del extracto saneado del encargo. Duración 18 min 58 s. El run terminó en failure.

| Job | Evidencia suministrada |
|---|---|
| Backend 140233528093 | PASS. Restore/audit, build, diagnóstico, formato, contenedores, publicación y limpieza completados. 2694 unitarias, 8 arquitectura y 907 integraciones PASS, 0 FAIL y 0 SKIP. PostgreSQL 18.7. |
| Frontend 140233527873 | Build y lint PASS. 645 PASS, 1 FAIL, 0 SKIP. Test y publicación del gate fallidos. Identificado `PurchasesPage.test.tsx:82`, caso de confirmación con revisión obsoleta. La aserción fallida no figura en el resumen. |

El paso PostgreSQL ejecuta el proyecto de integración completo sin filtro. Las clases `CashClosePersistenceTests` (43/43) y `CashSessionPersistenceTests` (9/9) incluyen los siguientes métodos en ese SHA.

- **F-001, UC-CAJ-05/06/07, E3.** `ClosingEmptyCashFromOneHundredToTenPersistsShortageAndIsRecoverableById` verifica esperado 100, contado 10, diferencia −90, cero ventas/pagos/préstamos, fila cerrada y exactamente una auditoría de cierre con actor e ID. Un segundo cierre recibe `AlreadyClosed`. Desde otro scope autorizado, el cierre desaparece de activas y el arqueo por ID coincide con el acuse. El incidente DEV y la reentrada en navegador sin URL siguen pendientes.
- **L-01, UC-CAJ-04, E3 de aplicación.** `OpenStatusReturnsPersistedIdentityAndNullClosingExpectedAmount` abre una caja sintética, cambia de scope y observa el mismo ID/sede/membresía, estado open, monto inicial, cierre nulo y esperado nulo vía `StatusAsync`. RUN-12 acredita HTTP 200 y JSON null con dobles. El GET respaldado por PostgreSQL dentro de un mismo recorrido y la aceptación E4 siguen pendientes. `L01_CANDIDATO_PENDIENTE_CONTRATO_REAL`.
- **UC-COM-11, E3 de aplicación.** El paso integral incluye `ConcurrentLineEditorsCannotConfirmAReviewWhoseLinesWereReplaced`. Una edición gana, la confirmación con revisión vieja recibe `purchasing.receipt_changed` y no se crean lotes ni movimientos. Esta aserción cubre la precondición del backend, mientras el FAIL CI ocurre en una prueba DOM.
- **F-006.** Los dos casos modificados en L-05 pasaron en este run. El único FAIL identificado en RUN-13 es de Compras. El nombre del fallo de RUN-10 sigue desconocido y los cinco fallos de RUN-12 permanecen en el histórico.

### Reproducción local de Compras · NOT_REPRODUCED

En frontend, `npm.cmd run test -- src/features/purchasing/PurchasesPage.test.tsx -t 'rejects confirmation under the server precondition'` obtuvo 1 PASS, 0 FAIL, 26 excluidos por filtro. Inmediatamente después, el mismo comando sin `-t` obtuvo 27 PASS, 0 FAIL, 0 SKIP. Sin compilaciones simultáneas. Ambas ejecuciones usan dobles HTTP.

El test carga el borrador, espera productos válidos y cambia las líneas en el doble tras la revisión. `operations.tsx` compara `expectedRevision` con la revisión nueva y responde 409. La prueba exige un único POST, borrador intacto y botón deshabilitado al observar el error. `usePurchaseReceipt.run` conserva busy durante el GET de conciliación, bloquea otro envío y lee la misma compra. Tras cargar la revisión vigente, el botón puede habilitarse para una nueva acción explícita. Existe la hipótesis de que el error y el estado del botón se observaron en renders distintos. El resumen suministrado no distingue esa hipótesis de un fallo de preparación o producto. Se conserva el test sin cambios y se requiere la aserción fallida saneada para atribuir la causa.

**Gate.** RFA2 sigue parcial. 155 UC: 3 E1, 33 E2, 119 E3, 0 E4. Se conservan los veredictos acumulados (19 PASS, 1 FAIL histórico del baseline de Sencillo, 133 BLOCKED, 1 NOT_RUN, 1 N/A). Los PASS de CI y de la prueba local de Compras describen fronteras distintas del gate comercial. [Cobertura futura y habilitador B-02](ROADMAP.md#l-06--aceptación-funcional-por-familia).

<a id="run-12"></a>
## RUN-12 · RFA4 / L-05, L-01 y F-001

Baseline `bc36ecc5b7b9e2e0cd4c52d6c8b9f00ab7790b76`. Resultados locales del candidato.

| Verificación | Selección y resultado |
|---|---|
| Vitest E2 · F-006 | Desde frontend, `npm.cmd run test -- src/features/transfers/TransfersPage.test.tsx src/features/platform/PlatformPage.test.tsx`. Antes: **44 PASS / 0 FAIL / 0 SKIP**. Primera corrida posterior, con compilación y comprobaciones simultáneas: **39 PASS / 5 FAIL / 0 SKIP**. Ambos casos modificados pasaron. Fallaron otros casos de mercadería multilote, revocación 403 con lista 503, alta con Gmail y dos de recuperación de alta. Repetición acotada sin compilación simultánea, mismo comando: **44 PASS / 0 FAIL / 0 SKIP**. La causa de los cinco fallos no queda atribuida y el fallo histórico de CI sigue sin nombre. |
| ESLint y tipos | ESLint de ambos archivos de pruebas y `tsc.cmd -b`: PASS. |
| HTTP E2 · L-01 | `dotnet tests/MediPOS.UnitTests/obj/rfa4a-bin/Debug/net10.0/MediPOS.UnitTests.dll -filterVSTest "FullyQualifiedName~RealCookieOnboardingPurchaseMixedSaleTicketCashCloseAndOwnerReportUseExistingHandlers"`. Primer intento: socket loopback bloqueado antes de iniciar sesión. Ejecución autorizada del mismo test: **1 PASS / 0 FAIL / 0 SKIP**. HTTP 200, ID caja/sede/membresía correctos, open y propiedad JSON null presente. Persistencia con dobles. |
| Compilación .NET | `dotnet build tests/MediPOS.UnitTests --no-restore -p:BaseOutputPath=obj/rfa4a-bin/ -m:1 --disable-build-servers` y mismo comando con `tests/MediPOS.IntegrationTests`. Ambos PASS, cero errores y advertencias. |
| Diagnóstico CI | YAML válido. Comparación estructural igual al retirar el cuerpo del único paso editado. Python ejecutó ambos cuerpos sobre 11 entradas sintéticas con igual código de salida y veredicto: aprobado, caso y suite fallidos, informe inválido, nombre dinámico y hostil, ruta externa, ruta con controles, archivo sin rastrear, truncamiento y lint fallido con pruebas aprobadas. La salida excluyó detalles dinámicos, mensajes de fallo y rutas absolutas. |

**F-006.** Transferencias mantiene pendiente el GET de origen hasta comprobar el bloqueo, espera el fin de la verificación y comprueba nuevamente el botón deshabilitado. Plataforma mantiene pendiente la ficha del destinatario hasta observar carga, conserva los conteos exactos y espera el correo y su acción habilitada antes de salir del panel. Ambos casos conservan cero escrituras donde corresponde.

**PostgreSQL NOT_RUN.** Docker ausente. En CI del candidato deben ejecutarse `OpenStatusReturnsPersistedIdentityAndNullClosingExpectedAmount` y `ClosingEmptyCashFromOneHundredToTenPersistsShortageAndIsRecoverableById`. Este último caracteriza acuse, fila, diferencia −90, auditoría única, rechazo de segundo cierre, ausencia en activas y consulta del arqueo por ID en scope independiente. Sin atribución al incidente DEV. La comprobación HTTP contra PostgreSQL y E4 siguen pendientes según [RUN-11](#run-11).

<a id="run-11"></a>
## RUN-11 · RFA4A / L-01 · Candidato Sencillo

Baseline `50b97a2c451a15ac59a21d06c11d266b81a77a68`. Vitest 5.0.4 en jsdom con dobles HTTP. La verificación del candidato se registra aparte de los veredictos del baseline y de RUN-10. Docker no estaba en PATH ni en su ubicación estándar.

| Verificación | Comando o selección | Resultado |
|---|---|---|
| RED | Desde frontend, `npm.cmd run test -- src/features/transfers/CashTransfersPage.test.tsx -t 'dispatches once from a selected open cash'` | 1 FAIL esperado en `toBeEnabled()`, 13 excluidas por filtro. Caja abierta, esperado null, importe 1.0001 y destino válido. |
| GREEN | Desde frontend, `npm.cmd run test -- src/features/transfers/CashTransfersPage.test.tsx src/features/transfers/cashApi.test.ts src/features/transfers/recovery.test.tsx` | 24 PASS, 0 FAIL, 0 SKIP. La primera pasada GREEN detectó dos problemas en la preparación de las pruebas: un límite del doble afectaba el caso de máximo decimal y la aserción de URL se adelantaba a la navegación. El límite quedó particularizado al caso de falta de fondos y la aserción espera la transición sin reducir cobertura. |
| Lint y tipos | ESLint local sobre `CashTransfersPage.tsx`, `CashSelection.tsx`, `CashTransfersPage.test.tsx`, `cash.test.support.tsx` y `access/errors.ts`. `tsc.cmd -b` desde frontend. | PASS. |
| Compilación de integración | Desde backend, `dotnet build tests/MediPOS.IntegrationTests --no-restore -p:BaseOutputPath=obj/rfa4a-bin/ -m:1 --disable-build-servers` | PASS, 0 advertencias, 0 errores. |

**Verificado en E2.** Un POST con importe exacto y clave pese al doble clic, seguido de lectura. Cero POST para caja en consulta, cerrada, ajena o con error, ausencia de caja, importe inválido y falta de destino válido. Se conservan las negativas por rol y membresía. El rechazo 409 `cash_transfer.insufficient_cash` conserva los campos editables y no reenvía. La pérdida de acuse conserva la clave original ante GET insuficiente y concilia sin otro POST. La recepción completa verifica un único envío y estado terminal, también tras perder el acuse. El rechazo de fondos es simulado en esta verificación.

**Contrato pendiente.** Para el fixture PostgreSQL 18 aislado, desde backend: `dotnet test tests/MediPOS.IntegrationTests --filter FullyQualifiedName~OpenStatusReturnsPersistedIdentityAndNullClosingExpectedAmount`. Esta prueba abre una caja sintética y lee por `StatusAsync` en un nuevo scope con autorización del runtime. Afirma ID, sede, membresía, monto inicial, estado open y nulos de cierre. Se compiló y queda NOT_RUN sin Docker. El fixture disponible compone servicios de aplicación con PostgreSQL, y el encargo deja pendiente la frontera HTTP completa.

En un entorno aislado autorizado con API, PostgreSQL y sesión sintética, abrir caja y consultar como su operador `GET /api/tenants/{tenantId}/branches/{branchId}/cash-sessions/{cashSessionId}`. Verificar HTTP 200, IDs de fixture, `status: open` y presencia de `expectedCashAmount: null` en JSON. Si difiere, detener la aceptación de la guarda y comprobar versión servida y serialización. E3 para la nueva prueba, HTTP real, E4 y CI del candidato siguen pendientes.

<a id="run-10"></a>
## RUN-10 · Conciliación de 02B

26/11/2026. [Resumen entregado por el operador](evidence/CI_RUN_45891472332_SANITIZED.md), [ejecución 45891472332](https://github.com/saintdeyb321/MediPOS/actions/runs/45891472332), intento 1. Rama `ci/postgres-diagnostics-8bc6b4c`, SHA `5d3889806e11fea23a3ba19402c22c15635a1301` idéntico al checkout. Copia byte a byte de `docs/CI_RUN_45891472332_SANITIZED.md`, SHA-256 `67486107dcbc29406f6fbad27a41afac8448b03dac7f03f3500c2426f77865e2`. Se importó el resumen disponible sin consultar logs ni lanzar otra ejecución.

| Job / frontera | PASS | FAIL | SKIP | Comprobación |
|---|---:|---:|---:|---|
| Backend · unitarias | 2694 | 0 | 0 | Ejecución completa. Las pruebas HTTP con dobles aportan E2. |
| Arquitectura | 8 | 0 | 0 | Dependencias de código. |
| Integración | 905 | 0 | 0 | 99 clases únicas, suma independiente de sus filas SUITE. Servidor real 18.7 en CI. Las tres agrupaciones B8 son subconjuntos. |
| Frontend | 641 | 1 | 0 | Build y lint correctos, Vitest y publicación de evidencia fallidos. Nombre del test desconocido. |

Backend aprobado, workflow global fallido. RUN-01–09 siguen vigentes a sus respectivos alcances. Los contadores de tests de RUN-10 no se suman a ejecuciones anteriores como pruebas únicas. B-01 se levanta **solo** para aserciones PostgreSQL efectivamente cubiertas. B-02 sigue abierto para navegador–API–PostgreSQL; B-03 para servicios externos excluidos.

### Cruce por UC y aserción

Cada referencia identifica archivo y línea en el SHA del run. Las filas PostgreSQL entran por servicio, handler o lector con PostgreSQL aislado. Los tests que comparten datos preparatorios solo se atribuyen a las acciones efectivamente observadas. El nivel de la matriz es el máximo por frontera. Un PASS de handler no certifica el consumidor React; un BLOCKED con E3 retiene el resultado de persistencia.

| UC (prefijo UC- implícito) | Aserciones ejecutadas | Resultado y límites |
|---|---|---|
| CAJ 02,03 | [CashSessionPersistenceTests:48](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashSessionPersistenceTests.cs#L48) | Apertura 0.1234, un asiento de auditoría a nombre del usuario y lectura por membresía/sede. Otra membresía o sede obtiene vacío. |
| CAJ 05,06,07 | [CashClosePersistenceTests:60](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashClosePersistenceTests.cs#L60) | Activas antes y después, esperado = 100 + efectivo neto, contado 100.1234, diferencia, fila cerrada y actor. El arqueo por ID coincide con el acuse del handler. |
| CAJ 06 | [CashClosePersistenceTests:140](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashClosePersistenceTests.cs#L140), [CashCloseConcurrencyTests:27](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashCloseConcurrencyTests.cs#L27), [CashCloseIsolationTests:28](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashCloseIsolationTests.cs#L28) | Fallo de persistencia revierte el cierre. En carrera hay un ganador y una auditoría. Se ejercita la frontera de actor/sede. |
| CAJ 08,09,10 | [SaleDraftPersistenceTests:44](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/SaleDraftPersistenceTests.cs#L44), [SaleDraftPersistenceTests:156](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/SaleDraftPersistenceTests.cs#L156) | Creación y reemplazo calculan líneas con precio del servidor, se relee el borrador y dos editores sobre una versión producen un conflicto. |
| CAJ 11 | [SaleCheckoutPersistenceTests:43](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/SaleCheckoutPersistenceTests.cs#L43), [SaleCheckoutPersistenceTests:200](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/SaleCheckoutPersistenceTests.cs#L200) | Pago mixto, movimiento, saldo y auditoría se confirman juntos. Un fallo de escritura los revierte. |
| CAJ 12 | [InternalTicketPersistenceTests:25](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/InternalTicketPersistenceTests.cs#L25), [InternalTicketPersistenceTests:115](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/InternalTicketPersistenceTests.cs#L115) | Lectura del ticket mixto conserva sus líneas, pagos y posterior anulación incluso con caja cerrada. |
| CAJ 13 | [SaleVoidPersistenceTests:41](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/SaleVoidPersistenceTests.cs#L41), [SaleVoidPersistenceTests:111](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/SaleVoidPersistenceTests.cs#L111) | Anular venta multilote restaura consumo e historia mediante compensaciones. Fallo inyectado revierte la anulación. |
| TRA 01,02,03,04 | [CashTransferPersistenceTests:41](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashTransferPersistenceTests.cs#L41) | Despacho 50.1234 sin caja destino aún, lectura de pendientes por sede, dos auditorías, detalle recibido y desaparición de pendientes. Arqueos 50.8766 y 70.1234. TRA-01 conserva FAIL del botón en E2. |
| TRA 01,04 | [CashTransferConcurrencyTests:27](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashTransferConcurrencyTests.cs#L27), [CashTransferConcurrencyTests:82](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashTransferConcurrencyTests.cs#L82) | Reembolso y despacho compiten por el mismo efectivo. Dos despachos no lo sobregiran y la doble recepción tiene un ganador. |
| TRA 01,13 | [CashTransferRecoverabilityTests:28](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashTransferRecoverabilityTests.cs#L28), [CashTransferRecoverabilityTests:97](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashTransferRecoverabilityTests.cs#L97), [CashTransferRecoverabilityTests:123](../../../backend/tests/MediPOS.IntegrationTests/Modules/Cash/CashTransferRecoverabilityTests.cs#L123) | Misma clave y origen concilian un solo débito. Un fallo revierte constancia, ledger y auditoría. Se verifica propietario de caja y privacidad. |
| TRA 05 | [CommercialDirectoryPostgreSqlTests:199](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L199) | Bandeja acotada a origen o destino, sin filas del otro tenant. |
| TRA 06,12 | [RecoverableOperationPostgreSqlTests:92](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/RecoverableOperationPostgreSqlTests.cs#L92), [RecoverableOperationPostgreSqlTests:144](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/RecoverableOperationPostgreSqlTests.cs#L144) | La intención se vincula al destino y al original. Fallar antes de guardar constancia revierte la solicitud. |
| TRA 07,08,10,11 | [TransferPersistenceTests:46](../../../backend/tests/MediPOS.IntegrationTests/Modules/Transfers/TransferPersistenceTests.cs#L46), [TransferIsolationTests:28](../../../backend/tests/MediPOS.IntegrationTests/Modules/Transfers/TransferIsolationTests.cs#L28) | Detalle de transferencias multilote, aprobación y traspaso autorizado, recepción completa/parcial, linaje, saldos y auditoría. Acciones de origen/destino según rol. |
| TRA 09 | [TransferPersistenceTests:132](../../../backend/tests/MediPOS.IntegrationTests/Modules/Transfers/TransferPersistenceTests.cs#L132) | Cancelar solicitada/aprobada conserva motivo y evento único sin mover stock. |
| CAT 03 | [RecoverableOperationPostgreSqlTests:312](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/RecoverableOperationPostgreSqlTests.cs#L312) | La corrección de medicamento local usa versión bloqueada y conserva auditoría original y existencias. |
| CAT 06,07 | [CommercialDirectoryPostgreSqlTests:120](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L120) | Directorio del tenant y unidades del detalle. Producto ajeno devuelve vacío. Filtro de página se observó aparte en DOM. |
| CAT 08 | [ProductSearchIntegrationTests:19](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/ProductSearchIntegrationTests.cs#L19), [ProductSearchIntegrationTests:228](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/ProductSearchIntegrationTests.cs#L228) | Prioridad de coincidencias y bloques por disponibilidad, con lecturas de otras sedes limitadas al tenant. |
| CAT 09,10,11,12 | [CatalogFoundationTests:69](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/CatalogFoundationTests.cs#L69), [CatalogFoundationTests:211](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/CatalogFoundationTests.cs#L211) | Copia global y alta local, precio y estado persisten con auditoría tenant. Un fallo de auditoría revierte la mutación. |
| CAT 13,14 | [ProductUnitIntegrationTests:28](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/ProductUnitIntegrationTests.cs#L28), [ProductUnitIntegrationTests:158](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/ProductUnitIntegrationTests.cs#L158) | Cambio versionado de unidades, fracción decimal exacta, identidad retenida y una edición ganadora. |
| CAT 17,18 | [ProductImportIntegrationTests:24](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/ProductImportIntegrationTests.cs#L24), [RecoverableOperationPostgreSqlTests:281](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/RecoverableOperationPostgreSqlTests.cs#L281) | Importación mixta conserva resultados por fila, unidades válidas y resumen. Se conserva la referencia original al trabajo tras respuesta perdida. |
| CAT 19 | [InterruptedProductImportTests:32](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/InterruptedProductImportTests.cs#L32), [InterruptedProductImportTests:100](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/InterruptedProductImportTests.cs#L100), [InterruptedProductImportTests:135](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/InterruptedProductImportTests.cs#L135) | Trabajo activo bloquea recuperación. Repetición y concurrencia generan una auditoría, con guardas de rol, tenant y drenaje. |
| COM 01 | [CommercialDirectoryPostgreSqlTests:220](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L220) | Caducidad paginada y valoración por costo histórico limitadas a sede y horizonte. |
| COM 02 | [StockThresholdIsolationTests:20](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/StockThresholdIsolationTests.cs#L20), [StockThresholdIsolationTests:83](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/StockThresholdIsolationTests.cs#L83) | Actualizar respeta versión y audita antes/después. Fallo de auditoría revierte el mínimo. |
| COM 03,04,07,09 | [CommercialDirectoryPostgreSqlTests:120](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L120) | Stock 56.25, lotes acotados al producto, proveedor local y recepción por ID con dos líneas. Sede/tenant ajenos se excluyen. Sin acreditar descubrimiento sin referencia. |
| COM 05 | [InventoryPersistenceTests:27](../../../backend/tests/MediPOS.IntegrationTests/Modules/Inventory/InventoryPersistenceTests.cs#L27), [InventoryPersistenceTests:61](../../../backend/tests/MediPOS.IntegrationTests/Modules/Inventory/InventoryPersistenceTests.cs#L61), [InventoryPersistenceTests:85](../../../backend/tests/MediPOS.IntegrationTests/Modules/Inventory/InventoryPersistenceTests.cs#L85) | Ajuste firmado, saldo y auditoría atómicos. Dos decrementos de la última unidad producen un éxito. |
| COM 06,08,14 | [RecoverableOperationPostgreSqlTests:52](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/RecoverableOperationPostgreSqlTests.cs#L52), [RecoverableOperationPostgreSqlTests:247](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/RecoverableOperationPostgreSqlTests.cs#L247) | Acuse perdido conserva compra original, clave por instancia y controles de actor/sede. Las variantes supplier y purchase-draft conservan el acuse en un scope nuevo. |
| COM 10,11 | [PurchaseWorkflowIntegrationTests:34](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/PurchaseWorkflowIntegrationTests.cs#L34), [PurchaseWorkflowIntegrationTests:136](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/PurchaseWorkflowIntegrationTests.cs#L136), [PurchaseWorkflowIntegrationTests:170](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/PurchaseWorkflowIntegrationTests.cs#L170) | Reemplazo de líneas todo-o-nada y confirmación concurrente con dos lotes, dos movimientos y una auditoría. |
| COM 12 | [PurchaseWorkflowIntegrationTests:194](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/PurchaseWorkflowIntegrationTests.cs#L194) | Referencia exacta duplicada devuelve las dos compras del tenant y excluye la ajena. No cubre directorio sin referencia. |
| COM 15 | [InventoryQueriesTests:28](../../../backend/tests/MediPOS.IntegrationTests/Modules/Inventory/InventoryQueriesTests.cs#L28), [SaleCheckoutPersistenceTests:76](../../../backend/tests/MediPOS.IntegrationTests/Modules/SalesPos/SaleCheckoutPersistenceTests.cs#L76) | Plan FEFO en dos lotes, respeta vencimiento y sede, rechaza faltante. En confirmación descuenta en orden estable. |
| REP 01 | [CommercialDirectoryPostgreSqlTests:184](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L184) | Consulta de ajustes ausentes como Owner sin insertar configuración implícita. |
| REP 06 | [OwnerCommissionsReportIntegrationTests:22](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/OwnerCommissionsReportIntegrationTests.cs#L22), [OwnerCommissionsReportIntegrationTests:76](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/OwnerCommissionsReportIntegrationTests.cs#L76) | Importes y filtros se mantienen entre páginas. Personal operativo no lee las comisiones del equipo. |
| REP 07 | [OwnerOverviewPersistenceTests:27](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/OwnerOverviewPersistenceTests.cs#L27) | Periodos de confirmación/anulación y totales por medio de pago incluyen sedes vacías. |
| REP 08,10,11,12,13 | [OperationalReportsPersistenceTests:53](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/OperationalReportsPersistenceTests.cs#L53) | Dashboard neto 9, riesgo físico 8/vendible 5 y capital 21.1333. Se comprueban totales de caducidad y rotación contra datos comunes. |
| REP 09 | [OperationalReportsConsistencyTests:22](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/OperationalReportsConsistencyTests.cs#L22) | Consulta de ventas filtradas usa una instantánea mientras otra conexión anula la venta. |
| REP 14,16 | [ReportExportPersistenceTests:49](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/ReportExportPersistenceTests.cs#L49), [ReportExportPersistenceTests:142](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/ReportExportPersistenceTests.cs#L142) | Ambos formatos concuerdan con lecturas de PostgreSQL y se rechaza acceso de rol/sede ajenos. En REP-16 cubre exportación, sin descarga de navegador. |
| REP 15 | [CommissionPostingTests:29](../../../backend/tests/MediPOS.IntegrationTests/Modules/Commissions/CommissionPostingTests.cs#L29) | Comisión de venta multilínea conserva vendedor y se compensa en su totalidad al anular. |
| REP 17 | [ReplenishmentPersistenceTests:30](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/ReplenishmentPersistenceTests.cs#L30), [ReplenishmentPersistenceTests:83](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/ReplenishmentPersistenceTests.cs#L83), [ReplenishmentPersistenceTests:140](../../../backend/tests/MediPOS.IntegrationTests/Modules/Reporting/ReplenishmentPersistenceTests.cs#L140) | Consulta interna con mínimos por sede y unidades base, sin escrituras. Denegación a personal y consistencia al anular simultáneamente. |
| AVI 01 | [CommercialDirectoryPostgreSqlTests:248](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L248) | Consulta de metadatos excluye otra empresa y preserva snapshots. |
| AVI 02,03,04,06 | [PersistentNotificationsTests:30](../../../backend/tests/MediPOS.IntegrationTests/Modules/Notifications/PersistentNotificationsTests.cs#L30), [PersistentNotificationsTests:174](../../../backend/tests/MediPOS.IntegrationTests/Modules/Notifications/PersistentNotificationsTests.cs#L174), [PersistentNotificationsTests:257](../../../backend/tests/MediPOS.IntegrationTests/Modules/Notifications/PersistentNotificationsTests.cs#L257) | Dos ejecuciones de generación dejan un aviso por lote, con lecturas por membresía. Doble lectura registra una fila. Paginación y contador respetan sede. No acredita disparo del reloj del host. |
| ACC 01,19,20 | [CommercialDirectoryPostgreSqlTests:120](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L120) | Directorio de empleados contiene asignación/horario; sedes según membresía y entidades del tenant. |
| ACC 03 | [OwnerConcurrencyTests:21](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/OwnerConcurrencyTests.cs#L21), [OwnerConcurrencyTests:38](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/OwnerConcurrencyTests.cs#L38) | Desactivación serializa la decisión sobre el último Owner y conserva historial. |
| ACC 04,05 | [IdentityPersistenceTests:212](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/IdentityPersistenceTests.cs#L212), [IdentityPersistenceTests:241](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/IdentityPersistenceTests.cs#L241) | Reemplazar asignaciones y horarios conserva las relaciones. Un fallo revierte el reemplazo ejercitado. |
| ACC 08,09,11 | [EmployeeInvitationPersistenceTests:25](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/EmployeeInvitationPersistenceTests.cs#L25), [EmployeeInvitationPersistenceTests:89](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/EmployeeInvitationPersistenceTests.cs#L89) | Aceptación sin membresía, aprobación concurrente con una membresía y auditoría, rollback ante fallo. |
| ACC 10 | [EmployeeInvitationPersistenceTests:71](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/EmployeeInvitationPersistenceTests.cs#L71) | Tras revocar, el ticket falla y no crea membresía ni auditoría de aceptación. |
| ACC 17 | [CommercialDirectoryPostgreSqlTests:31](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L31), [CommercialDirectoryPostgreSqlTests:58](../../../backend/tests/MediPOS.IntegrationTests/Tenancy/CommercialDirectoryPostgreSqlTests.cs#L58) | Vacío sin membresía y directorio paginado de membresías activas propias. |
| ACC 18 | [OperationalAccessPersistenceTests:22](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/OperationalAccessPersistenceTests.cs#L22), [OperationalAccessPersistenceTests:69](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/OperationalAccessPersistenceTests.cs#L69) | Resolución por usuario, sede y horario. Licencia y membresía releídas tras cambios. |
| ACC 22,23 | [BranchesPersistenceTests:39](../../../backend/tests/MediPOS.IntegrationTests/Modules/Branches/BranchesPersistenceTests.cs#L39), [BranchesPersistenceTests:145](../../../backend/tests/MediPOS.IntegrationTests/Modules/Branches/BranchesPersistenceTests.cs#L145), [BranchesPersistenceTests:174](../../../backend/tests/MediPOS.IntegrationTests/Modules/Branches/BranchesPersistenceTests.cs#L174) | Entidad/sede conservan tenant. Crear sedes concurrentemente no supera el cupo de licencia. |
| ACC 24 | [RecoverableOperationPostgreSqlTests:247](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/RecoverableOperationPostgreSqlTests.cs#L247) | Recuperar la constancia requiere membresía, tenant, sede y autorización vigente. |
| ACC 27 | [InitialOwnerOnboardingPersistenceTests:44](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/InitialOwnerOnboardingPersistenceTests.cs#L44), [InitialOwnerOnboardingPersistenceTests:62](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/InitialOwnerOnboardingPersistenceTests.cs#L62) | Reclamo mediante identidad suministrada por fixture. Dos ingresos generan una membresía y el correo ajeno/no verificado no reclama. Pendiente callback OIDC real. |
| PLA 01,03,04,05,06 | [PlatformDirectoryPersistenceTests:28](../../../backend/tests/MediPOS.IntegrationTests/Modules/TenancyLicensing/PlatformDirectoryPersistenceTests.cs#L28) | Consultas con rol restringido devuelven categorías, página acotada, detalle y usuario registrado. Solo el operador original puede consultar la constancia. |
| PLA 07,08,09,14 | [InitialOwnerOnboardingPersistenceTests:26](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/InitialOwnerOnboardingPersistenceTests.cs#L26), [InitialOwnerOnboardingPersistenceTests:62](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/InitialOwnerOnboardingPersistenceTests.cs#L62), [InitialOwnerOnboardingPersistenceTests:76](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/InitialOwnerOnboardingPersistenceTests.cs#L76) | Alta con email deja destinatario pendiente sin membresía. Recuperación conserva licencia, cambio de destinatario o revocación condicionan el reclamo. |
| PLA 10,11,12,18 | [TenancyLicensingTests:67](../../../backend/tests/MediPOS.IntegrationTests/Modules/TenancyLicensing/TenancyLicensingTests.cs#L67), [PlatformAdministrationPersistenceTests:118](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/PlatformAdministrationPersistenceTests.cs#L118) | Renovar, suspender, reactivar y solicitar purga conservan historia por transición. La solicitud no elimina datos físicos. |
| PLA 13 | [TenantCreationIdempotencyPersistenceTests:39](../../../backend/tests/MediPOS.IntegrationTests/Modules/TenancyLicensing/TenantCreationIdempotencyPersistenceTests.cs#L39), [TenantCreationIdempotencyPersistenceTests:72](../../../backend/tests/MediPOS.IntegrationTests/Modules/TenancyLicensing/TenantCreationIdempotencyPersistenceTests.cs#L72), [TenantCreationIdempotencyPersistenceTests:138](../../../backend/tests/MediPOS.IntegrationTests/Modules/TenancyLicensing/TenantCreationIdempotencyPersistenceTests.cs#L138) | Admisión inicial, respuesta perdida y rollback: una creación y acuse original, rechazo de otra intención. |
| PLA 15 | [PlatformBootstrapOwnerPersistenceTests:33](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/PlatformBootstrapOwnerPersistenceTests.cs#L33), [PlatformBootstrapOwnerPersistenceTests:139](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/PlatformBootstrapOwnerPersistenceTests.cs#L139) | Dos autoridades compiten por un único primer Owner. Usuario inexistente no genera identidad. |
| INT 02 | [RuntimeReadinessPostgreSqlTests:18](../../../backend/tests/MediPOS.IntegrationTests/Observability/RuntimeReadinessPostgreSqlTests.cs#L18), [RuntimeReadinessPostgreSqlTests:34](../../../backend/tests/MediPOS.IntegrationTests/Observability/RuntimeReadinessPostgreSqlTests.cs#L34) | Sonda con runtime restringido y sin mutación; conexión privilegiada rechazada. Es la sonda, no todo el despliegue HTTP. |
| INT 04,05 | [OfflineSyncPersistenceTests:183](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSyncPersistenceTests.cs#L183), [OfflineSyncPersistenceTests:268](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSyncPersistenceTests.cs#L268) | Revocación conserva historia e impide reutilizar sesión. Una inscripción sin auditoría no puede confirmar. |
| INT 06 | [OfflineSyncBatchPersistenceTests:20](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSyncBatchPersistenceTests.cs#L20), [OfflineSyncBatchPersistenceTests:56](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSyncBatchPersistenceTests.cs#L56) | Repetir lote conserva una identidad por UUID, mismo stock y resultado terminal tras nueva instancia. |
| INT 07,08 | [OfflineSalePostingTests:61](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSalePostingTests.cs#L61), [OfflineSaleSecurityTests:120](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSaleSecurityTests.cs#L120) | Contención por la última unidad deja un conflicto reconocible. Resolver revalida Owner y la repetición distinta no reescribe el caso. |
| INT 09,10 | [BranchCatalogProvisioningTests:17](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/BranchCatalogProvisioningTests.cs#L17), [BranchCatalogMutationTests:68](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/BranchCatalogMutationTests.cs#L68) | Snapshot y cursor resisten altas concurrentes. Un rollback omite deltas fantasma. |
| INT 12 | [OfflineSalePostingTests:30](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSalePostingTests.cs#L30), [OfflineSalePostingTests:173](../../../backend/tests/MediPOS.IntegrationTests/Modules/OfflineSync/OfflineSalePostingTests.cs#L173) | Venta offline mixta y FEFO con acuse perdido. Un reenvío tras commit conserva los mismos registros financieros. Cola y reentrada PWA real pendientes. |
| INT 13 | [OfficialRefreshPersistenceTests:91](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/OfficialRefresh/OfficialRefreshPersistenceTests.cs#L91), [OfficialRefreshPersistenceTests:137](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/OfficialRefresh/OfficialRefreshPersistenceTests.cs#L137) | Refresco compatible conserva ID, checksum e historia; cambio crítico no publica. Fixture de catálogo, sin carga externa. |
| INT 14 | [SupplierUblIntegrationTests:55](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/Ubl/SupplierUblIntegrationTests.cs#L55), [SupplierUblIntegrationTests:78](../../../backend/tests/MediPOS.IntegrationTests/Modules/Purchasing/Ubl/SupplierUblIntegrationTests.cs#L78) | XML sintético preservado y revisión humana produce un borrador, sin entrada de stock. |
| INT 15 | [ElectronicDocumentPersistenceTests:105](../../../backend/tests/MediPOS.IntegrationTests/Modules/ElectronicDocuments/ElectronicDocumentPersistenceTests.cs#L105), [ElectronicDocumentPersistenceTests:143](../../../backend/tests/MediPOS.IntegrationTests/Modules/ElectronicDocuments/ElectronicDocumentPersistenceTests.cs#L143) | Trabajo recuperable antes de enviar, timeout posterior incierto y proveedor deshabilitado conserva pendiente. Sin resultado fiscal real. |
| INT 17 | [RecoveryPostgreSqlTests:124](../../../backend/tests/MediPOS.IntegrationTests/Recovery/RecoveryPostgreSqlTests.cs#L124), [RecoveryPostgreSqlTests:159](../../../backend/tests/MediPOS.IntegrationTests/Recovery/RecoveryPostgreSqlTests.cs#L159), [RecoveryPostgreSqlTests:211](../../../backend/tests/MediPOS.IntegrationTests/Recovery/RecoveryPostgreSqlTests.cs#L211) | Comprobaciones sobre BD íntegra y dañada, sonda runtime y datos preservados. No acredita ensayo operativo completo de backup/restauración. |
| ACC 02 | [TenantCommercialContractTests:142](../../../backend/tests/MediPOS.UnitTests/Api/TenantCommercialContractTests.cs#L142) | HTTP en host de prueba: alta arbitraria responde 409 membership.invitation_required y la colección sigue vacía. |
| ACC 12 | [AuthenticationRateLimitHttpTests:24](../../../backend/tests/MediPOS.UnitTests/Api/AuthenticationRateLimitHttpTests.cs#L24) | Host de prueba: GET de CSRF 200 dentro de cuota y 429 al excederla. El límite no prueba cookies en Chrome. |
| INT 01 | [AuthenticationRateLimitHttpTests:117](../../../backend/tests/MediPOS.UnitTests/Api/AuthenticationRateLimitHttpTests.cs#L117) | GET /health obtiene 200 aun con cuota de autenticación agotada. Liveness del host de prueba. |
| ACC-06 | [EmployeeInvitationPersistenceTests:89](../../../backend/tests/MediPOS.IntegrationTests/Modules/IdentityAccess/EmployeeInvitationPersistenceTests.cs#L89) | E3 · Tras fallo de aprobación, la lectura por ID devuelve accepted_pending_approval y la misma versión. |
| PLA-16 | [CatalogFoundationTests:34](../../../backend/tests/MediPOS.IntegrationTests/Modules/Catalog/CatalogFoundationTests.cs#L34) | E3 · El fixture usa CreateCategoryHandler y verifica la fila global por ID. Quedan guardas HTTP de alta por verificar en recorrido integrado. |
| REP-02 REP-04 REP-05 | [CommissionPostingTests:29](../../../backend/tests/MediPOS.IntegrationTests/Modules/Commissions/CommissionPostingTests.cs#L29) | E3 · Cambio de regla, desactivación y apagado desde el handler conservan los earned históricos y sus importes al revertir. No certifica el formulario de reglas. |
| ACC-13 ACC-14 | [AuthenticationRateLimitHttpTests:38](../../../backend/tests/MediPOS.UnitTests/Api/AuthenticationRateLimitHttpTests.cs#L38) | E2 · Proveedor de prueba: desafío con code y S256, callback inválido rechazado y retorno válido con PKCE verificado. OAuth externo excluido. |
| CAT-01 CAT-02 | [TenantCommercialContractTests:34](../../../backend/tests/MediPOS.UnitTests/Api/TenantCommercialContractTests.cs#L34) | E2 · Ambas rutas operativas registradas y 401 sin sesión. Quedan los resultados positivos por categoría en una sede real aislada. |
| INT-03 | [TenantSyncHttpTests:19](../../../backend/tests/MediPOS.UnitTests/Api/TenantSyncHttpTests.cs#L19) | E2 · GET del directorio por sede devuelve el dispositivo registrado en el host con dobles. |
| CAT-15 | [TenantApiHttpTests:68](../../../backend/tests/MediPOS.UnitTests/Api/TenantApiHttpTests.cs#L68) | E2 · PUT heredado con cambio devuelve 409 catalog.units_legacy_write_blocked. El no-op compatible se distingue del PUT versionado. |

**F-001.** En la teoría de cierre se comprueban fila closed, esperado, contado, diferencia, actor/fecha, una auditoría, igualdad con arqueo por ID y ausencia en activas. La teoría usa contado 100.1234; no contiene el recorrido exacto 100 → 10 sin movimientos. RUN-07 sí ejercitó el recorrido en DOM con respuesta simulada. Faltan la fila y auditoría del caso exacto aislado, y Chrome tras perder la URL. La ausencia en activas coincide con su contrato. La causa del incidente DEV sigue indeterminada.

**F-002.** El préstamo y su recepción tienen E3 en ambas sedes. El saldo de cierre de origen incorpora el efectivo neto y el préstamo; el destino recibe el importe una vez. Las carreras compiten por el saldo bajo candado. No se ha identificado una aserción HTTP real sobre el JSON de estado abierto con este fixture. RUN-02 muestra que la UI con esperado nulo emite cero POST. Por eso UC-TRA-01 alcanza E3 en el backend y conserva FAIL comercial reproducido a E2. El GET de UC-CAJ-04 sigue con evidencia previa.

**Resultados acotados.** COM-15, REP-15 y REP-17 alcanzan su objetivo de dominio/consulta interna en datos persistidos. PLA-13 acredita el contrato heredado sin pantalla propia; ACC-02 acredita el rechazo HTTP de la ruta heredada e INT-01 liveness. CAT-20 conserva su PASS local. ACC-12 tiene HTTP ejercitado; falta verificar emisión/uso en el navegador aislado. INT-16 continúa NOT_RUN en su frontera de arranque; registrar el servicio en DI no ejercita la conexión del host. CAT-22 conserva N/A, borrado físico fuera del producto.

**Cobertura vigente, 155/155 UC, nueve familias, doce escenarios acumulativos.** 3 E1, 34 E2, 118 E3. 133 BLOCKED, 1 FAIL, 1 N/A, 1 NOT_RUN, 19 PASS. PASS adicionales por objetivo acotado: CAJ-02/03 (apertura y actual por membresía), TRA-02/03 (pendientes y detalle recibido), COM-02/05 (versionado y ajuste atómico), ACC-03 (último Owner), AVI-03/04 (conteo y lectura personal), REP-06 (reporte, filtros y negativa), PLA-06/15 (constancia del operador y bootstrap histórico). Cada PASS se limita al escenario de las filas anteriores junto con la caracterización previa aplicable. Los pasos UI que solo tienen runner agregado con un fallo innominado no ganan evidencia por este run. Para los UC bloqueados, el límite específico se conserva en SC-01–12, en las filas anteriores y en los lotes de [aceptación](ROADMAP.md). El gate RFA2 sigue parcial por las dos recetas exactas y por B-02. Los cortes que siguen son históricos.

### Qué falta por familia

| Familia | UC | E1 / E2 / E3 / E4 | PASS / FAIL / BLOCKED / NOT_RUN / N/A | Frontera aún abierta |
|---|---:|---|---|---|
| CAJ | 18 | 0 / 7 / 11 / 0 | 2 / 0 / 16 / 0 / 0 | Acuse HTTP y consulta de la misma caja tras reentrada, cierre exacto sin movimientos y observación del estado abierto. En POS faltan recarga de la intención, impresión y sesión real de navegador. |
| CAT | 22 | 1 / 8 / 13 / 0 | 1 / 0 / 20 / 0 / 1 | Quedan surtido/categorías de sede autorizada, edición después de un conflicto, recuperación del importador en la pantalla y visibilidad por rol. CAT-22 carece de conducta ejecutable. |
| COM | 15 | 0 / 1 / 14 / 0 | 3 / 0 / 12 / 0 / 0 | Ver recepción sin referencia tras perder la URL y conservar líneas locales. En stock/lotes medir coste de nombres con transporte real. La persistencia de ajustes y de lotes sí fue observada. |
| TRA | 13 | 0 / 0 / 13 / 0 | 2 / 1 / 10 / 0 / 0 | La recepción y el saldo se ejercitaron por aplicación. Falta el GET abierto y el recorrido UI de despacho, reconsulta del original al perder el acuse y recepción desde la otra sede sin duplicar. |
| REP | 17 | 0 / 1 / 16 / 0 | 3 / 0 / 14 / 0 / 0 | Falta contrastar los datos que presenta React y el archivo descargado con una misma selección de sede/rango real; configuración y lista de reglas requieren alcance y versión en ese flujo. |
| AVI | 7 | 1 / 1 / 5 / 0 | 2 / 0 / 5 / 0 / 0 | Comprobar abrir el drawer, recuperación tras acuse perdido y actualización del contador en una sesión real. AVI-06 tiene generador y deduplicación con BD, sin prueba del disparo en el host. |
| ACC | 27 | 0 / 10 / 17 / 0 | 2 / 0 / 25 / 0 / 0 | Pendientes reentrada con identidad cambiada, selección de sede, expiración y revocación durante la sesión, más el salto desde el callback. La membresía del reclamo y el límite de sede sí tienen efectos E3. |
| PLA | 18 | 0 / 2 / 16 / 0 | 3 / 0 / 15 / 0 / 0 | Pendientes admisión y roles en la consola real, regreso tras refresco fallido, cambio/revocación de destinatario en UI y navegación bajo 429. Solicitud interna de purga no acredita borrado. |
| INT | 18 | 1 / 4 / 13 / 0 | 1 / 0 / 16 / 1 / 0 | Cola y caché PWA en navegador real, aceptación del acuse tras reconexión y ejercicio operativo de restore. INT-16 no se arrancó. No usar una respuesta de fixture para certificar CPE ni un servicio externo. |

## Corte anterior · continuación 02B · `5d38898`

HEAD coincide con `5d3889806e11fea23a3ba19402c22c15635a1301`. La comparación con `2c54e1f7` solo contiene documentos, por lo que se conserva RUN-01–08. El run de PostgreSQL iniciado por el operador queda **PENDIENTE DE EVIDENCIA**. El encargo no incluye enlace ni resumen. Se solicitó URL, attempt, SHA, resultados de pasos, versión SQL real, totales y líneas `SUITE`. Se verificó una vez la falta de Docker en PATH y en la ubicación estándar. B-01 y B-02 siguen vigentes.

**RUN-09 · SC-06 / F-005.** `vitest run Rfa2bScope --reporter=json --outputFile="$result/f005.json"` desde copia temporal con dependencias locales, Node 24.18.1 y jsdom con doble HTTP. **1 PASS, 0 FAIL, 0 SKIP**. Reporte SHA-256 `C28EF4E14542CA904C442ACBB8A84BDCD7AA5538D95E436E127F2B9D1258C2CE`. Para tres productos distintos: **3 GET de detalle en frío, 0 adicionales** al pasar de Existencias a Lotes con caché vigente; **3 nuevos** al cambiar de sede dentro del mismo tenant. Sin etiquetas de la sede anterior ni mutaciones. Permanece E2 y no mide latencia o tráfico real. [Reproducción](evidence/rfa2-dom.md#sc-06--tres-productos-y-cambio-de-sede-02b).

### Aserciones localizadas para cotejar con el run

La columna de alcance describe el código de la prueba. Queda pendiente asociarlo a ejecución real. Un `SUITE` completo en PASS puede respaldar los métodos cotejados si coincide SHA, se verifica PostgreSQL 18 real y el paso de integración no se abortó. Para clases mixtas hace falta evidencia del método relevante y su fila o variante.

| Caso | Candidato de integración | Alcance y hueco |
|---|---|---|
| F-001 / UC-CAJ-05/06/07 | `CashClosePersistenceTests.cs:53–102`, `:137–174` | Confirma cierre por handler, fila, actor/fecha y auditoría, exclusión de activas, arqueo por ID y rollback ante fallo. Usa contado `100.1234` en la prueba parametrizada, incluso en la fila `null`. Caso análogo, no reproducción exacta de 100→10 sin movimientos. |
| F-001 / UC-CAJ-02/03/06 | `CashSessionPersistenceTests.cs:48–99,134–148`; `CashCloseConcurrencyTests.cs:27–58`; `CashCloseIsolationTests.cs:28–55,59–78` | Apertura/membresía/auditoría, consulta de abierta y ausencia de históricas, doble cierre con un ganador y una auditoría, negativa y RLS. Lecturas por aplicación/EF; el descubrimiento con URL limpia y el acuse HTTP real siguen pendientes. |
| F-002 / UC-TRA-01–04 | `CashTransferPersistenceTests.cs:39–84,105–127`; `CashTransferRecoverabilityTests`, `CashTransferConcurrencyTests`, `CashTransferIsolationTests` | El método de alto riesgo prueba importe `50.1234`, esperado origen `50.8766` y destino `70.1234`, trámite en tránsito, recepción y auditorías. Cotejar las demás clases por constancia, bloqueo y alcance. La prueba análoga no observa el JSON del GET de estado `open`. El FAIL E2 del botón se conserva. |

**NOT_RUN revisados.** `ACC-02` tiene aserción HTTP con doble en `TenantCommercialContractTests.cs:142–146`, `ACC-12` e `INT-01` en `AuthenticationRateLimitHttpTests.cs:23,116–117`, e `INT-16` en `LocalDevelopmentPlatformTests.cs:17–31`. Esta última verifica el registro del chequeo sin iniciar DEV, por lo que no acredita su conexión. Conservar estado hasta acreditar ejecución de esas pruebas. F-006 conserva fallos y rechecks de RUN-03/05.

**B-02, receta.** Con PostgreSQL efímero acreditado, usar build identificado de SPA/API en loopback separado, autenticación sintética por un mecanismo de tests existente y perfil de navegador limpio. Confirmar que API, workers y navegador no alcanzan DEV, OAuth real ni servicios externos. Crear datos sintéticos mediante fixture, conservar los ID de Caja/Sencillo y comparar acuse, fila, auditoría, activas y reentrada por URL. Para F-002 capturar el GET `open` real, observar el estado del botón y contar POST. La inspección focalizada no acreditó esa composición completa con navegador en este runner.

## Evidencia acumulada de RUN-01–08

Baseline `2c54e1f71aa6f66a67190d37eacda6ada71f4b0f`, rama `ci/postgres-diagnostics-8bc6b4c`, 26/11/2026 Lima. `git diff --stat <baseline>` vacío al inicio. Dos documentos del encargo sin rastrear preservados. Windows, Node 24.18.1, npm 11.16.0, Vitest 5.0.4 y SDK .NET 10.0.401. Frontend cargado desde fuentes de ese checkout, con dependencias locales y jsdom en `https://medipos.test/`. Los participantes y datos son sintéticos. E2 de UI mide comportamiento y solicitudes interceptadas por dobles HTTP. Los resultados de runner están separados de los veredictos de caso en [MATRIX](MATRIX.csv).

## Aislamiento y límites

- **B-01 · E3 BLOCKED.** Docker no está disponible en PATH y no existe un destino aislado acreditado. `PostgreSqlFixture.cs:41–62` crea contenedor propio `postgres:18-alpine`, ejecuta las migraciones sobre él y crea runtime efímero `NOSUPERUSER NOBYPASSRLS`. No se inició fixture. ID de contenedor, versión SQL, migraciones aplicadas y rol efectivo quedan sin verificar. DEV, LAB, QA y producción se excluyeron.
- **B-02 · E4 BLOCKED.** Falta composición API + DB sintética aislada y autenticación de pruebas para navegador. jsdom, navegación por MemoryRouter y recarga simulada no son Chrome. Estado de DEV servido y esquema operativo NO_DETERMINADO.
- **B-03 · Servicios externos excluidos.** OIDC real, CPE y tráfico fiscal/proveedores no se ejecutaron. CPE conserva su estado configuracional desactivado; los casos de SDK/parser o transporte local se distinguen de una integración externa.

## Ejecuciones

`$result` representa la carpeta temporal del runner. Los JSON/TRX son artefactos privados no versionados. Las huellas corresponden al reporte emitido, que incluye metadatos del runner.

| RUN | Comando de selección y salida | PASS / FAIL / SKIP | Reporte SHA-256 |
|---|---|---:|---|
| RUN-01 | Desde frontend, `npm.cmd run test -- src/features/cash/CashPage.test.tsx --reporter=json --outputFile="$result/cash.json"` | 12 / 0 / 0 | `D19E552F080EDE9B8A49D949D98D35BE88CF199FF0D8CB07E62114385358187F` |
| RUN-02 | Copia aislada, `vitest run src/features/transfers/CashTransfersPage.test.tsx src/features/transfers/Rfa2CashContract.test.tsx --reporter=json --outputFile="$result/cash-transfer.json"` | 15 / 0 / 0 | `3464DC47003A304A89E54B02E71C0C775CD6D6CDA8E278CC9FEB4C81A00287D1` |
| RUN-03 | Desde frontend, `npm.cmd run test -- @paths --reporter=json --outputFile="$result/front-lotes.json"`. Archivos en tabla siguiente. Duración de comando 71,2 s. | 258 / 2 / 0 | `F9A8B8014F973EE86EEE1C173168CAC4C57F7373E5B6832FB09DE98E26C07EEB` |
| RUN-04 | Copia aislada, `vitest run Rfa2Finding --reporter=json --outputFile="$result/findings.json"` | 3 / 0 / 0 | `B4F9443CFD5A7CD35F3F36E01DC64CEEA87FC1EEA21BEAA6C469DF49AEC46136` |
| RUN-05 | `npm.cmd run test -- src/features/platform/PlatformPage.test.tsx src/features/transfers/TransfersPage.test.tsx --maxWorkers=1 -t 'navigates all six areas\|does not infer source authority' --reporter=json --outputFile="$result/recheck.json"` | 2 / 0 / 0 seleccionados, 42 excluidos por filtro | `D5F36BF350C9313DD7B83C8D9AA131DE638EEEF61D779AA9F894E3C92B643AEB` |
| RUN-06 | `npm.cmd run test -- src/features/employees/invitations.test.tsx src/features/employees/invitations.api.test.ts tests/pwa.test.ts --reporter=json --outputFile="$result/aux.json"` | 15 / 0 / 0 | `63DB0E94E4BD9355FDC8EF07FDFB12630EE39FFF2F2DD1B5B05CB08EE298F3C3` |
| RUN-07 | Copia aislada, `vitest run Rfa2CashReentry --reporter=json --outputFile="$result/cash-reentry-recheck.json"` | 1 / 0 / 0 | `2D0AD8423AD93436CEC9E292CC2765FCEEC53F16D1F9957F525B4BDA31D9E970` |
| RUN-08 | xUnit v3 en proceso, filtro .NET de abajo, desde binario compilado con salida segregada. Tiempo de runner 0,673 s. | 688 / 0 / 0 | `67BFBA0867B323BA1F46DB6800907F36909297D1580C41AF8E64DC8047421D28` |

**.NET.** El build estándar no pudo copiar las DLL ocupadas bajo `MediPOS.Api/bin` (MSB3021/MSB3027). La compilación con `-p:BaseOutputPath=obj/rfa2-bin/ -m:1 --disable-build-servers --no-restore` produjo `MediPOS.UnitTests.dll` SHA-256 `5AA06912DC563AD3340ADECEA9788FF9ADF62AB22AB3E3F580AED532033CCEC5`. VSTest abortó al no conectar con `testhost` en 90 s, sin resultados de prueba. Se reutilizó ese binario con el runner oficial en proceso, sin repetir la compilación. Se seleccionaron pruebas de dominio/aplicación, sin arranque de PostgreSQL ni servicios. Runtime 10.0.12, xUnit 4.0.1.

```powershell
$f = 'FullyQualifiedName~Modules.Cash|FullyQualifiedName~Modules.SalesPos|FullyQualifiedName~PurchasingWorkflowTests|FullyQualifiedName~PurchasingAuthorizationTests|FullyQualifiedName~AdjustStockTests|FullyQualifiedName~TransferUseCaseTests|FullyQualifiedName~CommissionConfigurationUseCaseTests|FullyQualifiedName~ReplenishmentAuthorizationTests|FullyQualifiedName~ExpirationJobTests|FullyQualifiedName~OperationalAccessTests|FullyQualifiedName~EmployeeInvitationApplicationTests|FullyQualifiedName~InitialOwnerOnboardingTests|FullyQualifiedName~OfflineSaleTests|FullyQualifiedName~SupplierUblStructureTests|FullyQualifiedName~SearchProductsTests'
dotnet tests/MediPOS.UnitTests/obj/rfa2-bin/Debug/net10.0/MediPOS.UnitTests.dll -filterVSTest $f -result-xml "$result/domain-xunit.xml"
```

RUN-07 se compiló tras corregir en la copia temporal el recorte del preámbulo: el primer intento abortó antes de ejecutar el caso. Totales adjudicados de runner: **306 PASS, 2 FAIL, 0 SKIP en Vitest**, incluidos ambos rechecks. **688 PASS, 0 FAIL, 0 SKIP en xUnit**. Los 42 casos excluidos en RUN-05 se ejecutaron en RUN-03 y no se cuentan como skips de la selección.

RUN-03 seleccionó los siguientes nombres exactos mediante `rg --files src`. RUN-04 y RUN-02 reutilizan la misma copia de fuentes, con [recetas reproducibles](evidence/rfa2-dom.md). La primera invocación de RUN-02 quedó antes del runner por redirección de archivos a un temporal inexistente. Se corrigió la ubicación y se creó la carpeta explícitamente.

| Grupo | Archivos de RUN-03 (sufijo `.test.tsx`) | PASS / FAIL |
|---|---|---:|
| POS | PosPage | 42 / 0 |
| Catálogo | ProductsPage, ImportPage | 35 / 0 |
| Compras / inventario | PurchasesPage, InventoryPage | 44 / 0 |
| Transferencias | TransfersPage | 15 / 1 |
| Reportes y comisiones | ReportsPage, CommissionsPage | 21 / 0 |
| Avisos y auditoría | NotificationsPage, AuditPage | 15 / 0 |
| Acceso | EntryRouter, TenantOnboardingPage, EmployeesPage | 54 / 0 |
| Plataforma | PlatformPage | 27 / 1 |
| Contingencia | ContingencyPage, WorkspaceOutboxSync | 5 / 0 |

## Escenarios y fronteras

Los escenarios se agrupan por recorrido. Un PASS parcial E2 permite registrar el nivel alcanzado para la acción ejercitada. La matriz conserva BLOCKED cuando B-01 o B-02 impide acreditar una frontera comercial esencial. Las filas E1 sin prueba dedicada retienen referencias estáticas. Las columnas vacías de pruebas o requisitos significan asociación individual no acreditada, no ausencia demostrada. Rutas auxiliares de hosting y health se evalúan como operación técnica.

| Escenario y casos | Esperado y observado | Veredicto / límite |
|---|---|---|
| SC-01 · Caja · F-001, CAJ-02–07/16–17 | FR-CASH-002/003/005. Abrir 100 sin movimientos, cerrar 10, esperado 100 y diferencia −90. RUN-07 envió un POST con 10, mostró faltante 90 del acuse simulado y distinguió URL limpia (activas vacías) de dirección original (recuperación por GET, cero reenvíos). RUN-01 cubrió 401/403/404/429/503 y rechazo de otro ámbito. | E2 parcial. Secuencia real, fila cerrada, auditoría, activas y reentrada real BLOCKED por B-01/B-02. Incidente DEV sin reproducción. |
| SC-02 · Sencillo · F-002, TRA-01–04/13, CAJ-04 | FR-CASH-004. Con saldo inicial 10, destino permitido y envío 1,0001, el shape de caja abierta que proyecta el código devuelve esperado null. RUN-02 caracteriza botón deshabilitado y cero POST. El doble heredado devuelve 10 y permite un único despacho; también verifica recepción simulada y recuperación de la intención. | **FAIL comercial en despacho E2**. E3 del GET, custodia/ledger y E4 BLOCKED. El test de caracterización pasa al observar el bloqueo. |
| SC-03 · POS · CAJ-01/08–15/18, CAT-01/02/08 | FR-POS. RUN-03 ejercita borrador, cantidades/presentaciones, recuperación, checkout, pago mixto y ticket o anulación con respuestas simuladas. | E2 parcial. Stock FEFO, pagos, comisiones, reversión, duplicación concurrente y cierre real BLOCKED. |
| SC-04 · Catálogo · F-003, CAT-03–07/09–14/16–21 | FR-CAT-001/006. RUN-04: producto en fila 51 ausente con filtro de página 1, visible tras ir a página 2, con uno y luego dos GET de lista. RUN-03 incluye revisión/versionado y recuperación de altas e importación. | E2 PASS para filtro de página (UC-CAT-20); alcance declarado. Mutaciones, Excel parcial y auditoría real BLOCKED. |
| SC-05 · Compras · F-004, COM-06–14 | Una recepción sin referencia queda fuera de búsqueda por referencia y es accesible con ID original. RUN-04 verifica ambas lecturas y cero escrituras. RUN-03 cubre recepción, revisión, respuesta perdida y referencia repetida sin tomarla como constancia. | E2 PASS parcial. Confirmación, rollback, recuperación persistida e inventario real BLOCKED. |
| SC-06 · Inventario · F-005, COM-01–05/15 | RUN-04 observa un GET de detalle en caché fría y el mismo total tras abrir Lotes para el mismo producto dentro de la ventana. RUN-03 cubre exactitud de ajuste, costo visible por rol y caché/scope. | E2 PASS parcial. Sin medir página multi-ID en red real, latencia ni reentrada de navegador. Efecto de movimientos y FEFO real BLOCKED. |
| SC-07 · Mercadería · TRA-05–12 | RUN-03 caracteriza solicitud, aprobación, lotes, recepción parcial y recuperación por clave. La aserción inmediata del GET de acceso de origen falló en el lote y pasó en RUN-05. | E2 parcial e intermitencia del test. Custodia, idempotencia persistida, concurrencia y aislamiento BLOCKED. |
| SC-08 · Reportes y comisiones · REP-01–17 | RUN-03 cubre métricas decimales, alcance de filtros, exportación interceptada, versión/estado de reglas, negativas y lecturas. | E2 parcial. Agregados contra ledger, reversión y reposición SQL BLOCKED. |
| SC-09 · Avisos/auditoría · AVI-01–07 | RUN-03 verifica contador, lectura ambigua y cambio de membresía; auditoría niega roles y oculta contenido de snapshots. | E2 parcial. Job, deduplicación e inmutabilidad real BLOCKED. |
| SC-10 · Ingreso, estructura y personal · ACC-01–27 | RUN-03 verifica admisión, denegaciones, 429/503, entidad/sede y recuperación, edición de personal y permiso por rol. RUN-06 cubre la invitación por clave, la aceptación desde sesión con fragmento removido, aprobación versionada sin userId del cliente, negativas y pérdida de respuesta. El primer Owner por Gmail exige vinculación autenticada y persistida. | E2 parcial. Google externo B-03; último Owner concurrente, reclamo, consentimiento y aislamiento real BLOCKED. |
| SC-11 · Plataforma · PLA-01–18 | RUN-03 verifica negativa de admisión, alta por correo/claves, respuesta confirmada seguida de un fallo de refresco, cambios auditables simulados y navegación. Faltó la proyección del destinatario dentro del tiempo del test de seis áreas, con lectura en curso; RUN-05 pasó. | E2 parcial e intermitencia del test. Sin persistencia ni autoridad demostradas en entorno real. |
| SC-12 · Contingencia e integraciones · INT-01–18 | RUN-03 verifica cola provisional con IndexedDB de prueba y conservación de ámbito al navegar y cambiar sucursal. RUN-06 verifica que el service worker generado excluye APIs privadas, auth, POST y otros orígenes de su caché. UBL, DIGEMID, Recovery, health y CPE conservan sus límites de exposición en las fichas. | E2 parcial. Posting/acuse PostgreSQL, PWA real y restauración BLOCKED. Sin llamadas externas. |

**Clasificación sin ejecución dedicada.** `CAT-22` es N/A porque el borrado físico no está expuesto como acción operativa. `ACC-02`, `ACC-12`, `INT-01` e `INT-16` conservan NOT_RUN para sus respuestas o composición específica. Las operaciones internas restantes y las integraciones deshabilitadas conservan su clasificación de alcance. Una prueba de bloqueo fail-closed o integración requiere el entorno correspondiente y no autoriza activar CPE.

## Reanudación E3 y E4

### Aserciones de aplicación y dominio en RUN-08

- SC-01/02/03: `CashCloseUseCaseTests`, `CashReconciliationDomainTests`, `CashTransferUseCaseTests`, `ConfirmSaleUseCaseTests`, `VoidSaleUseCaseTests` e `InternalTicketTests` ejercitan diferencia física, exclusión de medios digitales, autorización revalidada, despacho según pagos/reversiones/transferencias, negativos, FEFO, compensaciones y errores de posting. Los stores y transacciones son dobles y no prueban atomicidad SQL.
- SC-04/05/06/07/08: `SearchProductsTests`, `PurchasingWorkflowTests`, `PurchasingAuthorizationTests`, `AdjustStockTests`, `TransferUseCaseTests`, `CommissionConfigurationUseCaseTests` y `ReplenishmentAuthorizationTests` ejercitan validaciones, ausencia de efectos ante rechazo, historia, concurrencia reportada por el store y ámbito Owner de reposición. No hay persistencia real en este grupo.
- SC-09/10/11/12: `ExpirationJobTests`, `OperationalAccessTests`, `EmployeeInvitationApplicationTests`, `InitialOwnerOnboardingTests`, `OfflineSaleTests` y `SupplierUblStructureTests` ejercitan job, negativas por contexto, invitación y reclamo, reconciliación contable offline y análisis de XML sintético. El backoffice, RLS e integración real con proveedor permanecen fuera de esa evidencia.

### Secuencia prevista antes de recibir RUN-10 (histórica)

1. En runner autorizado con Docker local, confirmar el contenedor propio y el rol/versión por consulta de prueba, sin mostrar connection strings. Ejecutar desde `backend/` el piloto del fixture: `dotnet test tests/MediPOS.IntegrationTests --filter "FullyQualifiedName~CashClosePersistenceTests|FullyQualifiedName~CashSessionPersistenceTests|FullyQualifiedName~CashCloseIsolationTests|FullyQualifiedName~CashTransferPersistenceTests|FullyQualifiedName~CashTransferConcurrencyTests|FullyQualifiedName~CashTransferRecoverabilityTests" --logger "trx;LogFileName=rfa2-postgres-cash.trx" --results-directory "$result"`.
2. En el mismo destino efímero, caracterizar el hueco 100→10 exacto en copia temporal. Conservar ID sintético y contrastar acuse, caja y auditoría en DB, lista activa, GET por ID, alcance y ausencia de duplicados. Probar aparte que GET open informa esperado null y que despacho válido calcula saldo desde el ledger.
3. En E4, levantar exclusivamente app y perfil sintético aislados. Completar reentrada con URL original y limpia, probar Sencillo con la respuesta de la API real y contar GET de F-005 en página con varios IDs y cambio de scope. Después ejecutar los lotes PostgreSQL restantes de §4. La aceptación de pruebas externas requiere evidencia nueva.

## RUN-49

[B-02 #46562147538](https://github.com/saintdeyb321/MediPOS/actions/runs/46562147538), SHA `837a8925b3a04530a5197d3b90c8716273ebb750`. Legacy, direct, pricing, opening y access PASS. PWA FAIL: shell y aislamiento alcanzados, con negativa HTTP 401; `PWA_POS_SEED` y `PWA_POS_SESSION` iniciados, `PWA_POS_SESSION FAIL ASSERT`. Build PWA `c094326c6011e8cfa22c8923f2038b3118a7cae8b7029d9116b910add91f20a8`. La etapa agrupa navegación, activación/control del worker e inicio de sesión. La salida no identifica cuál aserción falló ni muestra estado HTTP de sesión. Las variantes POS/E4 no quedan acreditadas. Sin causa demostrada, no se cambia el producto por este resultado.

B-02 #46527692094 sobre `36fb6f4`: cinco modos PASS y `PWA_POS_PREPARE FAIL ASSERT`. Backend #46518361856, 4361/4361, pertenece a `69aa72a`. Estos resultados no certifican el árbol actual.

MB04 local sobre la base RUN-49. RED: el dashboard anterior no distinguía el total de la página y refresh admitía recuperar la constancia con una segunda fila del mismo contenido. GREEN: 29 Vitest de plataforma, 156 pruebas .NET de licencia/import/curación/refresh y 133 pruebas HTTPS de plataforma con dobles de identidad y persistencia, todas PASS, cero FAIL/SKIP. Build de solución y frontend, ESLint y formato focalizado .NET 10.0.401 PASS. El build de Vite advierte sobre el tamaño del paquete. El primer intento HTTPS dentro del sandbox fue impedido por el socket de loopback; la ejecución autorizada usa el host de pruebas efímero. Regresiones PostgreSQL de filtro anterior a paginación, duplicados de staging y replay de publicación compiladas, NOT_RUN sin Docker. Ninguna fuente oficial externa ni base operativa se usaron. L3 y E4 del candidato quedan pendientes.

## RUN-50

Candidato local MB04 sobre `5cd2f8a741cf91482c28e9c4e327d0f7cd052355`, sin atribuir checks a SHA publicados. RUN-49 conserva cinco modos B-02 PASS y el fallo PWA de `837a8925`.

| Circuito | Evidencia local | Límite |
|---|---|---|
| R | RED del allowlist para etiquetas de sesión; GREEN 10/10 Python. Validación YAML. El dispatch `pwa-diagnostics` conserva todas las aserciones del modo; `full` y push mantienen seis modos. | Causa PWA desconocida. Chromium + PostgreSQL NOT_RUN local. |
| A | Conteos globales de licencias y propietarios y un único instante del servidor. Vitest de indicadores con 24 boticas frente a una fila de página. Regresión PostgreSQL compilada para 25 boticas adicionales, estados distintos y presupuesto de lecturas. | Requiere aprovisionar función y rol dedicados en destino aprobado. SQL runtime NOT_RUN sin Docker. |
| C1 | ZIP relacional `structure-v1` con manifiesto, conteos, hashes, FK, acceso Owner y constancia inmutable del hash. Pruebas locales de bytes idénticos, snapshot cambiado y autoridad revocada. Regresión PostgreSQL de dos tenants preparada. | PostgreSQL y descarga real NOT_RUN. Cobertura estructural; falta el dataset operativo completo y un mecanismo aprobado para recuperar archivos originales si el snapshot cambió. |
| D1 | Guarda de backup incluye permisos efectivos de columna. Recovery comprueba identidad de la función global opcional y conserva huellas de esquema/datos. Regresión aislada de UPDATE por columna compilada. | PostgreSQL backup/restore, cifrado y reconciliación de propiedad tras restore NOT_RUN. |

Build solución, E2E y frontend, formato .NET focalizado, ESLint focalizado, 110 pruebas .NET, 10 Python y diff check PASS. Primera ejecución de plataforma 29/30 con timeout de espera del botón de revocación. Ejecución aislada de indicadores y ambos casos de invitación 3/3 PASS, 27 casos fuera del filtro; el timeout inicial permanece registrado. Sin instalación, aprovisionamiento operativo, publicación ni activación.

## RUN-51 · Cierre backend diferencial

Base publicada `142bab2283f1bd9704b1a0e43002a2422fa37ede`; el candidato de esta entrega incluye cambios locales. B-02 [46671501338](https://github.com/saintdeyb321/MediPOS/actions/runs/46671501338), job PWA 142727665635, PostgreSQL 18.7 y build `d88f3d75f061ffe65fbf015b71912646a7578badd0ac801bdb02bcc4f2e8e91d`. Legacy/direct/pricing/opening/access PASS. PWA alcanzó control (401 de aislamiento), precaché, fallback, sesión (204), caja, preparación y cola. `PWA_POS_REPLAY FAIL BROWSER`; la aserción no está en la evidencia. El candidato delimita reconexión, POST, recibo, acuse, conciliación, intentos y ticket. El allowlist nuevo pasó 10 verificaciones Python tras RED focal, sin cambiar los criterios del XML.

R/A/C1/C2 publicados: el build local de la base y 48 pruebas .NET focalizadas pasaron. C1 local añade 36 proyecciones con relaciones de actor local, referencias externas, exclusiones declaradas y tres netos exactos de origen. La regresión PostgreSQL añade rechazo de sobrescritura vigente, una FK diferida que impide un commit huérfano y relectura del ZIP original. El dry-run de retiro ordena dependencias e impide ejecución; el fixture previsto se compara por huellas. Recovery RED reprodujo rechazo indebido en el tercer caso del upgrade de avisos por terminar en 48. El correctivo mantiene la evidencia legacy en la cola revisada y exige toda la historia previa para 47→48.

**L1 final PASS:** 80 .NET focalizadas, 8 arquitectura, 10 Python; cero omitidas en estas ejecuciones. Solución y E2E compilaron, formato focal y `git diff --check` pasaron. La prueba offline verificó modelo EF y SQL aditivo; las 36 proyecciones se contrastaron con el snapshot EF. El RED 45→48 falló solo en la variante nueva y pasó tras el correctivo. **L2 NOT_RUN:** migración 47→48, agregado/TLS, exportación/rollback, dry-run contra el esquema real, backup/restore y E4 del candidato no se ejecutaron en PostgreSQL/Chromium aislados.

### MB05 · Matriz de certificación

| Fase | Evidencia disponible | Gate que falta |
|---|---|---|
| B0 | RUN-34 sobre `a435500`, F-009, F-010 y Compras revalidados en los escenarios ejecutados. | L3 del candidato definitivo. |
| B1 | Access PASS sobre `142bab2`; configuración del lector global focal en el candidato. | Separación efectiva de roles, TLS y negativos PostgreSQL sobre el SHA final. |
| B2 | Pricing y legacy PASS sobre `142bab2`; catálogo oficial RUN-49 y delta posterior sin modificaciones productivas. | Pipeline oficial con fuente autorizada y ninguna publicación real en este encargo. |
| B3 | Opening y recepción directa en modos PASS sobre `142bab2`. | Revalidar integridad de custodia, históricos y export con PG del candidato. |
| B4 | Direct PASS sobre `142bab2`. | L3 del candidato y contención/rollback comercial focal cuando aplique. |
| B5 | RUN-41 documenta traducción de ranking, datos netos y presupuesto local; RUN-43 y posteriores preservan avisos. Backend integral 4361/4361 se mantiene atribuido a `69aa72a`. | EXPLAIN y concurrencia representativas en PostgreSQL aislado. |
| B6 | Shell, sesión y cola acreditados hasta la frontera del replay en B-02 46671501338. | Replay y variantes de reinicio, cutover v1/v2 y pérdida de acuse; B-02 selectivo antes de L3. |
| B7 | Export acotado, custodia, preparación de retiro y revisión 48+; resultados técnicos locales aparte de PG. | Export por partes, autoridad separada de retiro, fence/holds/tombstone, mantenimiento de históricos, backup/restore, cifrado y medición reales. |

Producción NO-GO. No PG ni E4 integral locales sin Docker. No autorizar operación a partir de la traducción SQL, inspección del catálogo o resultados de ancestros.

## RUN-52 · Exportación por partes, retiro sintético y Recovery

Base d54233e3e201705c8c39cbf72b89f9e8f04396cf, ci/postgres-diagnostics-8bc6b4c. Los cambios locales aún no tienen SHA de publicación. Se conserva RUN-51. Sin bases operativas, purgas, restores reales ni ejecución remota iniciada.

| Circuito | Evidencia y límite |
| --- | --- |
| R/A | B-02 46677931301, intento 1, job PWA 142750873990, SHA d54233e3, build d88f3d75f061ffe65fbf015b71912646a7578badd0ac801bdb02bcc4f2e8e91d: cinco modos comerciales PASS. POST replay 200 y RECEIPT FAIL BROWSER. El paso contiene una única llamada Playwright de lectura del cuerpo. La sonda aislada de Chromium con respuesta diferida no reprodujo la excepción. Causa exacta y E4 PWA pendientes. Configuración dedicada/fail-closed PASS local. Fixture con login real, TLS verify-full, CA errónea, permisos de columna y GUC falsa compilado, PG NOT_RUN. |
| C1 | ZIP por partes de 1 MiB bajo snapshot consistente, hasta 128 MiB comprimidos/512 MiB de filas y una custodia vigente por tenant. La regresión local >8 MiB encontró que ZipArchive escribe el descriptor de cierre sincrónicamente aun con OpenAsync. Buffer de metadatos acotado y persistencia asíncrona, GREEN con reconstrucción, hashes, replay y corrupción. Autoridad inactiva recalculada para Owner/tenant/sede/UTC, sin habilitar operación comercial. Migración aditiva 49 y GRANT separados. PG real de atomicidad, orfandad, RLS y upgrade 47→48→49 NOT_RUN. |
| C2 | Fixture exclusivo Testcontainers. Estado por tenant y generación, fence y locks de escritores, ack de dispositivo, disposición, revocación, retención y hold. Purga solo de filas sintéticas descartables, en transacciones de dos filas con marcador durable. Prueba de rollback/reinicio, históricos, identidades y otro tenant compilada. PG NOT_RUN. El entorno operativo todavía requiere inventario/fence de todos los escritores, protocolo de outbox y efectos externos, autoridad independiente, retención y legal holds acreditados. |
| D | Validación local de firma RSA-PSS, pin, nombre/digest del origen, generación y vigencia. Recovery rechaza una copia con un retiro que coincida, sin manipular sus filas. Sin registro no afirma reconciliación y el corte siempre queda bloqueado. PG de rechazo y preservación compilado, NOT_RUN. Key ring cifrado y reapertura verificados por la prueba local existente. Emisor/registro durable, custodia externa y restore completo siguen pendientes. |
| MB05 | B0–B5 conservan sus evidencias por SHA, sin nueva certificación. B6 mantiene el fallo PWA, B7 y MB05 requieren L2 selectivo, plan/ACL de 49, restore extremo a extremo, medición de volumen/EXPLAIN, pruebas de seguridad y L3 sobre un mismo SHA. Catálogo oficial conserva RUN-49, sin ingestión o publicación nueva. |

L1: 105 pruebas .NET focalizadas y 8 de arquitectura PASS, 0 fallos/omitidas en la ejecución final. Build de solución, formato focalizado y comprobación offline de EF y plan de migraciones PASS. El testhost bloqueado en sandbox se ejecutó con IPC de loopback autorizado, sin PostgreSQL. YAML y lógica L2 PASS con seis TRX sintéticos (completo, omitido, familia ausente, runner fallido, motor distinto e incompleto). El workflow L2 no certifica L3.

Operador: publicar el candidato y seleccionar scope=postgres-l2 en Backend validation - PostgreSQL 18 sobre el SHA exacto publicado. Conservar informe y ejecutar después la certificación completa y el diagnóstico selectivo PWA en destinos acreditados. [B-02 46677931301](https://github.com/saintdeyb321/MediPOS/actions/runs/46677931301)

## RUN-53 · PWA, fence operativo y L2

Base 04123333532a299936d53d05ec32b08c00badf20, ci/postgres-diagnostics-8bc6b4c, árbol inicial limpio. El candidato local todavía no tiene SHA publicado. RUN-52 permanece válido para sus escenarios y su base.

| Circuito | Evidencia y límite |
| --- | --- |
| C1/A | CI L2 46687396609, job 142785053814, del SHA exacto. PG 18.7, 14 PASS/1 FAIL/0 SKIP. Pasaron humo (1), plataforma (5, incluye TLS, CA errónea y GUC falsa), exportación (3), upgrades 47→48 y 48→49 (2), inventario y purga sintética de retiro (2) y rechazo del registro en una copia (1). No se acredita L3. Se mantienen límites, permisos y contratos de exportación de la base. |
| L2 Backup | Único faltante: BackupReaderGuardRejectsColumnOnlyUpdatePrivilege. El reporte previo no ofrece etapa, aserción ni SQLSTATE. Se conserva la guarda y expectativa. El nuevo reporte identifica etapas fijas y reutiliza saneamiento de TRX. YAML, 12 pruebas del parser y cinco casos sintéticos del reporte PASS. |
| R | B-02 46677931301 localizó RECEIPT FAIL BROWSER después de HTTP 200. El arnés observa response.clone() antes de devolver un TypeError a la aplicación. Sonda real Chromium/Playwright con servidor de loopback sintético PASS (cuerpo dividido, primer acuse rechazado, cuerpo original observado y segundo envío idéntico). El E4 comprueba además evento, UUID/hash y venta en un contexto PostgreSQL independiente y conserva replay, stock, pagos y auditoría. E4 NOT_RUN sin Docker. No se atribuye la excepción original al producto. |
| C2 | Estado durable y fence opt-in sobre el esquema 49 real. El script instala guardas de escritura y TRUNCATE, verifica inventario y separa el controlador NOLOGIN del runtime. Bloquea promoción con despacho fiscal en curso o sin resolver. Regresión PG preparada para transacción previa, snapshot obsoleto, intento de falsificar GUC, idempotencia, aislamiento y restauración de la huella. No afirma drenaje, retención ni revocación operativa. La purga sigue confinada al fixture. PG NOT_RUN. |
| D | Recovery comprueba estado, cobertura de triggers, propietario de funciones y prohibición de acceso runtime. Registro firmado preservado y corte bloqueado. Runbook actualizado con custodias separadas, preflight, ensayo de dos clusters, reatribución aprobada de propietarios y verificación de descifrado. Ensayo real NOT_RUN. |
| MB05 | E2E, integración y referencias compilados sin errores o advertencias. 70 pruebas .NET focalizadas PASS, 0 fallos/omitidas. Formato focalizado PASS. Ejecutar primero L2 y el modo PWA del nuevo SHA. Después L3 completa en ambos workflows sobre el mismo SHA y el ensayo especializado. No se modificaron B0–B5. Producción NO-GO. |

Fuentes: [L2 PostgreSQL 46687396609](https://github.com/saintdeyb321/MediPOS/actions/runs/46687396609) · [B-02 46677931301](https://github.com/saintdeyb321/MediPOS/actions/runs/46677931301).

## RUN-54 · ACL de backup e instalación del fence

Base 622e5cad336b7f09c371c9adf07b4f125d0dd4a0, ci/postgres-diagnostics-8bc6b4c. B-02 6/6 PASS, incluido PWA POS, replay, reinicio de API, upgrade v1/v2 y acuse online. L2 PostgreSQL 18.7 de esa base: 14 PASS, 2 FAIL, 0 SKIP. [B-02 46692799091](https://github.com/saintdeyb321/MediPOS/actions/runs/46692799091) · [L2 46693569785](https://github.com/saintdeyb321/MediPOS/actions/runs/46693569785).

- Backup: sonda PostgreSQL 18.4 desechable con esquema 49 generado por EF. Rol, membresía elevada, CREATE en public y propiedad pasaron. Falló ausencia de escrituras: el lector heredaba INSERT y UPDATE de columnas de pg_read_all_data sobre offline_sale_conflicts. La consulta histórica SELECT,INSERT admite cualquiera de los dos privilegios y concedió ambas escrituras al rol predefinido. El correctivo ACL revoca esos permisos solo del rol predefinido. La consulta de guarda original dio falso antes, verdadero tras la ACL y falso al agregar UPDATE (status) en licenses. El permiso directo al runtime sintético se conservó.
- Fence: el SQL anterior reprodujo 55006 por los eventos pendientes de la FK diferida y revierte roles y tabla al fallar. La carga al final del DDL confirmó dos filas, FORCE RLS y FK validada e inicialmente diferida. Replay de freeze, rechazo de escritura congelada y escritura del vecino PASS. Cluster sintético detenido y retirado.
- Operación: el fence bloquea generar nuevos artefactos/constancias. La entrega de una custodia previa exige autorización y vigencia, y el retiro exige certificar drenaje, snapshot final, holds y custodia/restore. No se ejecutó mantenimiento sobre entornos existentes.
- Validación local: build de integración con 0 errores y 0 advertencias, formato focalizado, YAML y diff PASS. El runner completo de L2 PostgreSQL 18.7 y L3 del candidato quedaron NOT_RUN. Publicar y ejecutar postgres-l2, luego full y B-02 sobre el mismo SHA tras 16/16 PASS. Flags off. Producción NO-GO.

## RUN-55 · SQLSTATE de concurrencia en el arnés de retiro

Base 5e6ecdc01a5712b5ef090d197ea06f67673d5b18. El L2 de esa base en PostgreSQL 18.7 ejecutó 16 casos: 15 PASS, 1 FAIL, 0 SKIP. Backup acreditado. El único FAIL fue Fence, con SQLSTATE 55P03 y una InvalidOperationException externa. [L2 46739314710](https://github.com/saintdeyb321/MediPOS/actions/runs/46739314710).

- RED en PostgreSQL nativo 18.4 desechable: xUnit ejecutó el método completo hasta reproducir el fallo en la aserción de tipo exacto. EF envolvió PostgresException 55P03 en InvalidOperationException.
- GREEN en un segundo cluster desechable 18.4: el mismo método pasó 1/1. Freeze observa el resultado con Npgsql directo, parámetros y la misma transacción del controlador. Se ejercitaron 55P03, el 40001 de la escritura con snapshot antiguo, replay, roles, RLS, aislamiento, inspección Recovery e inventario de triggers. Los dos clusters se detuvieron y retiraron. Se adaptó temporalmente el fixture de conexión local y se restauró por completo.
- Build del proyecto con el fixture habitual y git diff --check PASS. Siguiente gate: publicar y ejecutar postgres-l2 en PG 18.7 sobre el nuevo SHA. L3 y los gates operativos conservan su estado pendiente. Flags off. Producción NO-GO.

## RUN-56 · Regresiones históricas de L3

Base 10b93751ff0e125f4632c01d8fc731d10bdb08d4. L2 PG 18.7 16/16 PASS. L3 unitarias 2784/2784, arquitectura 8/8, frontend 696/696 y formato PASS. PostgreSQL L3 933 PASS, 5 FAIL, 0 SKIP. [L2 46741733017](https://github.com/saintdeyb321/MediPOS/actions/runs/46741733017) · [L3 46744131205](https://github.com/saintdeyb321/MediPOS/actions/runs/46744131205).

- RED del CI: los cinco casos alcanzaban el Down no soportado de AddTenantExportParts al preparar el histórico. Importación ahora usa exclusivamente 39↔40. Recovery parte de 40, 43, 44 o 45 según el caso, con el camino throughMigration y una siembra compatible por columnas. Conserva ventas mixtas, anulaciones, precios base minorista/mayorista, fracción, paquete, vencimiento y relaciones de lote. Se conservaron las huellas, conteos, comparaciones y rechazos explícitos de downgrade.
- GREEN local definitivo en PostgreSQL 18.4 real: los cinco métodos completos más 34→37 pasaron 6/6, cero fallos u omitidos. El fixture de conexión nativa fue temporal y se restauró. Los clusters se detuvieron y retiraron. La revisión de las demás llamadas MigrateAsync en pruebas identificó arranques desde base vacía, upgrades hacia delante y downgrades usados como aserción. No se encontraron otros retrocesos usados para preparar un prefijo.
- Build de integración con el fixture habitual, formato C# focalizado y git diff --check PASS. Pendiente: L3 full y B-02 en el mismo SHA publicado del candidato. L2 de la base conserva su evidencia por SHA. Siguen pendientes drenaje y snapshot final de retiro, custodia y ensayo de restauración. Flags off. Producción NO-GO.

## RUN-57 — MF0 · Fundaciones frontend y acceso

Base auditada: `055d8fe2e8fa93663e8c68c5aa01bd427317cd3f`, rama `ci/postgres-diagnostics-8bc6b4c`. Evidencia local del diferencial sin publicar. RUN-56 registra 4.426/4.426 PASS para la base. B-02 46692799091 acredita seis modos en `622e5ca`.

| Circuito y recorrido | Diferencial | Evidencia |
| --- | --- | --- |
| A · navegación comercial | Contexto único en escritorio con el menú expandido, foco en contenido y cierre del drawer al navegar o volver a escritorio. Personal reutiliza el directorio con espaciado compacto. | Vitest de rutas y primitivas. Chromium con identidad y transporte sintéticos. |
| B · Owner y trabajador | Boticas y sedes conservan autorización por servidor. Una revalidación de sedes conserva el foco en el mismo ámbito y retira las opciones ante denegación. El workspace presenta primero la denegación comprobada. | Vitest de entrada, rutas, identidad, caché, denegación y consumidores POS. Sesión real y contingencia integradas pendientes para el SHA publicado. |
| C · Personal y configuración de Owner | Detalle reentra desde la URL, filtro distingue página vacía, Gmail conserva borrador y muestra vencimiento. Configuración informa vencimiento con reloj aportado por el servidor. | Vitest de reentrada, respuesta perdida sin reenvío, licencia y recuperación de estructura. Aceptación Google/PG pendiente. |

Chromium 158.0.8127.89, Vite efímero HTTPS en loopback, mismas rutas, Owner y diez integrantes sintéticos, con dobles de transporte de solo lectura. A 1366×768: 6→6 filas completas, controles 236→228 px, contexto principal 2→1, 2→2 GET HTTP del fixture y 0→0 POST. Se verificó un único H1 y sin scroll horizontal global en 1920×1080, 1366×768, 768×1024, 390×844, 320×640, 844×390 y viewport efectivo 683×384 como aproximación al reflow al 200 %. A 320 px las pestañas usan dos filas con botones de al menos 44 px y la tabla se alcanza con scroll. El contraste automatizado, el zoom nativo y la impresión no se certificaron.

PASS en los escenarios Chromium ejercitados: teclado y Escape con retorno de foco, menú cerrado al cambiar a escritorio, directorio Owner y denegación de personal para cajero sin GET de empleados, turno denegado, selector y configuración vencida, borrador Gmail conservado al alternar pestañas sin POST. Capturas privadas `%TEMP%\medipos-mf0-9tIopn` del Windows anfitrión. La captura dejó ver un disparador móvil duplicado en escritorio al cargarse después el estilo compartido del botón. Una comprobación diferencial en Chrome con el CSS compilado y el orden que reproduce el defecto pasó: visible→oculto a 1366 px y visible de 44 px a 390 px. Los recorridos de OIDC, invitaciones/estructura persistidas, recarga con escritura incierta y POS/PWA con API y PostgreSQL siguen pendientes de aceptación. Este ensayo visual no es E4.

Build y lint frontend PASS en Node 24.18.1. Build Vite 8.3.4: `index-CvnRpLNl.js` (264,77 kB gzip), `index-nMLtoLhq.css` (14,93 kB gzip). Aviso de Vite por el tamaño del chunk principal. Primer Vitest completo: 700 PASS, 1 FAIL, 0 SKIP. La prueba de fallo de almacenamiento leía el identificador del servidor antes de que se observara el acuse. Ahora sincroniza el fallo inducido y conserva las aserciones de acuse exacto, recarga y un solo POST. Verificación focal 1 PASS (18 filtradas deliberadamente). Corte final PASS: build, ESLint, diff check y Vitest 701 PASS, 0 FAIL, 0 SKIP en 70 archivos. E4 del candidato y L3 NOT_RUN. Flags off. Producción NO-GO.

MF0 publicado. El operador aportó [CI 46774412334](https://github.com/saintdeyb321/MediPOS/actions/runs/46774412334) con 4.431/4.431 PASS para MF0 (base MF1 `79e5c154b453cb1523a4f78ca45128b9da5bda4f`). GitHub confirma jobs backend y frontend SUCCESS. El listado de jobs no expone el head SHA. B-02/E4 del candidato permanecen pendientes.

## RUN-58 — MF1 · Catálogo e inventario

Base `79e5c154b453cb1523a4f78ca45128b9da5bda4f`. Diferencial local en `ci/postgres-diagnostics-8bc6b4c`. RUN-57 conserva el resultado de MF0 aportado por el operador y el alcance observado de los jobs. Protocolo v1.2. Se aplicaron los principios de ub-mode fijados en RUN-20.

| Circuito | Evidencia focalizada del diferencial |
| --- | --- |
| A · Productos y categorías | RED reentrada perdía filtros/página. GREEN conserva q/categoría/estado y offset, aborta la consulta obsoleta y conserva offset/limit como únicos filtros globales. Prueba Owner, asociación sin stock, conciliación una sola escritura, 409 versionado y precios habilitados/deshabilitados con decimal exacto. |
| B · Excel y apertura | RED permitía mezclar orígenes. GREEN separa catálogo y apertura, muestra el identificador técnico bajo soporte y mantiene filas de la apertura en lectura durante el resultado incierto. F5 recupera solo la constancia de la clave original. Un POST de registro. La constancia de apertura devuelve ID, sin reconstrucción de filas tras recarga. |
| C · Inventario | RED página posterior vacía sin mensaje contextual. GREEN distingue página vacía y mantiene filtros autorizados. Una lectura de nombre por producto repetido entre Existencias/Lotes en el fixture. El corte de 30 días viene de la consulta del servidor. |
| D · MF0 acotado | La denegación de botica retira enlaces de sede aun con filas cacheadas. Atrás/adelante conserva la relación URL–detalle de Personal. Gmail indica la operación pendiente fuera de la sección Gmail y conserva su conciliación. |

Chrome 158.0.8127.89 con Vite HTTPS efímero, Owner y transporte sintéticos, mismos datos de base/candidato. A 1366×768, Productos 284→219 px y 5→6 filas completas (3→3 GET). Inventario 277→217 px y 6→7 filas completas (12→12 GET con 10 referencias distintas). Existencias/Lotes necesitan una lectura de detalle por referencia distinta sin caché porque su DTO trae solo el identificador. Búsqueda activa y selección de inactivos desde las filas siguen separadas. No se añadieron endpoints ni búsquedas globales. Cero escrituras en el navegador.

PASS de reflow sin scroll horizontal global a 768×1024, 390×844, 320×640 y viewport efectivo 683×384 como aproximación del 200 %. La tabla de Productos a 320 px se alcanza con scroll vertical. Se verificaron Escape y retorno del foco de apertura, selección de inventario por teclado y separación de acciones propias/globales. Capturas privadas `%TEMP%\medipos-mf1-DyUb4n`. E4 con navegador, API y PostgreSQL NOT_RUN. Zoom nativo y contraste automatizado no medidos.

PASS final de build, ESLint, diff check y Vitest 711/711, 0 FAIL y 0 SKIP (70 archivos). Build Vite 8.3.4: JS 264,77→265,80 kB gzip, CSS 14,93→15,00 kB respecto del build MF0. Aviso de tamaño del chunk principal abierto para MF5 y PWA. Sin repetición de suites backend. L3 consolidado al cierre de MF2 y MF5 o por riesgo crítico justificado, Backend validation y B-02 sobre el mismo SHA exacto para la aceptación final. Flags off, Google real y pendientes operativos B7 siguen por acreditar. Producción NO-GO.

## RUN-59 — MF2 · Operación comercial

Base 9aa65a197bfd12c33b7a86f9b2764b6e30096d47, rama ci/postgres-diagnostics-8bc6b4c. Evidencia local del diferencial sin publicar. RUN-57/58 conservan sus resultados por SHA. Protocolo v1.2 y ub-mode de RUN-20.

| Circuito | Diferencial y evidencia |
| --- | --- |
| A · Compras | RED una recepción directa nueva podía reutilizar líneas sin confirmar tras volver al directorio. GREEN retoma la misma edición o pide descartar antes de empezar otra. Conserva referencia opcional, decimales, proveedor pendiente y constancia original. Se evita montar la revisión del borrador mientras se edita. 40/40 Vitest. |
| B · POS y caja | RED el lector perdía foco tras agregar y se desmontaban los pagos durante una revalidación de caja. GREEN devuelve foco con código seleccionado; conserva el formulario y bloquea el envío hasta verificar la misma caja. Navegación móvil dentro del POS conserva historial y foco. Activas/Cierres mantiene consultas separadas y arqueo del servidor. Primer focal 114/114 Vitest. |
| C · Transferencias | RED el directorio llamaba recibida a una solicitud y el detalle terminal pedía cajas activas. GREEN separa Origen/Destino del estado, deja la selección de caja en despacho o recepción de la sede habilitada y protege borradores locales. Continúan las transiciones, constancias, lecturas y guardas vigentes. |
| D · Piloto apertura | El arnés consulta el diálogo y después de F5 abre «Revisar apertura pendiente». Conserva las dos denegaciones 403, una escritura, ID/decimales y las aserciones independientes de lotes, origen, movimiento y auditoría. C/D 76/76 Vitest, incluye la regresión de reapertura. Build E2E PASS, cero advertencias o errores. Ejecución B-02 NOT_RUN. |

Chrome 158.0.8127.89 en HTTPS loopback efímero, mismo Owner y transporte sintéticos en MF1/MF2, cero escrituras. A 1366×768, inicio de la primera fila desde la parte superior del área principal: Transferencias 300→243 px y 6→7 filas completas (2→2 GET); Caja 472→348 px y 3→5 filas (3→3 GET). Los directorios aún superan el objetivo de 220 px. Un detalle de sencillo recibido pasa de 3→2 GET al omitir cajas activas. POS mantiene 1 GET de búsqueda por lectura de código y la selección explícita antes de agregar. Después de agregar, el campo queda enfocado con sus 13 dígitos seleccionados, sin clic de refoco. Compras mantiene una acción para abrir nueva recepción y muestra acciones de proveedor y buscador en el formulario a 390 px.

Sin desbordamiento horizontal global en escritorio, 768×1024, 390×844, 320×640 y viewport efectivo 683×384 en las rutas medidas. Los saltos de foco en POS a 390 y 320 px conservan la URL y evitaron la advertencia del protector del router que se observó al usar anclas nativas. No se midieron contraste automatizado, zoom nativo, impresión ni latencia con API real.

Build y ESLint finales PASS en Node 24.18.1. Vite 8.3.4, index-B8nyQP09.js 265,80→266,25 kB gzip e index-BUAITfga.css 15,00→15,14 kB gzip. Se conserva el aviso del chunk principal. Suite Vitest del corte antes del último ajuste visual 716 PASS, 0 FAIL, 0 SKIP en 70 archivos. Control posterior en paralelo con Chrome/build: 166 PASS, 3 FAIL, 0 SKIP (dos esperas DOM y un timeout de prueba). Revalidación en serie de PosPage y TransfersPage con un worker, sin Chrome/build en paralelo: 65 PASS, 0 FAIL, 0 SKIP. Conserva las aserciones y los tiempos de espera. Diff check PASS.

L3 consolidado MF0–MF2, E4 navegador/API/PG, impresión/aceptación comercial y E5 siguen pendientes. Docker no disponible localmente. El operador publica una vez en la rama diagnóstica. Como cambia el E2E, el push dispara B-02 full; confirmar el SHA y usar dispatch full solo si no se disparó. Ejecutar Backend validation en modo full sobre el mismo SHA. Se exige cero fallos u omitidas. Inventario conserva la brecha N+1 de MF1 para MF5. Siguen abiertos B7 (drenaje, snapshot final, custodia, restore y rendimiento). Flags off. Producción NO-GO.

## RUN-60 — MF3 · Inteligencia operativa

Base 9c6c50fd0fd721f0f21a3325b6db64d0f3b57a77, rama ci/postgres-diagnostics-8bc6b4c. Protocolo v1.2 y ub-mode de RUN-20. Evidencia aportada por el operador sobre ese SHA: L3 MF0–MF2 4446/4446 PASS (2784 unitarias, 8 arquitectura, 938 PostgreSQL 18.7, 716 Vitest, cero fallos u omisiones) y B-02 6/6 modos PASS. [Backend 46928341028](https://github.com/saintdeyb321/MediPOS/actions/runs/46928341028) · [B-02 46928064022](https://github.com/saintdeyb321/MediPOS/actions/runs/46928064022)

| Circuito | Diferencial local |
| --- | --- |
| A · Inicio y Reportes | El día inicial proviene de la última evaluación de acceso del servidor. Al recibir el nuevo día Lima se reconsulta y reinicia la página por defecto. Una edición de fechas permanece aplicada. Inicio distingue la última consulta verificada de una actualización en curso y stock/cajas actuales de las ventas del día. Reportes adelanta tabla/paginación y usa el rango calendario devuelto por la API al exportar. El archivo es una lectura nueva de los filtros completos, con los límites vigentes. |
| B · Comisiones, avisos, auditoría | La revisión de comisión se cierra tras verificar la escritura o su conciliación original. Comisiones devengadas abre su reporte directamente y presenta el neto negativo exacto del fixture. Campana y bandeja comparten contador y lista; Escape cierra la bandeja y devuelve el foco. Una revalidación fallida retira el detalle antiguo. Auditoría consulta intervalos en Lima convertidos a UTC con fin exclusivo y máximo 31 días. Mantiene metadatos autorizados y referencias en soporte. |
| C · Contingencia | Navegador, vigencia local y acuse del servidor se muestran por separado. Un solo main en el POS integrado. Catálogo y carrito usan EditorLayout, sin alterar precisión, protocolo ni custodia. Un fallo de lectura local bloquea acciones hasta revalidar. Una revisión de conflicto incierta exige observar el mismo conflicto resuelto mientras la vista sigue montada. El ticket se ofrece para eventos aceptados con referencia de venta. |
| D · Diferencial | Pruebas locales y medición en Chrome aislado. El arnés E2E y los nombres usados por sus selectores se conservan. E4 real del diferencial pendiente de runner autorizado. |

L1: RED acreditados para fecha inicial del navegador, regla que quedaba abierta, foco de campana, detalle tras 403, filtros técnicos UTC y dos main en POS. Reportes, comisiones, avisos y auditoría 70/70 en TZ Asia/Tokyo. Primer focal C/POS 93/96 tras los cambios, con dos errores del stub Navigator sin getter y una aserción de presentación de fechas. El ajuste del fixture y la aserción independiente de ambos instantes cerraron el recontrol C en 11/11. Las pruebas de conflicto y carga local usan dobles HTTP y fake-indexeddb. La suite final se ejecutó en serie, fuera de las mediciones Chrome.

Chrome 158.0.8127.89, HTTPS efímero de loopback, Owner/Cashier, datos y HTTP sintéticos, IndexedDB de un contexto descartable. Cero POST/PUT. A 1366×768, distancia de la parte superior del área principal al primer resultado y filas completas:

| Vista | Controles MF2→MF3 | Filas MF2→MF3 | GET en el recorrido |
| --- | ---: | ---: | --- |
| Reportes | 1345→316 px | 0→5 | 3→3, incluye cambio al alcance de todas las sucursales en el fixture |
| Notificaciones | 485→197 px | 1→4 | 3→3, un listado y un contador al abrir la campana dentro de la bandeja, más dashboard |
| Comisiones | 540→252 px | 2→6 | 3→3 |
| Auditoría | 400→358 px | 4→5 | 2→2 en lectura inicial |

PASS sin desbordamiento global en 1366, 390 y 320 px. Campana, Escape, retorno de foco del detalle, vacío filtrado y error de avisos, bloqueo de indicadores/reportes Owner para Cashier y transición de conectividad en contingencia. Auditoría envió 04:59Z–05:01Z al introducir 23:59–00:01 en Lima con Chrome en Tokio. Las filas de algunos directorios requieren scroll a 320 px. Se alcanza el objetivo de 220 px en avisos; reportes, comisiones y auditoría conservan brecha. Contraste WCAG integral, impresión y rendimiento con API/PG siguen sin medir.

Build final Node 24.18.1 / Vite 8.3.4: JS 266,25→267,96 kB gzip, CSS 15,14→15,26 kB. Persiste aviso de tamaño del chunk principal. PASS build y ESLint finales, diff check y Vitest 722 PASS, 0 FAIL, 0 SKIP en 70 archivos (157,62 s).

Flags off. E4 y L3 del candidato NOT_RUN. Pendientes para MF5: lectura offline segura de otros módulos (actualmente depende de acceso online), densidad restante, deuda MF2 de caja/transferencias y N+1 inventario. B7 operativo y E5 abiertos. Siguiente MF4 tras revisión del operador. L3 ordinario pendiente para MF5 sobre SHA exacto. Producción NO-GO.

## RUN-61 — MF4 · Plataforma SaaS

Base f96bdd2369cf56d62991ab3c0c71e29fd33a37d5, rama ci/postgres-diagnostics-8bc6b4c. MF3 722/722 local según RUN-60. L3 MF0–MF2 acreditado en 9c6c50f (4446/4446 y B-02 6/6). Protocolo v1.2, ub-mode de RUN-20 y plan local preservado.

| Circuito | Evidencia y alcance |
| --- | --- |
| A · Consola | RED reproducido: Inicio conservaba el agregado anterior a un cambio confirmado. GREEN: califica el último resumen y reconsulta la entrada global invalidada al volver a Inicio, sin sumar páginas ni añadir GET al navegar sin cambios. Búsqueda y cursor son del servidor; el estado, vigencia y Gmail filtran solo la página. La prueba observa 2 GET a directorio tras la suspensión y regreso (lectura inicial y relectura). 401/403 retiran datos administrativos; cambio de cuenta cancela la consulta original. |
| B · Licencia y Owner | RED reproducido de atrás/adelante. La ficha sigue el tenant de la URL; el formulario y la relectura de conciliación quedan asociados a la operación original. Alta por Gmail verificado, prueba de 7 días, plazos 1/3/6/12 por contrato. Renovación conserva la autoridad del servidor y usa expectedExpiresAt observado. 409 explícito reconsulta y no reenvía. Se conservan suspensión, reactivación, revocación y el bloqueo de sustitución de un Owner ya reclamado. Ninguna operación real. |
| C · Catálogo y custodia | Las categorías globales se distinguen del catálogo oficial. Hay handlers de preparación/curación/refresh en aplicación, con API web de catálogo oficial no expuesta. BLOCKED_CONTRACT para fuente/versión, revisión y publicación autorizada desde navegador. El panel Owner de exportación queda sin rutas ni entradas activas. |
| C · Exportación preparada | No se observó capacidad autenticada que declare formatos disponibles por usuario/membresía/tenant/sede; las rutas oficiales están condicionadas por configuración. BLOCKED_CONTRACT para exponer el panel. Estructura y comercial verifican tipo/tamaño y dependen de la constancia servida para integridad. Multipart verifica versión, orden, tamaño, SHA-256 de cada parte y SHA-256 completo. Tope frontend de 32 MiB multipart (servidor hasta 128 partes de 1 MiB); por encima queda pendiente una entrega streaming acotada. Payloads en memoria, transporte no-store y limpieza de URL blob. Reserva del UUID previo al POST, F5 recupera solo con GET del mismo UUID, cancelación/denegación conservan la solicitud. La entrega inactiva permanece bajo autorización privada del servidor. |
| D · Release | Exportar, Backup y Retiro conservan ámbitos separados. Drenaje, snapshot final, legal holds, registro externo y ensayo restore permanecen pendientes de B7. |

L1 85/85 focal (8 archivos de plataforma, exportación y transporte HTTP), recontrol final de autoridad/exportación 20/20 (2 archivos). Los casos incluyen flags off, ámbito ajeno, denegación al leer el manifiesto y una parte, cuerpo acotado sin Content-Length, expiración, corrupción, orden, SHA-256, cancelación por contexto y pérdida de acuse con F5. El primer build detectó tipos de Node ausentes en el proyecto frontend. El fixture usa la importación de prueba existente para Web Crypto.

Chrome 158.0.8127.89 en HTTPS efímero de loopback con datos/HTTP sintéticos, cero escrituras. Comparación 1366×768 desde el comienzo del área principal hasta el primer resultado. Un GET de admisión y uno de directorio en cada acceso medido, antes y después. El paso atrás/adelante de la ficha reutilizó una sola lectura de detalle.

| Directorio | Controles MF3→MF4 | Filas completas MF3→MF4 |
| --- | ---: | ---: |
| Boticas | 233→217 px | 5→5 |
| Licencias | 226→210 px | 5→5 |
| Propietarios | 226→210 px | 6→7 |

PASS de reflow sin scroll horizontal global en 1366, 768, 390 y 320 px. A 320 px el directorio requiere scroll vertical para ver filas. PASS menú con Enter/Escape, retorno de foco y cierre al navegar, carga/vacío/503/403 y configuración Owner sin acciones ni solicitudes de exportación con flags off. Contraste medido 6,61:1 en la acción primaria; conformidad WCAG integral, impresión y rendimiento con API/PG no medidos.

Build Node 24.18.1 / Vite 8.3.4, JS 267,96→268,78 kB gzip, CSS 15,26→15,31 kB. Persiste el aviso de tamaño del chunk principal. Build, ESLint y diff check PASS. Corte integral único en serie con --maxWorkers=1, 742 PASS, 2 FAIL, 0 SKIP en 71 archivos (410,98 s). PosPage.test.tsx:301 no observó «Elegir presentación» después de recuperar acceso. TenantOnboardingPage.test.tsx:79 no observó «Inicio de la sede» después de guardar los datos legales. Ambos casos completos pasaron 2/2 en recontrol focal con el candidato, 65 casos filtrados. Sin causa productiva demostrada, sin cambiar sus pruebas ni declarar integral PASS.

E4 y L3 para el diferencial NOT_RUN. Flags off. Siguiente MF5 tras revisión del operador: bundle, densidad, N+1 de inventario, accesibilidad/impresión, lectura offline segura fuera del POS, conflicto incierto tras F5 y matriz de rutas. L3 consolidado en MF5 sobre el mismo SHA exacto de ambos workflows. B7 operativo y E5 separados. Producción NO-GO.

## RUN-62 — MF5 · Cierre técnico frontend

Base 02e8e75900f1f327b6ea18ebefdd97c1b95139c6, rama ci/postgres-diagnostics-8bc6b4c. Diferencial local según el plan MF5 y protocolo v1.2. L3 de MF0–MF2 pertenece a 9c6c50f.

| Circuito | Evidencia diferencial |
| --- | --- |
| A · Estabilidad | La captura de MF4 dejó alta legal guardada y botón «Creando tu sucursal…» antes de recibir 201 para la sede. La prueba usa una respuesta de sede controlada y comprueba guardado legal, orden de las dos escrituras, bloqueo, ausencia de admisión prematura y entrada tras acuse. POS espera el buscador habilitado por la caja revalidada antes de usar Enter y elegir presentación habilitada. Conserva revocación, vaciado del carrito y cero POST. 67/67 Vitest focal. El timeout histórico no se reprodujo en aislamiento; no se adjudica un defecto de producto. |
| B · Bundle y directorios | Rutas secundarias diferidas y fallback de recursos dentro de la ruta, con shell y estado de trabajo preservados. Se conserva el precaché versionado de todos los assets públicos. Inventario proyecta el nombre con un LEFT JOIN por tenant después de filtrar/paginar, sin cambiar cantidades, permisos ni filas. Compatibilidad con versión anterior por ausencia de campo; un nombre nulo no desencadena recuperación del catálogo. Vitest con 20 lotes, 1 o 20 nombres distintos, cuenta cero GET de detalle con proyección y conserva la prueba legacy de deduplicación. Chrome registra 1 GET de existencias y 0 GET de detalle por vista de 20 productos (antes hasta 21 GET para 20 IDs distintos). Se compilaron aserciones de nombres y alcance para el lector PostgreSQL. EXPLAIN y conteo SQL real NOT_RUN sin destino aislado acreditado. |
| C · Continuidad e impresión | Conflictos reserva el UUID antes de POST en sessionStorage de usuario/membresía/tenant/sede. Un solo envío, F5, verificación del mismo UUID en una página fresca de Resueltos; otra fila, ausencia o 403 no cierran la intención. No añade un GET por ID que el contrato no ofrece. La PWA conserva el motor POS, sus límites y controles. Otros módulos permanecen cerrados sin autoridad online; no hay lease por módulo para habilitar datos privados en offline. Ticket contiene solo las partes imprimibles y respeta anchos del contrato. |
| D · Brechas contractuales | Configuración Owner consulta capacidades por sesión/membresía/tenant/sede, vigencia y flags de las rutas realmente mapeadas. Respuesta private/no-store, señal vacía con flags off y autorización normal también para multipart, sin anunciar la entrega inactiva privada. Kestrel detectó 429 con el cupo de operaciones pesadas; el GET de capacidades utiliza ahora el cupo normal. Descarga es distinta de confirmación: conserva UUID/GET original hasta que el Owner confirma recepción. Conserva límites, hashes y abortos. BLOCKED_CONTRACT para descarga multipart >32 MiB (servidor hasta 128 MiB, falta cliente streaming verificado); el ZIP simple mantiene su tope de transporte. API web oficial DIGEMID no encontrada; se requieren contratos aprobados de fuente/versión, revisión y publicación autorizadas. B7 operativo separado. |

Node 24.18.1 / Vite 8.3.4. JS inicial referenciado en HTML, 268,78→202,09 kB gzip (−24,8 %); JS total 268,78→298,59 kB gzip (+11,1 %); CSS inicial 15,31→14,89 kB y total 16,22 kB gzip. La primera instalación del SW descarga el conjunto de recursos públicos. La navegación ordinaria carga las rutas secundarias bajo demanda. El chunk principal pasa a 478,33 kB minificados, sin advertencia de tamaño en el build.

Chrome HTTPS sintético con el bundle de MF5, sin escrituras. Inventario frío/cálido 1.167/978 ms en una muestra, 12 recursos JS y 675.878/0 bytes transferidos para navegación observada (sin compresión del servidor sintético, modo cálido desde caché). No se midió tiempo equivalente de MF4. Owner, Cashier denegado en configuración, Superadmin y fallo de chunk con navegación preservada. SW instaló 32 recursos públicos, cero respuestas privadas; F5 offline cargó shell y bloqueó inventario. Lector POS simulado con teclado, foco de selección y Escape en Chrome PASS. PDF generado a 58/80 mm con controles excluidos; impresión física y pago comercial real NOT_RUN.

Densidad en Chrome 1366×768, desde el borde de la ventana (no comparable directamente con métricas que comienzan en el área principal):

| Directorio | Tabla / primera fila | Filas completas |
| --- | ---: | ---: |
| Caja | 315 / 353 px | 6 |
| Transferencias | 259 / 296 px | 7 |
| Reportes | 285 / 365 px | 1 (única fila de la respuesta) |
| Comisiones | 267 / 305 px | 5 |
| Auditoría | 329 / 367 px | 6 |

El objetivo de 220 px requiere más trabajo de densidad. Inventario sin scroll horizontal global en 320/390/768/1366 px, 4/5/7/7 filas. Rutas operativas seleccionadas sin desborde observado a 320/768/1366 px. Reflow con Chrome a 200 %, contraste WCAG integral, aceptación comercial de todos los roles/estados y pruebas con lector físico NOT_RUN.

L1 diferencial 67/67 POS/alta; 82/82 router, inventario, conflicto, exportación y SW; Caja/Transferencias 33/33 y fallo de carga 1/1 tras sincronizar el rechazo mediante act. Build y lint frontend PASS. Kestrel HTTPS y OIDC sintético 3/3, con admisión Owner, flags, cache-control, CSRF, tenant ajeno, revocación y OpenAPI. E2E e IntegrationTests compilaron sin errores ni advertencias con .NET 10.0.401. Primer intento de runner .NET restringido se anuló por conexión a testhost. No migraciones ni cambios de flags.

**Corte integral frontend: 754 PASS, 0 FAIL, 0 SKIP** en 73 archivos (327,24 s, un worker, sin Chrome, build ni .NET concurrentes). MF5_CANDIDATO_FINAL con gates externos abiertos.

E4, PostgreSQL local, L3 y E5 del diferencial NOT_RUN. Tras revisión, el operador publica el candidato y hace dispatch de Backend validation - PostgreSQL 18 y B-02 isolated browser pilot, ambos con scope=full y el mismo SHA final. Pendientes externos: PostgreSQL 18 real y rendimiento, PWA con API/PG real, Google real, impresión física, exportación de más de 32 MiB, autorización de contrato DIGEMID y B7 (retención, drenaje, custodia, restore aislado). Flags off. Producción NO-GO.

## RUN-63 · Regresiones L3 y diagnóstico del upgrade PWA

Base 8ac1153f47bcbce10a7b376906ab72d01e8ecd28, rama ci/postgres-diagnostics-8bc6b4c, inicio limpio. Protocolo v1.2 y principios ub-mode de RUN-20. Resultados suministrados de [CI 46985612808](https://github.com/saintdeyb321/MediPOS/actions/runs/46985612808) sobre esa base: PostgreSQL 938/938, arquitectura 8/8, Vitest 754/754, unitarias 2785/2786 y build frontend FAIL. Los resultados acreditan el SHA ensayado.

| Frontera | RED → GREEN local |
| --- | --- |
| TypeScript real | La recompilación forzada con tsc -b --force devuelve TS2550 en RouteChunk.test.tsx:8: Promise.withResolvers no pertenece a la biblioteca objetivo ES2023. Promesa controlada con rechazo explícito, sin cambiar act ni las aserciones. PASS con tsc -b --clean y npm run build usando tsc y Vite, salida aislada. ESLint focal PASS; Vitest 36/36 en RouteChunk y rutas, sin omitidas. |
| Contrato tenant | Kestrel HTTPS y OIDC sintético reprodujeron 106 esperadas frente a 107 publicadas. El inventario añade GET /branches/{branchId}/exports/capabilities con cardinalidad exacta 107, metadata de autorización y 401 anónimo por ruta, junto a los cinco 404 de dominios fuera de alcance. Kestrel focal 4/4, incluidos ambos casos de capacidad Owner y OpenAPI. |
| Diagnóstico PWA | El caso nuevo de Python reprodujo que el extractor descartaba los subpasos de upgrade. GREEN 11/11 con etiquetas exactas, descarte de sufijos con datos y rechazo por fallo, salida no cero o ausencia de UPGRADE PASS. El arnés distingue reinicio, sesión, HTTP del delta, versión de respuesta, resync requerido, catálogo v2 listo y persistido, dispositivo, envelope original, evento v2 y conciliaciones v1/v2. Los resultados públicos contienen etiquetas estáticas y categorías de estado. Aserciones e invariantes de aceptación conservadas. Compilación de E2E PASS, 0 errores y 0 advertencias. |

[B-02 46928064022, intento 2](https://github.com/saintdeyb321/MediPOS/actions/runs/46928064022/attempts/2) corresponde a 9c6c50fd0fd721f0f21a3325b6db64d0f3b57a77. Cinco modos PASS y PWA_POS_UPGRADE FAIL ASSERT. La etiqueta agregaba varias aserciones y deja desconocido el subpaso causal. E4 local NOT_RUN: el arnés requiere Testcontainers PostgreSQL 18 y aquí faltan CLI, pipe del motor y un DOCKER_HOST configurado. Sin cambios al motor offline, código productivo ni criterios de los workflows.

Siguiente: tras publicar, usar el B-02 full disparado por el path backend/tests/MediPOS.E2E/** de la rama diagnóstica y ejecutar manualmente Backend validation - PostgreSQL 18 con scope=full. Si el push no dispara B-02, usar un solo dispatch full. Ambos gates requieren el mismo SHA final. Si falla PWA, leer el primer marcador saneado de upgrade y reproducir esa frontera antes de corregir el motor. Producción NO-GO.

## RUN-64 · Lectura del envelope v1 en B-02

Base 8d09643e0390c57a421046ff717e2d2f4a0451f7, rama ci/postgres-diagnostics-8bc6b4c. Evidencia del operador sobre la base: [CI 47019968461](https://github.com/saintdeyb321/MediPOS/actions/runs/47019968461) 4486/4486 PASS en PostgreSQL 18.7; [B-02 47019821176](https://github.com/saintdeyb321/MediPOS/actions/runs/47019821176) 5/6 PASS, único fallo PWA_POS_UPGRADE_ENVELOPE_V1_RETAINED FAIL ASSERT. Se mantienen ambos resultados vinculados al SHA ensayado.

| Frontera | Resultado |
| --- | --- |
| RED, Chromium 158.0.8127.89 e IndexedDB real, Playwright .NET 1.64.1 | Probe sintético con queueOfflineSale, el codec canónico y offlineStorage reales, desde v1 hasta preparar v2, aplicar el acuse v1 y agregar v2. Dos filas, una por versión, mismo eventId v1 y estado accepted en ambas variantes de orden. Dentro del navegador los nueve campos y el texto serializado son idénticos antes/después. EvaluateAsync<JsonElement> añadió $id fuera del navegador. Si la clave de v2 precede a v1, el $id de v1 cambia y fallan tanto GetRawText como DeepEquals sobre los objetos instrumentados. Si v1 conserva la posición, GetRawText pasa. |
| GREEN, mismo probe | El inspector obtiene JSON.stringify al completar la transacción de lectura y parsea el texto en .NET. En ambos órdenes hay dos filas, el v1 aceptado conserva su identidad y los nueve campos, sin metadatos Playwright. Al invertir el orden de propiedades la comparación estructural pasa. Al cambiar el texto de payload aunque conserve significado JSON la igualdad falla. |
| Regresiones focales | dotnet build tests/MediPOS.E2E/MediPOS.E2E.csproj --no-restore PASS, 0 advertencias y 0 errores. Runner xUnit filtrado por OfflineEnvelopeSnapshotTests, 12 PASS, 0 FAIL, 0 SKIP. Igualdad con claves reordenadas y rechazo de mutación individual en los nueve campos más propiedad añadida y propiedad ausente. |
| Alcance | Se comparten la lectura y la igualdad estructural en los tres puntos del mismo piloto de corte. Se exige exactamente una fila v1 y una v2, se conserva el UUID nuevo distinto, las conciliaciones 1/2, idempotencia y todas las aserciones finales de PostgreSQL. El motor offline, los workflows y la lista de marcadores permanecen intactos. El probe de navegador aplica un acuse sintético y no ejecuta API ni PostgreSQL. |

B-02 PWA completo y L3 del candidato **NOT_RUN**. El fixture local de B-02 requiere Testcontainers PostgreSQL 18 y no hay Docker o runner aislado acreditado. Tras publicar, comprobar B-02 full sobre el nuevo SHA y el resultado PWA POS UPGRADE junto con los efectos finales. El gate de release conserva la evidencia de ambos workflows en el mismo SHA. Producción NO-GO.

## RUN-65 · PF1

Base: 1d1d4571ffb57f859e106a54ad6bf713f02f48e3. Rama: ci/postgres-diagnostics-8bc6b4c. Diferencial local sin publicar. El operador acredita backend 4.486/4.486 y B-02 6/6 en sus respectivos SHA históricos. El diferencial PF1 tiene su propia evidencia.

| Frontera | Implementación y evidencia diferencial | Pendiente |
| --- | --- | --- |
| A · DIGEMID | API y superficie Blue Studio opt-in. La configuración fija fuente, versión y SHA-256. Importación, revisión y publicación requieren ámbitos de plataforma y conexiones distintas. Reutiliza validación de filas, detección de coincidencias y publicación de la revisión aprobada. El panel consulta el candidato exacto y su historial. .NET focal: feature off, 401 anónimo, 403 sin ámbito, CSRF y rechazo de SHA distinto antes de staging. | PostgreSQL con roles de importación, revisión y publicación y recorrido Chrome con CSV sintético. Incluye perder acuse, recuperar el candidato original, versión concurrente, comprobar el vínculo global y conservar snapshots comerciales. Para uso real hacen falta el archivo aprobado, permiso de reutilización y credenciales restringidas. |
| B · Exportación | Un bloque de hasta 1 MiB a la vez. Límite contractual de 128 partes intacto; fallback en memoria de hasta 32 MiB. Verifica SHA-256 de cada bloque y del archivo, vuelve a autorizar la entrega del UUID original antes de cerrar el archivo y aborta el provisional ante fallo. Node: 12 vectores SHA comparados con crypto y 5/5 escenarios de 33 MiB (éxito, bloque alterado, hash global alterado, revocación, cancelación). Escritor de prueba, sin disco ni API real. | En Chrome sintético con PostgreSQL, comprobar selector nativo, destino preexistente ante fallo, pérdida de acuse y recuperación del UUID original, sesión/revocación y entrega con licencia inactiva según el contrato. |
| C · Lectura offline | Productos para Owner e Inventario para Owner/Farmacéutico en la sede ya admitida, flag VITE_PF1_OFFLINE_READ más los dos opt-in POS existentes. Solo pérdidas de transporte, con concesión volátil, sesión/licencia/turno y preparación vigente. Datos marcados como desactualizados. F5 sin admisión no muestra esos módulos. Node comprobó roles, coincidencia de identidad/tenant/sede/membresía, expiración, revocación y retroceso de reloj. | Navegador sintético: navegación durante corte, 401/403, revocación entre pestañas, F5, cambios de identidad/sede y reconexión. El soporte local depende de la preparación POS acreditada y no agrega escrituras. |
| D · Retiro y Recovery | El fixture sintético registra snapshot final por generación y entrega con SHA-256 verificado por un actor distinto del solicitante antes de revocar. Mantiene protección del historial, legal hold y purga acotada del fixture. Recovery rechaza una botica congelada aunque el registro firmado la omita. Fixture de integración compilado, ejecución PG NOT_RUN. | El fence vigente bloquea las nuevas filas de custodia/partes/constancias y la actualización de membresías después de congelar. Falta un canal de mantenimiento de mínimo privilegio que separe drenaje, revocación y custodia del runtime comercial, con evidencia de dispositivos/outbox, caja y servicios externos. Para ensayar restore hacen falta dos destinos aislados, emitente de registro firmado y custodia aprobada. Retención y legal holds operativos requieren política aprobada por el operador. |

L1/L2 local: **7 PASS, 0 FAIL, 0 SKIP** en pruebas .NET focalizadas (HTTP HTTPS/identidad sintética, checksum, registro y retiro dry-run). Build de integración **PASS, 0 errores y 0 advertencias**. Tipos estrictos de las dos APIs TS, sintaxis TS/TSX del diferencial y formato C# focal sobre copia LF **PASS**. npm run build **BLOCKED** antes de TypeScript por ausencia de dependencias del workspace. Vitest, ESLint, E4, PostgreSQL real, restauración y L3 **NOT_RUN**. No se usaron DEV ni datos reales. Flags off.

Siguiente paso: en un runner con dependencias del lockfile, ejecutar build/lint y Vitest focal de TenantExportPanel, archiveSha256 y offlineReadPolicy. En PostgreSQL 18 aislado ejecutar el filtro de OfficialCatalogStagingTests, OfficialCurationPersistenceTests, OfficialCurationConcurrencyTests, SyntheticRetirementPersistenceTests y TenantRetirementFencePersistenceTests. Completar las comprobaciones Chrome sintéticas de la tabla. Conservar L3 para el cierre y no aprobar el retiro operativo con el fixture. Producción NO-GO.

## RUN-66 · Blue Studio global y preflight RESET DEV

Base 6e1235ee306936c6402a06525bc064c0719cecc2. Se usaron los tokens y las primitivas existentes. DataTable reemplaza 25 contenedores particulares y usa tabla nativa, región accesible y scroll local, densidad tipada, errores y paginación acordes con cada API. SelectField reaprovecha asociación de etiquetas y ayuda. No se cambió el orden de las consultas, la autorización, los decimales, la impresión ni la reconciliación PF1.

| Superficie | Componentes y evidencia Chromium | Excepciones y pendientes |
| --- | --- | --- |
| Ingreso, entrada, invitación, selectores, onboarding y 404 | Brand, campo/acción principal, PageHeader, Panel y estados. Entrada Owner contrastada con denegación de plataforma válida. | Login Google y alta reales pendientes. |
| Inicio, Caja, POS y contingencia | MetricGrid compacto, PageHeader, estados y diálogos. Inicio poblado con datos sintéticos y POS con caja cerrada, buscador y ticket. Layout POS compacto conserva su composición. | Caja, pagos, impresión y replay completos requieren aceptación de ejecución. |
| Catálogo, categorías, inventario, compras y Excel | DataSection, DataTable, filtros y acciones. Productos con datos, vacío y 503; stock e inventario con existencia exacta de muestra. | Las consultas y opciones de producto son las existentes. Variantes de edición/importación sin operación real. |
| Mercadería, sencillo, personal, reportes, comisiones y auditoría | Directorios, tablas, ordenación de Reportes según su contrato, estados y filtros. Se verificó rechazo visual a Reportes para Cajero y Farmacéutico. | Algunas subconsultas usan respuestas vacías o de error del arnés, sin acreditación transaccional. |
| Notificaciones, configuración, sincronización y lectura offline | Bandeja con alerta, drawer y retorno de foco. Formularios, PageHeader, DataSection y estados de revalidación conservados. | Sin navegador con Service Worker real ni flags PF1 activos en esta comparación. |
| Superadmin · inicio, boticas, propietarios, licencias, catálogo y cuenta | Navegación, métricas, DataTable, filtros de página y wizard. El foco entra al modal y retorna al accionador con Escape. | Sin operaciones de escritura ni publicación de catálogo. |

**L1:** build TypeScript/Vite y ESLint PASS. Vitest focal inicial 215/216 por el cambio de rol del buscador de plataforma. Se conservó su control original; segunda selección 109/109. Total 292 casos distintos PASS, 0 omitidos en esas selecciones. Contraste de 11 pares de tokens PASS. Diferencial comprobado con git diff --check.

**L2 visual:** Chromium 158 real con red interceptada en un origen de prueba, sin escrituras. Matriz de 42 escenarios a 1440, 820 y 360 px y 7 muestras a 320 px. 133 capturas por versión. La pasada del bundle final confirmó cero desbordes de página y errores JS. La inspección visual llevó a acotar Categoría/Estado en móvil y distribuir los KPI compactos en columnas. Los filtros se verificaron sin intersección a 320, 360, 820 y 1440 px. Se comprobaron también foco de entrada y retorno con Escape en modal/drawer, estados poblados y reflow de Productos a 720 px CSS con escala 2 para emular la geometría de zoom. Capturas y galería en backend/obj/run66/galeria.html, local e ignorado por Git. El bundle final contiene index-B6tg6jE1.js e index-BpmoJH1U.css. Persistencia y PWA E4 quedan fuera de este fixture.

**RESET_DEV_BLOCKED:** el 3 de diciembre, PostgreSQL 18.4 en 127.0.0.1:5432 confirmó medipos_dev, 39 migraciones, 62 tablas y 56 con FORCE RLS. El candidato espera 49. La inspección previa confirmó una única identidad Google verificada coincidente con la única entrada de allowlist. Puerto 7243 sin listener, asset candidato instalado/servido NOT_RUN. El S4 histórico preserva usuarios/catálogos completos y no cubre el nuevo alcance. Antes de limpiar, resolver la versión objetivo de DEV y preparar lista de preservación para el esquema resultante, respaldar, ensayar restauración con rollback, aplicar la limpieza y verificar conteos globales mediante el operador autorizado. Ningún proceso, dato, sesión, credencial, política ni esquema fue alterado. PF1 preservado. Producción NO-GO.

## RUN-67 · Reset y actualización DEV

Base del operador f7b8a28c117c8be87a26c069484178df0638c6ef. Autorización expresa de reset y 39→49 únicamente en medipos_dev por 127.0.0.1:5432. El listener 7243 estaba detenido y el preflight confirmó PostgreSQL 18.4, huella del cluster y cero clientes DEV antes de la intervención.

| Control | Resultado |
| --- | --- |
| Respaldo y restauración | Custom-format privado de 598 221 bytes y 62 entradas de datos, SHA-256 6CB0AC586DC366FA4ECEF9764C02EA2EE0956E28E52D9CA3F77EA26D50F67168. ACL del directorio protegidas, usuario de Windows y SYSTEM. El ensayo restauró el archivo completo y cotejó filas, esquema, propietarios, roles y ACL, y acreditó la vuelta al original tras ROLLBACK. |
| Correctivo S4 | La consulta histórica usaba datencoding en vez de encoding. El deparse de PostgreSQL 18 representaba de forma distinta agrupaciones redundantes y el cast de arrays de constantes varchar a text. Se acotó la normalización a esas expresiones de catálogo y se mantuvieron las comparaciones de datos y permisos. Los primeros ensayos abortaron sin commit. |
| Reset y esquema | Ensayo combinado PASS con ROLLBACK y luego COMMIT del mismo SQL. Reconstrucción transaccional del esquema 39 de origen, retención del historial y de la fila exacta de identidad verificada, y aplicación de las diez migraciones oficiales. Los nuevos GRANT quedaron limitados a las tablas y columnas requeridas por sus contratos. La configuración privada, incluida la allowlist de un elemento, coincidió byte a byte con su copia previa. |
| Lectura posterior | 49 migraciones, 67 tablas, 61 con FORCE RLS, cero restricciones sin validar y cero triggers de aplicación deshabilitados. Un usuario Google verificado. Cero boticas, licencias, sedes, membresías, categorías, productos, compras, ventas, cajas, movimientos, invitaciones, eventos offline y auditorías. Comprobación dinámica de cero filas en todas las tablas restantes, excluidos users e historial EF. |
| Runtime y assets | Build .NET y TypeScript/Vite PASS. 33 archivos instalados con SHA-256 comparado. DEV https-local por IPv4/IPv6 loopback, PID de API 24204 en la verificación. Readiness y HTML 200. HTML, index-B6tg6jE1.js, index-BpmoJH1U.css y sw.js servidos coinciden byte a byte. Conexión activa medipos_runtime desde loopback, sin otro rol de cliente DEV. /auth/me y /platform/session dieron 401 anónimo. |
| Sesión y aceptación | El nuevo proceso obtiene un almacén de tickets de sesión en memoria vacío, conservando configuración privada y claves. Queda a cargo del operador limpiar IndexedDB, Cache Storage, Service Worker y almacenamiento local del origen DEV en su perfil separado, iniciar Google y comprobar el directorio vacío. |

Sin escrituras en LAB/QA, CI ni despliegue remoto. PF1 y Blue Studio preservados. **RESET_DEV_VERIFIED · PRODUCCIÓN NO-GO.**

## RUN-68 · Blue Studio UX global y DIGEMID

Base local f7b8a28c117c8be87a26c069484178df0638c6ef con RUN-67 preservado. El cambio de UI se concentra en espaciado, tabla, búsqueda, ayuda y métricas compartidas. Se mantienen los rangos exactos de Reportes/Auditoría, la recuperación por identificador, la elección explícita de producto y el Enter de lectura del POS. Los filtros que solo operan sobre la página se identifican como tales.

| Superficie | Primitivas y comprobación | Límite |
| --- | --- | --- |
| Acceso, selección, incorporación y estructura | Encabezado, tarjetas, campos, estados; sesiones sintéticas y navegación directa | Aceptación Google del operador pendiente |
| Plataforma, boticas, Owners, licencias y catálogo | Directorio, filtro automático, métricas, días al vencer, cuenta en sidebar, recuperación existente | Credencial global, habilitación y aceptación reales pendientes |
| Productos, inventario, compras, POS, caja y transferencias | Tablas, búsqueda compartida, ayuda de inventario, filtro por referencia, carga/vacío/error; lectura directa debounced y protección de las consultas exactas | Impresión física, escáner físico y operaciones comerciales reales no ejercitados |
| Personal, reportes, comisiones, notificaciones, auditoría y sincronización | Tabla/estado/consultas por rol; rangos, permisos y desactualización explícitos | Chromium usa un transporte sintético; no acredita E4 |
| Contingencia e importación | Búsqueda local, estados explícitos, soporte original conservado | Carga real del catálogo oficial pendiente |

**PostgreSQL.** PostgreSQL 18.4 nativo en loopback alto, 49 migraciones y 31 boticas sintéticas. El aprovisionamiento opcional y el resumen existente pasaron. Se comprobaron nombre y Gmail del propietario fuera de la primera página, Gmail designado, vencida/suspendida, cursor, caracteres literales, exclusión del correo de empleado, denegación de SELECT directo de correo y rechazo de la llamada desde el rol comercial incluso con GUC. Los dos clusters de prueba se detuvieron y retiraron. El filtro ampliado devuelve las mismas raíces de botica con una consulta global antes de paginar. Se mantuvieron las lecturas existentes por fila de la página para enriquecer su ficha; no se incorporó otra lectura por fila. El lector opcional exige TLS VerifyFull al mismo destino. La sonda local del SQL usó la identidad del lector en una sesión de pruebas. Build de integración PASS, 7 unitarias de configuración PASS, fixture xUnit TLS/PG NOT_RUN en este diferencial.

**DIGEMID.** La consulta web de expedientes acreditó un canal de consulta, mientras el [manual SISMED, p. 16](https://www.digemid.minsa.gob.pe/catalogacionSismed/assets/documentos/Manual_Usuario_MRV.pdf#page=16) describe la exportación Excel y archivos ZIP desde el acceso registrado. El [comunicado oficial 020-2024](https://www.digemid.minsa.gob.pe/Archivos/Comunicados/2024/ANEXO-COM_020-2024.pdf#page=1) documenta el ámbito del catálogo sectorial SISMED. Queda pendiente el archivo original concreto, versión/fecha, cobertura efectiva, SHA-256 y autorización de reutilización verificable, más roles separados para carga, curación y publicación. Con esa evidencia corresponde fijar el original y el CSV normalizado en el manifiesto PF1, validar, curar y publicar y probar selección en un destino aislado, y recién evaluar carga DEV. Importación, publicación y búsqueda DIGEMID real NOT_RUN. Catálogo operativo sin nuevas filas.


**Frontend.** Build TypeScript/Vite, ESLint y diff check PASS. En Vitest se acreditaron 212 casos focalizados en 11 archivos contando las revalidaciones de los dos fallos iniciales. Se corrigió una carrera real entre cambio de término y cursor en plataforma. La prueba de Compras pasó en la ejecución serial sin cambiar su límite ni aserciones. Las pruebas del filtro comprobaron término más reciente, cancelación, reinicio del cursor, retorno del foco, ausencia de Gmail en la URL visible y cero escrituras. El cálculo de licencia cubrió 8, 7, 1, 0 y fecha inválida.

**Chromium y cambios visibles.** Chrome 158.0.8127.89, transporte sintético, 133 combinaciones de ruta/rol/viewport en el bundle final: 42 escritorio, 42 tablet, 42 móvil y 7 a 320 px. Cero errores de página, desbordamientos globales, superposición de los filtros de Productos y escrituras del arnés. Verificación de teclado y ayuda, limpiar búsqueda, color de licencia y acceso a la acción desplazable en móvil PASS. La tabla móvil pasó de palabras partidas y una fila de 355 px en la iteración intermedia a 142 px, con 24 px de separación encabezado–panel y 16 px de padding de contenido. Galería en backend/obj/run68/galeria.html con 68/68 capturas o enlaces verificados, datos equivalentes y estados poblado/vacío/error. Aceptación visual, escáner e impresión físicos y E4 del candidato pendientes.

**DEV.** Bundle index-zQGskZrX.js instalado en frontend/dist. El mismo proceso 24204 quedó escuchando únicamente en loopback HTTPS 7243. La respuesta de React coincide byte a byte con el build validado (SHA-256 670494CF26C5DBAE0CA56E56568F7E826A0B7B59802A8AE2016C5FFA63AF3574). Los 31/31 assets JS/CSS devolvieron HTTPS 200 y sus SHA-256 coincidieron con el build. También coincidieron index.html y el service worker. Readiness 200 y plataforma sin sesión 401 con metadatos de mismo origen. Se conservaron los assets con hash previos para pestañas existentes y un respaldo de las entradas. El backend desplegado, PF1, la base y sus 49 migraciones conservan el estado de RUN-67.

**Resultado.** BLUE_STUDIO_UX_GLOBAL_CANDIDATO, producción NO-GO. El backend local del candidato deja búsqueda ampliada opt-in, sin activar permisos ni credenciales en DEV. Para habilitarla, validar [el SQL de aprovisionamiento](../../../backend/tools/platform-directory-search.sql), conservar una conexión de plataforma TLS VerifyFull al mismo destino, desplegar el backend validado y probar ambos flags con una sesión autorizada antes de aceptar la capacidad. Queda el flujo real DIGEMID descrito arriba y la aceptación visual del operador.


## RUN-69 · Catálogo DIGEMID y control DEV

Base publicada cc130423821fcd4d09892bce12e16b65b2f3c1f7. Se conservan RUN-67, RUN-68 y PF1.

- **Origen:** archivo descargado por el operador en DIGEMIND/catalogoproductos.xlsx con SHA-256 77c28f67946410bc8944937ee0f6ea8cb4300ac41e203daf4d6141d062da3584. Hoja única Catálogo, título en fila 4, actualización declarada 03/12/2026 11:08:24 AM en fila 6 y cabecera en fila 7. 18.460 registros ACT con códigos únicos, 556 concentraciones vacías. La exportación coincide con el catálogo de productos comercializados del Observatorio; queda pendiente evidencia explícita de reutilización para MediPOS. [DIGEMID, Observatorio de Precios](https://www.digemid.minsa.gob.pe/webDigemid/notas/2025/observatorio-de-precios-de-medicamentos-cuenta-con-catalogo-de-mas-de-16-mil-productos-a-consultar/).
- **RED/GREEN PostgreSQL real:** dos clusters desechables PostgreSQL 18.4, esquema 49 y credencial restringida de importación. RED: los 18.460 códigos numéricos tienen representación XML con sufijo .0; el validador marcó inválidos los 18.460 aunque la estructura y el total eran correctos. GREEN: se eliminó el sufijo de ceros solo en la clave derivada, conservando texto exacto, fila del XLSX y hash original. Normalizado 8.584.382 bytes, SHA-256 64121c0d02fd62230c150bc51f6c981a6eb17b687984dde7d148a817ddaaa1ad, repetido byte a byte. Staging 18.460 = 17.255 válidos + 1.205 inválidos. 2.895 señales de duplicado potencial (solapan invalidaciones). Vista previa 14.559 altas propuestas + 3.901 excepciones; cero registros publicados. Interrupción tras el primer commit de 200 filas, reanudación y replay PASS, dos intentos, sin duplicados de persistencia. Reconciliación por versión, procedencia 18.460/18.460 y denegación al importador del acceso comercial. Proceso de staging medido en 28,3 s en esa ejecución.
- **Candidato:** parser XLSX acotado, imagen decorativa ignorada, DTD, fórmulas y vínculos externos rechazados; se exige hash original y hash normalizado previamente aprobados. El filtro global se aplica en PostgreSQL antes de paginar e incluye nombre, fabricante, ingrediente, concentración y registro sanitario. Preparación de candidatos y corrección de excepciones conservan el contrato anterior. Aprobación/publicación de hasta 25 revisiones verificadas por solicitud con versiones originales y reconciliación persistente vía consulta. La comparación de dos lotes validados excluye duplicados completos y conserva los registros ausentes. Pendientes: flujo masivo de preparación clínica con mapeo comprobado, integración UI de refresh de referencias ya publicadas y búsqueda del código de publicación mediante una proyección comercial mínima.
- **DEV preflight:** 127.0.0.1:5432, PostgreSQL 18.4, medipos_runtime restringido, 49 migraciones, cero boticas y cero referencias globales. TLS del servidor desactivado, sesión sin TLS, lector dedicado ausente; VerifyFull bloqueado. Acreditar certificado, confianza y alcance del cambio sobre el cluster antes de aprovisionar la conexión y habilitar los flags GlobalOverview y DirectorySearch.


- **Publicación y comparación sintéticas:** PostgreSQL 18.4 aislado, credenciales separadas. Segunda versión con 1 alta, 1 cambio, 1 igual y 2 filas repetidas en excepciones. Publicación con revisión aprobada, replay de la misma constancia y consultas por nombre, IFA, concentración y registro PASS. Una referencia sintética, cero boticas y lotes. Los tres clusters de prueba se detuvieron y retiraron.
- **Validación local:** 147/147 .NET y 76/76 Vitest focalizadas; build API, build TypeScript/Vite, ESLint y diff check PASS. Chromium sintético PASS en 133 combinaciones de ruta, rol y viewport. En escritorio, tablet y móvil se verificaron la búsqueda y la apertura del formulario de adopción por Owner, sin escrituras. El XLSX conserva el SHA-256 original y está excluida de Git.
- **DEV actualizado:** PID 20280, loopback HTTPS 7243, readiness 200, sesión/directorio de plataforma sin autenticación 401 y API de carga oficial 404 con flag apagado. Los 32 assets React y las entradas HTML/SW coinciden con el build. JS index-v6KBysty.js. API SHA-256 96C07D2012E0D193DF7B06C30FEAB79B6B3C6D6C546D800718DD4F277D994218. HTML SHA-256 773B8B5DADA9C0227D6855BFA4ED7C2288B9147F25893B4BC065890037C5E142. Después del reinicio se verificaron 49 migraciones, cero boticas y cero referencias. Sin cambios de esquema, SQL de mantenimiento ni publicación en DEV.

## RUN-70 · Directorio y catálogo operativo

Candidato local sobre `6a87c5bf9d6f09009bea046eeae5ff1e1246818a`. Sin L3. Se conserva RESET_DEV_VERIFIED y la evidencia previa por SHA.

| Frontera | Evidencia diferencial |
|---|---|
| Directorio en PostgreSQL 18.4 aislado | PASS con 32 boticas sintéticas. Búsqueda de propietario más allá de la primera página; alcance pendiente y licencias antes de LIMIT; vigentes, vencidas, por vencer, suspendidas y restringidas según reloj del servidor; escape literal; GUC falsa y lectura directa rechazadas al runtime. |
| Catálogo PostgreSQL 18.4 aislado | RED de traducción LINQ del historial, GREEN con proyección SQL antes de materializar. PASS diferencia por versión, historial real, excepciones antes de paginar, replay de preparación y publicación, búsqueda exacta por código publicado, negativo de código no publicado, denegación de acceso a la tabla cruda. Una referencia sintética y cero lotes. |
| XLSX real, solo determinación local | SHA original RUN-69 intacto. 18.460 filas, 14.559 propuestas y 3.901 excepciones combinadas. 649 concentraciones ambiguas, 556 datos farmacéuticos incompletos, 2.895 coincidencias potenciales; los grupos se solapan. Cero duplicados de código y cero filas exactas repetidas según el adaptador. «Válida» en staging describe la forma de la fila; la publicación requiere identidad, categoría y datos farmacéuticos acreditados. |
| DEV | 49 migraciones, cero boticas y referencias globales. El clúster aloja LAB y tiene TLS apagado. Instalar TLS/VerifyFull para el lector dedicado requiere autorización específica de clúster. Se conserva el runtime comercial restringido. |
| Procedencia | La fuente institucional identifica el catálogo de consulta pública del Observatorio. Sigue sin verificarse la autorización de reutilización comercial para la descarga exacta. No se publicó el XLSX en DEV. [DIGEMID](https://www.digemid.minsa.gob.pe/webDigemid/notas/2025/observatorio-de-precios-de-medicamentos-cuenta-con-catalogo-de-mas-de-16-mil-productos-a-consultar/). |
| L1 candidato final | 122/122 Vitest focalizados en ejecución serial; reejecución anterior con carga concurrente produjo timeouts y expectativas anteriores de navegación. 50/50 pruebas HTTP .NET con sesión sintética y puertos de persistencia dobles. Build .NET con cero errores y advertencias, TypeScript/Vite, ESLint y git diff --check PASS. |
| Chromium con transporte sintético | 30 observaciones del bundle exacto, 10 por dispositivo en 1440, 820 y 360 px; 0 desbordamientos de la página y 0 errores de script. Boticas, Propietarios pendientes, Licencias, diálogo de importación, estado con publicación, Productos, Personal e Inventario de Owner, Inventario farmacéutico y POS de Cajero. Categorías y foco/cierre del diálogo comprobados en cada tamaño. Sin certificar el flujo autenticado contra DEV en esta prueba. |
| HTTPS DEV tras instalación | PID 16140 en 127.0.0.1/::1:7243. Readiness, HTML de plataforma y 31 assets HTTP 200 con SHA-256 cotejado. Entrada `index-DmLKF7Xc.js`. API SHA-256 `D68A56CDBE85E6E592711C36D7F562026D98023B73968259DED93630A7DD9D13`. Sesión y productos anónimos 401. Fuentes/versiones oficiales 404 por configuración. PostgreSQL posterior confirma 49 migraciones, cero boticas y referencias. |


**Actualización manual.** Cuando el administrador haya registrado la fuente, versión, permiso, huellas y autoridades separadas, entra a **Catálogo global → Medicamentos → Importar catálogo** o **Actualizar catálogo**. Selecciona el XLSX aprobado y valida. Revisa los conteos de diferencias y abre **Revisar excepciones** para los registros con incidencias. El revisor prepara las filas de su lote y aprueba la cola **Listos para aprobar** una vez verificadas. El publicador confirma la cola **Aprobados para publicar**. Si se pierde el acuse, consulta la versión o las revisiones originales. **Versiones publicadas** permite comprobar la procedencia de las altas. El botón de actualización permite validar y comparar el insumo. Vincularlo a OfficialRefresh requiere fuentes exactas aprobadas con fecha oficial verificable para el lote original y su sucesor. El endpoint actual de staging envía PublishedAtUtc nulo y el dominio rechaza refresh_source_order_unverified, por lo que no se usa la hora de descarga como sustituto. La adopción comercial persistida y el recorrido autenticado en el mismo candidato quedan sin aceptar.

**Pendientes PF1.** Se mantienen retiro y restauración operativos, custodia y requisitos externos del registro firmado, así como la aceptación integral de los circuitos con flags. Producción NO-GO.


## RUN-71 · Desbloqueo operativo DEV

Base `2ee1c8505108eac9ef3965183266ef0861ca119f`. Se conserva la evidencia RUN-69/70 sin reprocesar el XLSX.

| Frontera | Resultado diferencial |
|---|---|
| PostgreSQL de DEV | 18.4, 49 migraciones, cero boticas y referencias globales. `medipos_runtime` sin CREATEROLE, superusuario ni BYPASSRLS. FORCE RLS activo en licencias, membresías y asignaciones Owner. Leer la procedencia oficial desde el runtime devuelve SQLSTATE 42501. |
| Lector administrativo | BLOCKED. TLS apagado y VerifyFull rechazado. Funciones de resumen/directorio y login dedicado ausentes. Ningún login delegado no superusuario con CREATEROLE y ningún propietario elegible. El PGDATA sirve también LAB, y pg_hba vigente usa SCRAM loopback. Ausencia de conexiones LAB al inspeccionar no autoriza recargar el clúster. [Plan reversible](../../BACKUP_RECOVERY_RUNBOOK.md). |
| Autenticación | El controlador de Chrome se detuvo al no poder establecer la URL de la ventana de Windows. Sesión del operador, acceso por roles comerciales y aceptación de `ScopeAvailable=true`, NOT_RUN. Los casos HTTP de prueba usan OIDC sintético. |
| Manifiesto DIGEMID | El archivo conserva el SHA-256 RUN-69. Windows registra el origen `https://opm-digemid.minsa.gob.pe/`, sin enlace canónico de descarga ni licencia. La resolución de DIGEMID acredita el uso del catálogo del Observatorio para obtener códigos y remitir precios. Sigue faltando evidencia para la carga DEV y para la reutilización comercial del XLSX exacto, así como su fecha oficial de publicación. La hora de exportación no se toma como fecha oficial. [Fuente institucional](https://www.digemid.minsa.gob.pe/Archivos/Resoluciones/DFAU/2021/RD_DFAU_030_2021.pdf) |
| Candidato de actualización | El manifiesto fija `SourcePublishedAtUtc` en UTC junto con versión y SHA-256. Los tres clientes administrativos exigen usuarios distintos y TLS VerifyFull. En Catálogo se ofrece actualización por identidad publicada exacta, revisión con versión observada y aplicación separada. El motor preserva precios, stock, snapshots e identidad clínica. La preparación y publicación de altas usan los lotes acotados existentes. Adopción comercial real y actualización persistida del nuevo candidato, NOT_RUN. |
| L1 y HTTP focal | 49/49 Vitest y 113/113 .NET, cero fallos u omitidos. Build backend/TypeScript/Vite y ESLint focal PASS. El caso del navegador simulado pierde el acuse de preparación y recupera la revisión original con un solo POST. HTTP con OIDC sintético valida identidad del candidato observado, CSRF y separación de alcances, sin PostgreSQL. |
| Instalación DEV | PID 16164, readiness y HTML por HTTPS 200, 31 assets cotejados por hash. Bundle `index-CBDZ2lui.js`, API SHA-256 `626FF0B170D66FCCB76F859F0B33B84DE1A43A099694FD64C587372E0586A002`. Sesión y directorios anónimos 401; DIGEMID 404 desactivado. PostgreSQL después de la instalación conserva 49 migraciones, cero boticas y cero referencias. |


**Siguiente recorrido cuando se acrediten los insumos.** Registra en la configuración privada las tres conexiones limitadas con TLS VerifyFull, las identidades permitidas y el manifiesto exacto con referencia/permiso, versión, SHA-256 original y normalizado y fecha oficial. Tras activar el módulo, selecciona la versión en Catálogo global, valida, revisa las diferencias y prepara/aprueba el lote. Si corresponde a una referencia publicada, abre su candidato, revisa los cambios y aprueba la actualización antes de aplicarla desde la cuenta con alcance de publicación. Cualquier cambio clínico o de identidad queda fuera de la aplicación de metadatos. Ante pérdida de respuesta consulta la revisión original. No cargar DEV hasta verificar gobernanza y validar con PostgreSQL aislado autorizado.
## RUN-77 · F01 y navegación de sesión

Base `67e13091089cb3e84af8cca6eab007b7a957db38` más diferencial local; RUN-76 conservado. [Protocolo específico](../../MEDIPOS_RFA2_EJECUTABLE.md). No commit/push/dispatch/reset/reimportación. Producción NO-GO.

- **L2 aislado PASS:** `MEDIPOS_E2E_MODE=foundations`, `MEDIPOS_E2E_POSTGRES_BIN=C:/Program Files/PostgreSQL/18/bin`, build servido de RUN-76, manifiesto `9dfc6efc321bddd9b3b2e7879c84d990cf8a1a17f4b53985aa57517e3167a52c`. `dotnet .../MediPOS.E2E.dll -result-xml backend/obj/run77/f01.xml`: 24/24, cero fallos/omisiones; PostgreSQL 180004, runtime sin superusuario/BYPASSRLS/CREATEDB/CREATEROLE, esquema migrado solo en clúster efímero. Chrome mediante Microsoft.Playwright .NET. Alta mínima y límites en UI, HTTP 201, constancia, replay 200 misma clave/tenant, una licencia, cero membresías antes del reclamo; callback OIDC firmado con PKCE, Owner persistido y auditado; Owner no accede a plataforma y Superadmin carece de membresía comercial.
- **Diagnóstico del arnés:** no hay Docker. Adaptador opt-in usa binarios PostgreSQL existentes, directorio nuevo y puerto alto loopback, credenciales aleatorias y limpieza acotada; no admite connection string externo. Fallos iniciales: marcador Windows `__COMPAT_LAYER`, pipes de pg_ctl, TLS de Schannel y serialización de JsonElement. Se reutilizaron arranque nativo, cargador PFX del host HTTPS existente y puente JSON textual. No se relajan roles, RLS, CSRF ni comprobaciones del negocio. Los intentos previos son FAIL del arnés, no PASS del producto.
- **L1 navegación PASS:** confirmación residual tras revocación de sesión reproducida: 9 PASS/1 FAIL en NavigationSafety. Correctivo deja avanzar el bloqueo capturado cuando ya no hay identidad; conserva guardas con sesión activa. Vitest final 67/67 (NavigationSafety, NewTenantDialog, PlatformPage); build E2E 0 advertencias/errores. Logs/XML en `backend/obj/run77` (no versionados).
- **DEV real parcial:** Google Superadmin → consola; alta `Botica Simulación RUN-77`, Trial 7 días/cupo 2, confirmada por constancia `14677fdc-c76c-464b-98d8-84e8b82458e7`. No reclamar desde otra cuenta. Owner ya designado seleccionado por el operador; aceptación con esa sesión pendiente. API efectiva PID 12832, `backend/obj/run76-repair/api-candidate`, DLL SHA256 `7ec7808feb5d581af243236cebf2135e4b6b73146a47fc139e168e066bfcd025`; SPA/SW coinciden con dist por HTTPS, readiness 200 y plataforma anónima 401. SQL READ ONLY TLS con medipos_runtime: PostgreSQL 18.4, 49 migraciones, 6437 referencias y 6437 perfiles; 2 categorías. Runtime no acredita ausencia de invitaciones protegidas por RLS. Catálogo sin reimportar.

| UC | Variante | UI | HTTP | PostgreSQL | Consumidores | Resultado | Prueba reutilizable |
|---|---|---|---|---|---|---|---|
| UC-PLA-14/06/07; UC-ACC-12–15/17/27 | Alta mínima/invalidación/replay/reclamo | Playwright real | 201/200/403 | licencia única, Owner/auditoría | plataforma y directorio comercial | PASS aislado; Owner DEV pendiente | CashPilotTests.Foundations |
| UC-PLA-02; UC-ACC-16 | Revocación con navegación bloqueada | DEV reprodujo; Vitest RED/GREEN | logout existente | sin cambio | entrada | PASS L1; instalación pendiente | NavigationSafety.test |

### F02 · Estructura y personal

Misma base/diff, PostgreSQL 18.4 nativo efímero y build de F01. `f02.xml`: 24/24 PASS, 46,076 s. `CashPilotTests.Structure` recorre desde el Owner reclamado: formulario vacío bloqueado, entidad fiscal y primera sucursal en un compromiso de UI, segunda sede, relectura tras recarga, aviso de cupo y POST adicional HTTP 409 sin tercera sede. PostgreSQL acredita una entidad y dos sucursales con FK correcta. Personal: designación Gmail desde UI, sede/rol Cajero y siete ventanas, callback Google firmado, acceso React POS; API niega otra sede, mantenimiento y plataforma. Persistencia: una membresía Cajero, una asignación, siete horarios y Owner original único. RUC `123` es fixture histórico explícitamente sintético; el contrato actual solo exige texto, no se atribuye validación tributaria. DEV de estos pasos pendiente de sesión Owner real.

| UC | Variante | UI | HTTP | PostgreSQL | Consumidores | Resultado | Prueba reutilizable |
|---|---|---|---|---|---|---|---|
| UC-ACC-18–23/26/28 | Primera/segunda sede, cupo, Gmail/turno | Playwright real | 201/200/409/403 | FK, cupo, rol/sede/7 ventanas | directorios, configuración y POS | PASS aislado; DEV pendiente | CashPilotTests.Structure |

### F03 · Adopción, presentaciones y recuperación

Base/diff RUN-77, frontend compilado aislado con manifiesto `706cad8b29db66842eb8a1f0b117afcd41b131907c983541570348a96cab72a9`. `f03.xml`: 24/24 PASS, 65,634 s, cero fallos/omisiones, PostgreSQL 180004 y Chrome con Microsoft.Playwright .NET. `CashPilotTests.Adoption` añade al circuito F01/F02:

- Mínimos por UI, precio inválido bloqueado, SKU ausente del formulario y asignado en servidor, categoría visible, metadatos farmacéuticos heredados y precio exacto 1.2345. Variante completa con mayorista 1.2345, minorista 2.3456 y barcode de fixture `SCANNER-RFA-TEST`; no EAN inventado ni cambios a la referencia.
- Presentaciones explícitas base 1/caja de prueba 10, PUT versionado 200 y versión obsoleta 409. El factor es dato declarado del fixture, no inferencia desde DIGEMID. La búsqueda operacional consume unidades y saldo cero.
- Acuse abortado **después** de HTTP 201 real; recarga y consulta de constancia original recuperan el SKU sin nuevo POST de UI. Replay devuelve el mismo producto; cambiar sucursal o payload con la misma clave da 409. Dos peticiones concurrentes de una intención convergen a un producto y una auditoría (201/replay o 409 en curso); la constancia resuelve el resultado.
- SQL runtime: tres productos y tres SKU distintos, tres auditorías de alta; FK/procedencia/categoría/registro copiados; cero lotes, movimientos y compras. Referencia sin barcode privado. Reflow sin desborde global a 320/390/768/1366. Negativa Cajero al mantenimiento preservada.

SKU automático tuvo RED 1/1 (`sku-red.xml`, request.invalid) antes del cambio; GREEN focal final 66/66 .NET (dominio/aplicación/HTTP/constancias). Vitest catálogo 38/38 y F01/navegación 67/67, TypeScript/Vite y ESLint focal PASS. No se ejecutó CI full. El primer F03 terminó en FAIL del contador del arnés: incluía dos POST explícitos de replay/denegación junto a los dos de UI; se fijó la frontera antes/después de recuperación, conservando el conteo exacto de cuatro y SQL. Captura/traza sintética local en `backend/obj/run77/f03-failure.*`; no es un fallo comercial.

| UC | Variante | UI | HTTP | PostgreSQL | Consumidores | Resultado | Prueba reutilizable |
|---|---|---|---|---|---|---|---|
| CAT-05/07/10 | Adopción mínima/completa | formulario real | 201 | SKU/FK/metadatos/precios/barcode | directorio/detalle | PASS aislado; DEV pendiente | CashPilotTests.Adoption |
| CAT-08/13/14 | Presentaciones explícitas | editor real | 200/409 | conjunto versionado | búsqueda operacional, saldo 0 | PASS aislado | CashPilotTests.Adoption |
| CAT-21; ACC-24 | Pérdida, recarga, replay/carrera | navegación/recuperación | 201/200/409 | producto/constancia/auditoría únicos por intención | caché/detalle/recuperación | PASS aislado | CashPilotTests.Adoption; ProductsPage.test |

### Datos y decisiones diferenciales

| Circuito | Clasificación de atributos actuales y cadena verificada |
|---|---|
| F01 | Nombre, destinatario, cupo y plan obligatorios (plan/cupo con valor inicial); actor contextual de sesión; clave automática; inicio y fin calculados en servidor/UTC; licencia automática; membresía condicional al callback Google verificado. NewTenantForm → payload/with-owner → CreateTenantIdempotently → PostgreSQL → plataforma/admisión. |
| F02 | Razón social/RUC/nombre de sede obligatorios; entidad seleccionada/contextual; licencia/cupo calculados; email/rol/sedes/ventanas obligatorios para Gmail; usuario/membresía automáticos al reclamo, históricos al desactivar. TenantStructure/GmailDesignationsPanel → endpoints → handlers → tablas/FK/horarios → directorios y POS. |
| F03 | Nombre/tipo/categoría/marca/composición/concentración/forma/vía/registro heredados; SKU automático en servidor para adopción actual (manual legacy compatible); minorista obligatorio, mayorista/barcode opcionales privados; activo inicial automático editable; nombre/factor de presentación condicionales y explícitos; costo/stock calculados desde operaciones legítimas, nunca campos de alta. CreateProductForm → from-global → handler/constancia existente → PostgreSQL → detalle/búsqueda. |

Se corrigieron tres brechas demostradas de adopción: código manual frente al SKU solicitado, categoría no visible en el formulario y barcode privado no capturable. Se conserva el contrato legacy y se documenta la extensión en SPEC. Sin nueva infraestructura productiva ni migración. Propuesta comercial pendiente: validar RUC con 11 dígitos/dígito verificador antes de persistir, sin asumir una consulta SUNAT; el contrato vigente solo exige texto. No se cambió esa regla ni se atribuye validez tributaria al fixture.

### Candidato instalado y aceptación pendiente

Código/test/README del árbol local fijado por `backend/obj/run77/code-manifest.json`, SHA256 `29fcca7bd4598b5542e85913a4b8ff4e008144dbf1544986044381ed899ee389`, sobre HEAD `67e13091089cb3e84af8cca6eab007b7a957db38`. No es un commit nuevo ni una certificación integral. Publish Release local PASS. DEV HTTPS 7243 instalado y cotejado: PID 16304, DLL SHA256 `ece3146be4bb12132c2730b6d5cefd9b3a09f44260f7c2f6b03cfc45b9f27a5f`, `index-nJmcOt8n.js`; 32 assets, HTML y SW coinciden con el candidato. Readiness/SPA 200, plataforma anónima 401. Listener PostgreSQL 5434/PID 16156, listeners ajenos y hash de configuración privada sin cambios. SQL READ ONLY TLS posterior: 6437 productos, 6437 perfiles, 49 migraciones y cero privilegios elevados del runtime. Sin reimportación, migración operativa ni cambios LAB/QA/producción.

La primera instalación falló en el script: PowerShell convirtió el respaldo nulo de File.Replace en ruta vacía. No sustituyó los archivos de entrada, pero detuvo el API anterior. Se restauró inmediatamente el ejecutable previo verificado (PID 9672, readiness 200), se corrigió el respaldo explícito y se completó la segunda instalación con las verificaciones anteriores. Logs locales `install-first-failure.log`, `install.log`; respaldo de entradas y ejecutable previo conservados para rollback.

**PENDIENTE_ACEPTACIÓN_DEV:** el operador eligió el Owner ya designado. Su login Google es necesario para reclamar la botica RUN-77 y ejecutar sede/personal/adopción DIGEMID con sesión real; esos pasos no reciben PASS DEV de las pruebas aisladas. Datos de simulación DEV conservados, sin repetir alta ni catálogo. Producción NO-GO.

### Reanudación DEV · 5 dic. 2026

HEAD `df5e7f01d4254634d4e6fdce34736c0b43e90689`. Coinciden 28/28 archivos con el manifiesto RUN-77. Playwright vio la consola Superadmin, la designación de RUN-77 en «Propietarios pendientes» y un selector comercial sin membresías para esa sesión. Cerrar sesión volvió directamente al login con `index-nJmcOt8n.js`. PostgreSQL 18.4 por TLS y `medipos_runtime` confirmó dos boticas y 6.437 referencias y perfiles. La lectura en el contexto de RUN-77 devolvió cero entidades, sedes, membresías y productos. Reclamo Owner, escrituras F02/F03, consumidores y comprobación de aislamiento entre boticas siguen pendientes de la sesión designada.

**Brecha RUC (UC-ACC-22).** La interfaz comprueba texto no vacío y `LegalEntity.Create` valida presencia y recorta espacios. Ni interfaz ni dominio comprueban 11 dígitos o dígito verificador. La prueba aislada previa persistió `123` y esta reanudación confirmó el código. La reproducción por formulario DEV queda pendiente del Owner.

**Usabilidad SKU (UC-CAT-10).** Revisión estática. El SKU generado tiene 35 caracteres (`MP-` y 32 hexadecimales), se muestra en listado y detalle y sirve para búsqueda. La longitud dificulta transcribirlo a mano. Queda pendiente verificar lectura, copia y búsqueda real en los consumidores DEV.

### Aceptación DEV con Owner real · 5 dic. 2026

HEAD `df5e7f01d4254634d4e6fdce34736c0b43e90689`, código instalado `29fcca7b…ee389`, API 7243/PID 16304 y bundle `index-nJmcOt8n.js`. Playwright en la sesión real del operador y PostgreSQL 18.4/5434 en `BEGIN READ ONLY` con TLS VerifyFull y `medipos_runtime`. Se conservaron el histórico y los resultados aislados. No se ejecutó ninguna suite nueva.

| UC | Variante | UI | HTTP | PostgreSQL | Consumidores | Resultado | Prueba reutilizable |
|---|---|---|---|---|---|---|---|
| ACC-27/25, PLA-02 | Reclamo y ámbitos del Owner | Ambas boticas aparecen como Propietario después del login Google informado por el operador | `/platform/session` 403 `access.platform_denied` | 1 Owner activo en RUN-77 | Selector comercial | PASS DEV para la sesión observada | Foundations |
| ACC-19/21/22/23/26 | Entidad, primera sede, segunda sede y cupo | Botón bloqueado sin campos y sin RUC, entrada automática, recarga y cupo 2/2 | Resultado confirmado por la aplicación | 1 entidad, 2 sedes enlazadas a la misma entidad, Trial con cupo 2 | Inicio y Configuración | PASS DEV para creación/vínculo/cupo visual. Brecha RUC separada | Structure |
| ACC-07/08/09/11, ACC-04/05 | Invitación de Cajero | Rol seleccionado, enlace confirmado y estado «Esperando aceptación» | GET devuelve una invitación `cashier/pending_acceptance`, sin membresía resultante | La consulta runtime sin actor no ve invitaciones protegidas | Panel Invitaciones | PASS DEV emisión y relectura. NOT_RUN aceptación, aprobación, asignación y horario por falta de segunda identidad real. Gmail preautorizado no se ofrece en esta sesión DEV | Structure cubre la variante Gmail aislada |
| CAT-05/07/10 | Adopciones mínima y con opcionales | Precio vacío/negativo bloqueado, SKU automático, categoría y registro visibles | Detalle propio devuelve ABUFENE después de guardar | Dos SKU distintos, precios exactos, opcionales según variante y herencia contrastada contra referencia/perfil | Listado y detalle tras volver a entrar | PASS DEV | Adoption |
| CAT-08/13/14 | Presentación base y búsqueda | Nombre obligatorio, factor fijo 1, ambas presentaciones guardadas | GET versionado 33585 y 33587, una Tableta activa/base en cada producto | Dos factores `1.000000000000`, 0 lotes, movimientos y líneas de compra | POS encontró ABUFENE por SKU con stock vendible 0. Inventario encontró y seleccionó ALICAM FORTE por etiqueta privada | PASS DEV | Adoption |
| CAT-07/08, ACC-25 | Aislamiento con el mismo Owner miembro de ambas boticas | Catálogo de Boticas SAS sin coincidencias para SKU RUN-77. POS de SAS sin coincidencias para etiqueta privada | Detalle de ABUFENE bajo Boticas SAS devuelve 404 `catalog.product_not_found`. Ámbito propio devuelve el producto | 0 coincidencias en el ámbito SQL de SAS | Catálogo y POS | PASS DEV para los identificadores verificados | Adoption |

**Datos conservados para F04–F05.** Botica Simulación RUN-77 `01a2470a-6834-7a06-a29f-5b134e3c333b`, Entidad Fiscal Simulación RUN-77, Primera sede RUN-77 `01a24745-736f-7cd3-97e7-4c677df1c509` y Segunda sede RUN-77. ABUFENE (`EN02685`, SKU `MP-01a247472a2370cfb4730dc959fdb6b8`) se guardó a S/ 1.2345, con mayorista y barras nulos. ALICAM FORTE (`EN06909`, SKU `MP-01a247478efd7dbabe78b5931f90aae6`) se guardó con minorista S/ 2.3456, mayorista S/ 1.2345 y etiqueta privada de simulación `RUN77-BARRAS-01`. Es una etiqueta local. Las dos unidades base son Tableta y el catálogo conserva 6.437 referencias y perfiles. El siguiente paso de Compras crearía un borrador y corresponde a F04.

**Brecha RUC reproducida en DEV.** Con razón social y sede llenas, el RUC vacío bloqueó el formulario y `RUC-INVALIDO` lo habilitó. Se guardó deliberadamente `00000000000` como marcador fiscal de la entidad de simulación y se confirmó su persistencia con SQL. El modelo vigente admite identificadores de simulación y las pruebas del formulario los usan. Se mantiene registrada la decisión pendiente de una regla fiscal para altas reales, junto con su compatibilidad con el historial. El marcador no debe usarse como RUC para flujos fiscales.

**Usabilidad SKU verificada en DEV.** El código completo se ve en listado y detalle, y la búsqueda exacta funciona en Productos y POS. La ficha carece de acción «Copiar SKU». Sus 35 caracteres hacen incómoda la transcripción manual. Esta limitación no impidió el escenario. No se cambió el contrato de RUC ni de SKU en la aceptación. Producción NO-GO.

El enlace efímero de Cajero no se guardó ni se compartió. El registro pendiente documenta la aceptación anterior y queda sujeto a conciliación en el cierre de Personal por Gmail.

## RUN-77 · F02 Personal mediante Gmail

Candidato local sobre `7a4a2f7319653844c190de6be8d1fa7216327013`. El alta requiere nombres, apellidos, Gmail, rol, sede y horario de Lima. Se preselecciona la sede actual y se aplican ventanas a varios días en una acción. Los nombres se guardan en la designación y la membresía de la botica. Las nuevas designaciones quedan revocables sin fecha de caducidad. Las históricas conservan su vencimiento. La ruta de alta legacy devuelve 405. Aprobación y aceptación por ticket devuelven 404. Consulta y revocación históricas conservadas para Owner.

**L1.** Build API y E2E, TypeScript/Vite, ESLint y EF sin cambios de modelo pendientes. Pasaron las 39 pruebas HTTP de autenticación y retiro de enlaces, las 30 de Vitest Personal y un caso focal adicional que oculta los Gmail cacheados tras HTTP 403. Los primeros focales detectaron un mensaje de conciliación duplicado en el diálogo cerrado y dos aserciones que buscaban el botón de Owner retirado. La recuperación pasó sin repetir el POST y la ficha de Owner se verificó sin acciones de cambio de estado.

**L2 aislado.** `MEDIPOS_E2E_MODE=personal`, Microsoft.Playwright .NET, Chrome HTTPS, OIDC sintético firmado y PostgreSQL 18.4 efímero con `medipos_test_runtime`. `backend/obj/run77-personal/personal-final.xml` acredita 24/24, 76,560 s y marcador `RFA F02 PERSONAL PASS`. Manifiesto SPA probado `2af4047f73d57749b96335ffd7675b0e67436ca994563531f29c2a1ace692c36`. Los primeros intentos localizaron un requisito del fixture de Owner con correo previamente verificado y un localizador de Apellidos que coincidía con el modal cerrado. El candidato de instalación incluye también el ajuste del texto de estado y la supresión de resultados cacheados ante fallos de lectura del listado Gmail.

| UC | UI y HTTP | PostgreSQL y consumidor | Resultado |
|---|---|---|---|
| ACC-28/29 | Alta de Cajero y Farmacéutico en un modal, nombres y sede actual, horario aplicado a siete días, recarga de pendientes, reclamo OIDC | Gmail pendiente sin identidad previa. Una membresía Cajero enlazada a una designación consumida, una sede y siete ventanas. Cajero abre POS y Farmacéutico lee Inventario | PASS aislado. DEV pendiente |
| ACC-04/05/14 | Otra sede y botica denegadas. Plataforma y Personal denegados al Cajero. Inicio inclusivo y fin exclusivo en Lima, cambio de turno y suspensión de licencia | Lecturas de acceso del servidor sobre el turno reemplazado y licencia suspendida del fixture | PASS aislado. DEV pendiente |
| ACC-03/30/31 | Renombrado, desactivación y reactivación desde Personal, revocación del pendiente y bloqueo HTTP 403 de mutación cruzada o elevación a Owner | Relectura del directorio, cierre de sesión de la membresía desactivada, nuevo acceso tras reactivación, auditoría de mantenimiento y revocación | PASS aislado. DEV pendiente |

**DEV.** PostgreSQL `18.4`, conexión TLS `VERIFY-FULL` de solo lectura como `medipos_runtime`, 49 migraciones, 0 columnas de nombres y permisos vigentes de actualización de membresías, inserción y transición de estado Gmail. Personal en el navegador redirigió al login de Google. Revocación histórica, alta de Kevin como Cajero, primer ingreso manual y comprobación DEV de su membresía quedan pendientes. El operador tiene disponible el SQL generado `backend/obj/run77-personal/49-to-50.sql`, SHA-256 `0015AAE8576447AEFB0AB42D7239837947019902BD8CE7F1645BDFCCE19774E3`, para la migración `20261205200000_AddTenantWorkerProfiles`. Candidato preparado en `backend/obj/run77-personal/api-candidate` y `frontend-candidate` dentro del mismo directorio. Requiere `Authentication:Google:PreauthorizedEmployeeInvitations=true` en DEV. Se conservaron las dos sedes, los productos y sus presentaciones de RUN-77. Producción NO-GO.

### Instalación autorizada y conciliación DEV

Base auditada `cd447330278bcf8aef80ded3a900d84d34760c6e` con árbol limpio al inicio. `pg_controldata` confirmó el identificador físico `7715467208234314412`, igual al registrado en el aprovisionamiento. `psql` en solo lectura confirmó `medipos_dev`, PostgreSQL 18.4, loopback IPv4 5434, TLS VerifyFull y 49 migraciones, con `20261201010000_AddTenantExportParts` como última. Las cuatro tablas de identidad/auditoría inspeccionadas mantienen RLS y FORCE RLS. En 7243 respondió readiness 200 y se sirvió el bundle previo `index-nJmcOt8n.js`.

Se cotejaron los hashes del candidato y se revisó el SQL incremental. El archivo usa una sola transacción y añade columnas y restricciones sin reescritura explícita de datos, cambios de políticas ni de grants. Las tablas objetivo pertenecen a `postgres`, con `NOLOGIN` y contraseña retirada por el cierre de RUN-72. La consulta de roles devolvió cero logins superusuario o miembros del rol propietario. El dump histórico de RUN-72 coincide con el hash registrado y `pg_restore -l` reconoce 1.107 entradas. El archivo precede a los datos actuales y no acredita un punto de recuperación vigente. Migración, instalación y activación de Gmail pendientes del canal administrativo. Las suites aprobadas se reutilizaron.

Playwright en sesión Owner de Botica Simulación RUN-77 comprobó dos invitaciones históricas vencidas de Cajero. Revocó ambos registros con el motivo de cierre RUN-77 y releyó tras recargar dos revocadas y cero vencidas. La UI confirmó que la revocación no creó membresías. Después, PostgreSQL TLS mostró 6.437 referencias y 6.437 perfiles, dos boticas visibles y, en RUN-77, una licencia, dos sucursales, dos productos y una membresía activa. Quedan pendientes el alta de Kevin, el reclamo Google real y la aceptación de Personal en el candidato. F02 abierto. Producción NO-GO.

### Corrección operativa de Personal en DEV

Base `cd447330278bcf8aef80ded3a900d84d34760c6e`. El PID 17680 ejecutaba la API desde `run76-repair/api-candidate` y servía `frontend/dist` con `index-nJmcOt8n.js` y SW `medipos-shell-b55621c69ad7aac697cc`. El fallo reportado correspondía a la versión efectivamente servida. La navegación del SW usa red primero y el HTML responde con `Cache-Control: no-store`.

Respaldo físico en frío `run77-f02-recovery-20261205T234245Z/data` en el directorio privado del clúster DEV. Origen y copia verificados con estado de apagado limpio, identificador físico `7715467208234314412` e igualdad SHA-256 en los 1.789 archivos. SQL incremental revisado y aplicado con PostgreSQL en modo local de mantenimiento. Tras arrancar, TLS VerifyFull en 5434 confirmó 50 migraciones y `20261205200000_AddTenantWorkerProfiles` como última. `postgres` conserva `NOLOGIN`, las cuatro tablas inspeccionadas conservan FORCE RLS y el runtime tiene lectura e inserción para nombres de designación y actualización para nombres de membresía según sus permisos.

API DEV PID 7340, flag Gmail habilitado en el proceso, readiness 200 y conexiones a PostgreSQL solo en 5434. La huella de los listeners 5432 y 7343 permaneció igual. HTML, SW `medipos-shell-666a9db09e0738018435` y 32 assets cotejados con el candidato. Playwright recargó y verificó que el DOM referencia `index-CZZf1MYh.js`. El reinicio terminó la sesión anterior. Pendiente autenticar Owner, capturar el formulario, verificar las autorizaciones, registrar a Kevin y comprobar su reclamo real.

Inventario previo al alta de prueba y posterior a la instalación en RUN-77. Un Owner activo, cero trabajadores, cero asignaciones, cero ventanas de trabajadores, cero designaciones Gmail y dos invitaciones históricas revocadas. Se conservan dos boticas visibles, una licencia de RUN-77, una entidad fiscal, dos sucursales, dos productos, dos presentaciones y 6.437 referencias DIGEMID con sus perfiles. Producción NO-GO.

### Corrección del formulario bloqueado en DEV

Playwright reprodujo con Owner que el modal anterior rechazaba silenciosamente `8:00`. El intento también tenía marcada la opción de día siguiente, incompatible con un fin a las `23:59` de esa jornada. El botón principal quedaba dentro de un contenido desplazable de 1.485 px. El formulario revisado acepta la hora con un solo dígito, infiere el día siguiente cuando el fin es anterior al inicio, muestra la validación en contexto e incluye los horarios en un único envío. Las secciones de datos, sucursales y horario reutilizan primitivas Blue Studio. El pie permanece visible mientras se desplaza el cuerpo. Vitest focal 4/4 acreditó la validación, `8:00` a `23:59`, la franja nocturna y la conciliación tras pérdida del POST. TypeScript, ESLint y Vite pasaron.

Se instaló el frontend `index-Vko-Bliq.js` con SW `medipos-shell-deeb4d9462d144bee929`. Readiness 200 y 33 assets cotejados por hash, con API 7340 estable. Chrome DEV comprobó en la iteración responsive 320, 390, 768 y 1280 px la ausencia de desbordamiento horizontal y la acción principal visible. Tras ajustar los selectores de días, el formulario final cupo sin scroll a 1280×900 y sus controles midieron 93×44 px. La captura del formulario vacío se guardó en `backend/obj/run77-personal/formulario-empleado-dev.jpg`.

Prueba real Owner. El envío vacío mostró seis errores y enfocó el primer campo. Tras completar los datos, el formulario quedó sin errores, con rol Cajero, la sede principal y siete días marcados. Un solo envío mostró a Kevin Herrera como pendiente de primer ingreso. PostgreSQL TLS en solo lectura confirmó la designación única `01a248a8-6a31-7df1-bab8-f53cb55d7503`, estado pendiente, nombres y rol persistidos, sede principal exclusiva, siete ventanas 08:00–23:59 de Lima y vínculo de membresía nulo. Antes del alta había 0 designaciones Gmail y 0 trabajadores. Después quedó 1 designación pendiente, 0 trabajadores y 1 Owner activo. Primer ingreso Google y verificaciones como Cajero pendientes. Producción NO-GO.


## Auditoría Owner · Bloque 1

Base local `27c2c04a4e05c2ce948fdd3b5fa759809a1533de`, con los cambios anteriores de vigencia y PEN preservados. Se consultó la referencia MigPOS `a1f0675c09f383cfed71fda80ad16ae4f14892d5` en los cinco archivos acordados. La rama solicitada no estaba disponible. El índice GitNexus estaba 88 commits atrás y se contrastó el trabajo con Git y rg.

| Recorrido | Resultado comprobado |
|---|---|
| Lateral, Inicio y sesiones | Playwright con Chrome, API HTTPS y PostgreSQL 18 efímeros comprobó que permanece el mismo nodo de navegación al cambiar de sede dentro de Configuración, conservó el módulo, navegó Atrás y Adelante y registró cero recargas de documento. Comprobó el nombre de perfil y la cookie persistente de Owner. |
| Configuración y Reportes | Playwright recorrió las tres pestañas, corrigió una razón social sin cambiar el RUC histórico y rechazó un RUC nuevo con dígito de control inválido. La URL antigua de Auditoría abrió Historial de actividad dentro de Reportes. |
| Categorías y Productos | El filtro previo funcionaba con datos simulados. La primera vuelta real del candidato descubrió que el filtro HTTP rechazaba los parámetros que faltaban en su contrato. Después de corregirlo, Playwright creó y renombró una categoría propia, leyó solo el producto de esa categoría desde la primera página, verificó el consumidor operacional y comprobó que otra botica no podía consultar ni vincular la categoría. |
| Personal y admisión | Playwright comprobó fila Gmail junto a integrantes, búsqueda en el servidor, reemplazo atómico y cancelación, denegación a otra botica, acceso del Cajero al comenzar su horario por reconexión, denegación en otra sede y retiro con revocación de la sesión. |

L1. Build .NET, modelo EF sin cambios pendientes, Vite, TypeScript y ESLint focales. Dos pruebas HTTP focales pasaron para alta fiscal y primera sucursal, filtros de catálogo y cambios de autorización. 132 Vitest focales acreditados entre la corrida de siete archivos y la repetición aislada de rutas. Tres esperas de carga de rutas superaron el presupuesto en el lote concurrente y las 35 pruebas de rutas pasaron por separado. La primera apertura del fixture PostgreSQL detectó que el generador de EF había omitido el esquema `public` de dos extensiones en el snapshot. Al corregirlo, el modelo quedó alineado. L2 PASS en `backend/obj/run77-owner1/owner1.xml`, con captura de Personal en `backend/obj/run77-owner1/personal-efimero.png`. Tras retirar el Cajero sintético, la sesión respondió HTTP 401 y la ficha histórica seguía consultable por su ID.

DEV. Se contrastó la identidad física `7715467208234314412` y TLS VerifyFull en 5434. Copia en frío `run77-owner1-recovery-20261214T004418Z/data` en el directorio privado DEV, con apagado limpio y los 1.789 archivos iguales por SHA-256. Se aplicó el SQL incremental en modo local de mantenimiento y se verificó `20261214001517_AddOwnerDirectoryMaintenance` como migración 51. El SQL `50-to-51.sql` tiene SHA-256 `AC7E9D22A247D7D56BD6DD5C19F2999ED9F4CFBB25463366CBC097F7A597B8A1`. `categories`, `memberships` y `gmail_employee_designations` tienen FORCE RLS. Categorías tiene tres políticas y dos triggers de alcance de producto. El runtime puede actualizar nombre y estado, con cambio de tenant y eliminación denegados. PostgreSQL conserva los conteos de licencias, fiscalidad, sedes y membresía activa de RUN-77, sus dos productos y dos presentaciones, las dos boticas y 6.437 referencias DIGEMID con 6.437 perfiles. La designación original de Kevin se observó revocada. No se modificó.

Instalación en `https://localhost:7243`. API PID 24212 y PostgreSQL PID 6492 durante la prueba. Readiness 200, directorio anónimo 401, 34 archivos verificados por HTTPS, `index-CVr1uuu-.js` y SW `medipos-shell-26e2d4be832bdbfdd268` con la entrada presente en caché. Carga real del ingreso aprobada en Chrome. Los recorridos autenticados usaron Google sintético en un entorno efímero. El checklist posterior al reinicio con Google real, incluida la aceptación F02, sigue abierto. Producción NO-GO.
