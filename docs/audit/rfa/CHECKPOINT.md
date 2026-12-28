## Ejecución activa · Fase 02 · Personal y permisos

- HEAD revisado `4e99a0912c1509f802ffef8f0d0c5134ebee618a` más diff local. DEV observado sirve API `B12683C7…` y bundle `index-Ck-Ukccs.js`. El corte anterior de Personal reportó API `D3CDEA53…` y bundle `index-D-8qqF6J.js`.
- Owner verificó incorporación, acceso por rol, catálogo farmacéutico y pantalla fuera de horario del corte anterior. La aceptación del ajuste final sigue pendiente.
- El candidato incorpora turnos por sede, guardado conjunto, conflicto temprano limitado al mismo Owner y pestañas de consulta farmacéutica. Productos guarda datos y estado desde una sola acción con recuperación por escritura.
- DEV sigue en PostgreSQL 5434 TLS VerifyFull y esquema 63. Lectura en dos boticas con cero ambigüedades visibles y una presentación activa `0.5` persistida para ABUFENE. Ingreso `22-12-2026-CP0001` pendiente.
- PostgreSQL aislado PASS 11/11 y Chrome focal PASS 1/1 en desktop y 320 px. Acreditados trigger, rollback poblado, ACL, acceso por sede, guardado incierto y revocación. Precios por presentación y SUNAT/CPE apagados. Producción NO-GO.
- Siguiente acción: autorización específica 63→64 y controles del corte exacto antes de instalar. Después corresponde acceso real y aceptación Owner. Recepción general farmacéutica queda para Fase 03. [Cierre definitivo](VALIDATION.md#fase-02--cierre-definitivo)

## Histórico · B06-UX revisión 1

- HEAD auditado `f01c6d2c318f683bf12de33ffdbeae1317987203` sobre cierre B06 `46595a7`. Paquete activo `B06_UX_ACTIVO.md`. Base visual en `backend/obj/b06-ux-before`.
- U1 · Campana fija sin margen global, cierre explícito y foco anidado. Capturas base y candidato en `backend/obj/b06-ux-before` y `backend/obj/b06-ux-after`. Chrome llegó a la comprobación de clic, arrastre y Escape en seis anchos.
- U2 · Categorías con encabezado, Tarjetas/Tabla y preferencia propia. Chrome capturó ambos directorios en seis anchos. Lint y 66/66 pruebas de Compras, Productos, Avisos y navegación.
- U3 · Historia Owner con filtro Lima, total exacto y acceso a archivo. Chrome verificó 12 compras históricas en dos páginas sin duplicados, rango inclusivo y exclusión del día calendario UTC.
- U4 · Piloto comercial PASS en `b06-ux-candidate-gates.trx`. Alta general y DIGEMID, escritura mixta, constancia, correlativo concurrente, conflicto de identificador personalizado, costo nulo, reparto y vencimiento en tránsito.
- U5 · Excel V2 y recuperación offline 13/13 sobre PostgreSQL aislado en `b06-ux-workbook-offline.trx`. El servidor acepta las validaciones literales del libro y rechaza fórmulas de datos. Chrome importó filas correctas y bloqueó una fila sin código vigente.
- U6 · Piloto comercial y reflow táctil con 50/200 partidas PASS, 2.832 unitarias y 8 de arquitectura. Ensayo 61→62 PASS con 27 tablas, 2 boticas y 6.437 referencias. Instalación única en DEV 5434 TLS VerifyFull y HTTPS 7243, esquema 62, readiness 200, 35 hashes y recarga controlada por `/sw.js`. B-02 remoto FAIL 0/6 en `f01c6d2`. PWA local PASS, Direct supera autenticación y se detiene en el selector histórico de Compras. Owner pendiente, SUNAT/CPE off, producción NO-GO.

## Histórico · B06

- HEAD de reanudación `6f4cda0cac52cc79858849cc12f74ae508a66177` en `ci/postgres-diagnostics-8bc6b4c`, árbol limpio al inicio. Base B05 `bbfa67dee243444897c2aec932674c5b2e1f89b1`. Cambios de cierre sobre B06.
- C0 diferencial completado. C1 catálogo unificado y alta contextual. C2/C3 ingreso tenant, Excel, lotes, custodia y reparto. Entradas `ProductsPage`, `SupplyPage`, `StockIntakePage`, `StockIntakeHandler`, `StockIntakeStore` y `AddStockIntakeCustody`. Historial B05 disponible por sus rutas y constancias.
- C3 PASS en el piloto B06 congelado con Chrome y PostgreSQL 18.4 aislado. Recuperación de acuse, ausencia de stock antes del reparto, balances 4+2, aislamiento y asignación automática. `backend/obj/b06-frozen-pilot.xml`. Clon histórico 60→61 con corrección incluida preserva contenido de 25 tablas. `backend/obj/b06-final-historical-rehearsal.log`.
- C4 PASS en `b06-close-race-final.xml`: bloqueo de lote real, clasificación del SQLSTATE 55P03 encapsulado, retry y cola previa rechazada por vencimiento sin efectos financieros. `b06-offline-reviewed.xml` 10/10. Custodia, dos sedes, tránsito, recepción y revisión obsoleta comprobados en Chrome.
- C5 PASS `b06-close-commercial.xml` y `b06-close-verified-visual.xml` para DIGEMID, Excel, historial y modal Blue Studio a 390/768/1366. Arquitectura 8/8, backend unitario 2.832/2.832, Vitest 766/782 con las 16 aserciones resueltas en seguimientos. Docker NOT_RUN. Aceptación visual Owner pendiente.
- C6 instalado una vez en DEV. Respaldo esquema 60 con 1.811 archivos SHA-256. Incremental 60→61 aprobado, mismos conteos históricos, HTTPS readiness 200, 33 hashes y navegación bajo Service Worker Chrome. Evidencia `backend/obj/b06-close-deploy/install.log` y `dev-browser.json`. Siguiente acción del operador: aceptación en `https://localhost:7243/`. SUNAT/CPE off, producción NO-GO.

## Histórico · B05

- B05-FINAL sobre `f867d29323984f439f6cf1fca27196076f85dc0c`, árbol inicialmente limpio. F1 PASS focal en `suppliers.xml`: alta Owner, versión obsoleta, contacto, desactivación, reactivación, historial y permisos QF en Playwright con PostgreSQL efímero.
- F2 PASS focal. Pasaron 11 .NET y 217/220 frontend en el primer contraste. Las tres aserciones restantes pasaron en los seguimientos. El detalle de Productos abre sin una sucursal seleccionada y la revocación conserva el observador de sesión.
- F3 cerrado para el alcance comercial. Vitest 774/774, arquitectura .NET 8/8 y pase unitario amplio 2.829/2.830. El único fallo de replay con sucursal se corrigió y pasó 10 pruebas focales. Docker NOT_RUN al no disponer de motor. Los tres pilotos diferenciales pasaron.
- F4 PASS técnico. Instalación única en DEV 5434 TLS VerifyFull y HTTPS 7243, esquema 60. `index-DhzPg3HR.js`, 44 hashes HTTPS, readiness 200 y Chrome controlado por `medipos-shell-0bfe53e0b08b591656df`. Conteos comerciales idénticos, dos boticas y 6.437 referencias DIGEMID. Recuperación 59→60 ensayada y copia final de 1.811 archivos SHA-256.
- Dictamen B05-FINAL. DDD_PRODUCTOS COMPLETO. CERTIFICACION_COMERCIAL PASS. CERTIFICACION_INTEGRAL BLOCKED por Testcontainers sin Docker. ACEPTACION_OWNER pendiente del operador según VALIDATION. SUNAT/CPE deshabilitado. Producción NO-GO.

- B05-CIERRE sobre `817aedcc75ad6ba3d8d8b13ec396ba7eec22ffa2`, con árbol limpio al inicio. Las notas R0–R6 preservan el corte anterior.
- C1 recuperó las 11 aserciones de `backend/obj/b05/unit-focal.xml`. El pase focal aprobó los cuatro recorridos pendientes de catálogo, compras, categorías y personal. Se verifica también el inventario exacto de rutas de archivo.
- C2 movió importación, revisión, conversión y parser UBL a fixtures de pruebas y dejó un lector exclusivo en runtime. El piloto de archivo sintético enlazado quedó verificado en B05-CIERRE. La UI conserva conciliación y edición de borradores existentes.
- C3 pasó 36 Vitest focales. El directorio busca por nombre o RUC antes de paginar. Confirmación y recuperación invalidan stock, costos, pendientes, POS, reparto y reportes.
- C4 aprobado en el alcance focal. Reparto, PWA, proveedores y archivo UBL enlazado pasaron en PostgreSQL efímero. La recepción duplicada devuelve 409 y no genera stock. Pasaron 59 Vitest y 27 .NET del impacto final. La comparación aislada reprodujo los fallos amplios del candidato en la base. La batería amplia conserva fallos heredados y el fixture Docker queda NOT_RUN.
- C5 PASS técnico. DEV 5434 TLS VerifyFull y HTTPS 7243 sirve `index-ZXlZonSM.js`, 44 hashes coinciden y readiness devuelve 200. Chrome confirmó `/sw.js` y navegación controlada por `medipos-shell-03b9afc6981d93d7fde4`. Esquema 59, sin migración, con dos boticas, 6.437 referencias DIGEMID y conteos comerciales iguales. Recuperación de aplicación disponible con el candidato anterior verificado.
- Pendiente del operador. Ejecutar la [aceptación comercial](B05_ACTIVO.md#aceptación-comercial-en-dev) con Owner real. La certificación integral sigue abierta por los fallos heredados registrados en VALIDATION y la integración Docker NOT_RUN. SUNAT/CPE deshabilitado. Producción NO-GO.
- R0–R2 completados. [B05_ACTIVO.md](B05_ACTIVO.md) es el único paquete activo y contiene AS-IS, escritores, decisiones, TO-BE y criterios de R3–R6.
- Auditoría diferencial de Productos, Inventario, compras, reservas, POS, contingencia y archivo UBL contrastada con Git y `rg`. El paquete histórico B04 se conserva en `docs/audit/rfa` y su enlace anterior remite al archivo.
- R3 PASS focal. Abastecimiento independiente, grilla manual/XLSX, constancias, comprobantes, pagos y proveedor contextual QF verificados con PostgreSQL efímero. 47 Vitest y 129 verificaciones .NET focales aprobadas.
- R4 PASS focal. Reserva, capital en tránsito, recepción y procedencia verificados. Distribución comprobó escritores concurrentes. La PWA pasó preparación, venta, reconciliación, reinicio y actualización de la cola en PostgreSQL efímero.
- R5 PASS focal. Las mutaciones UBL y el cambio de unidades sin versión salieron del runtime. Se conservan el archivo UBL, las constancias y los borradores compatibles. Las dos boticas DEV tenían cero documentos UBL históricos para cotejar en pantalla.
- R6 PASS técnico. DEV 5434 VerifyFull en 59 y HTTPS 7243 con `index-BzQCNXPy.js`, 38 hashes, readiness 200 y Service Worker activo `medipos-shell-be8827843a2703a1b1ec`. Recuperación 58→59 comprobada en el clon 55434 y 1.809 archivos SHA-256. Dos boticas, 6.437 referencias DIGEMID y conteos comerciales conservados.
- Siguiente acción del operador: iniciar sesión Owner en DEV y ejecutar la [aceptación comercial](B05_ACTIVO.md#aceptación-comercial-en-dev). La sesión disponible en navegador mostraba la pantalla de Google. Producción NO-GO.

## Histórico · B04

- Base `94b145d9e603e0b1c6e90ec3e7e9b56a79401e59`, árbol limpio al reanudar. Paquete activo único `B04_ACTIVO.md`.
- C0 PASS diferencial. C1–C3 PASS focal en esquema efímero 58. Evidencia en `backend/obj/b04/consolidated`.
- C4 PASS focal `verified-distribution.xml`: POS, ajuste, traslado ordinario, offline, cancelación, despacho, recepción parcial, carreras y vendible consolidado. Venta general excluye el lote vencido y consume primero el lote de vencimiento más próximo.
- Recuperación 55→58 ensayada en clon 55434. Copia fría final de 1.796 archivos cotejada por SHA-256. DEV pasó de 55 a 58 en 5434 TLS VerifyFull y conserva los conteos de dos boticas y 6.437 referencias DIGEMID.
- C5 PASS focal en `final-workbook.xml` y `final-xml.xml`: fórmula, SKU ajeno, factor obsoleto, receptor incorrecto, DTD, duplicidad, previa sin stock, factura mixta y dos lotes.
- C6 PASS focal efímero de Productos, Categorías, stock por sede, Abastecimiento, POS global, acceso por sucursal y aislamiento. DEV sirve `index-Bw6FaY6x.js`, 39 hashes, readiness 200 y `/sw.js` activo en Chrome. Siguiente acción del operador: ingresar como Owner y aceptar compra, reparto, caja y POS en ambas boticas; validar también F02 Google real. Producción NO-GO.

## Histórico · B03

- Base local `b61d3e6ecf985419148c3ff2ca39d2ab53b8f36a`; sin cambios rastreados al inicio. Se preservaron los dos borradores B03 sin seguimiento.
- L1 75 Vitest aprobadas, TypeScript, ESLint y compilación .NET correctos. A–E pasaron las comprobaciones focalizadas en Playwright y PostgreSQL 18.4 efímero con Owner sintético, incluidos XML y pedido manual por interfaz.
- B03 está instalado en DEV 5434 VerifyFull con 55 migraciones y los conteos comerciales conservados, incluidas 6.437 referencias DIGEMID. HTTPS 7243 sirve `index-qoSUiQx9.js`, con los 38 archivos cotejados por SHA-256. El lanzador `backend/obj/b03/start-dev.ps1` verificó ese bundle y readiness 200 en Windows PowerShell 5.1.
- La recuperación física cotejó 1.795 archivos SHA-256. El clon 55434 verificó restauración en 53 y aplicación 53→55 antes de intervenir DEV. RLS forzado en las cinco tablas comprobadas, ocho guardas y dos referencias de custodia diferidas verificadas.
- Chrome verificó con el Owner real de Boticas SAS las tarjetas de Categorías, las dos pestañas de Productos, el formulario de venta general y resultados DIGEMID para paracetamol. El selector definitivo corrigió el desbordamiento de «Usar» y pasó la adopción a 390 px con persistencia en PostgreSQL efímero. Tras activar el frontend definitivo, Chrome mostraba el acceso Google y la sesión como terminada. La prueba comercial con escrituras queda pendiente del operador para B02 y B03. Producción NO-GO.

## Histórico · B02

- HEAD `b93f3218496a98c8e07f03e5660fd76f492f21b2`. Diff multisucursal preservado, 88 archivos rastreados modificados al inicio.
- A, B y C cerrados en L2 con Playwright y PostgreSQL 18.4 efímero. C aprobado a tres anchos, con foco y pestañas por teclado.
- POS global, estructura fiscal y snapshots, SKU, apertura, recepción, movimientos e historial instalados. C conserva el scroll de tablas dentro de su región.
- L1 A 52 Vitest y B 113 Vitest aprobados. DEV 5434 VerifyFull, esquema 53 y 6.437 referencias conservadas. Chrome controla `index-C0FH_2mx.js` bajo `/sw.js`.
- Reasignar una sede con RUC vigente exige una transición fiscal aprobada. Las transferencias nuevas requieren la misma entidad fiscal.
- El piloto focal confirmó replay del SKU y de la recepción, compra múltiple, dos lotes y movimientos únicos. La aceptación comercial autenticada en DEV corresponde al operador. Producción NO-GO.

## Consolidación multisucursal · Candidato DEV instalado

- Base limpia `b93f3218496a98c8e07f03e5660fd76f492f21b2`.
- Vista global Owner, rutas compatibles, caché por autoridad, existencias exactas y continuación hacia recepción comprobadas. Las constancias conservan su sede.
- Referencia MigPOS `a1f0675c09f383cfed71fda80ad16ae4f14892d5` consultada. En Productos, Categorías y Comisiones, los GET de botica por cambio de sede pasaron de 1, 1 y 2 a cero. Cada módulo pasó de un remontaje a cero. La admisión fue un GET por destino en el recorrido y hubo cero recargas de documento.
- Playwright .NET y PostgreSQL 18 efímero confirmaron el consolidado de 3.625000000001 y una recepción en la sede elegida con el mismo producto. El consolidado pasó a 4.625000000001. También comprobaron el aislamiento entre boticas y la restricción del Cajero por sede y horario. Validación visual de 320 a 1366 px.
- DEV con `index-B552onHh.js`, 34 archivos comprobados, readiness 200, directorio anónimo 401 y SW activo. PostgreSQL VerifyFull 5434 conserva 51 migraciones, las 6.437 referencias DIGEMID y los conteos comerciales.
- Pendiente la revisión manual autenticada de DEV. [Evidencia](VALIDATION.md#consolidación-multisucursal). Producción NO-GO.

## Auditoría Owner · Bloque 1

- Base local `27c2c04a4e05c2ce948fdd3b5fa759809a1533de` con cambios PEN y vigencia preservados. GitNexus permanece 88 commits atrás.
- Referencia MigPOS `a1f0675c09f383cfed71fda80ad16ae4f14892d5`, cinco archivos UX consultados.
- Navegación SPA, admisión por horario, Configuración por pestañas, Personal unificado y categorías privadas instalados en [DEV](https://localhost:7243/).
- PostgreSQL DEV 5434 por VerifyFull confirma 51 migraciones. Copia física anterior verificada por SHA-256 en 1.789 archivos. Se conservan dos boticas, las 6.437 referencias DIGEMID y los conteos operativos observados de RUN-77.
- Chrome confirma `index-CVr1uuu-.js`, 34 archivos cotejados y SW `medipos-shell-26e2d4be832bdbfdd268`. Readiness 200 y directorio anónimo 401.
- L2 PASS en Chrome con PostgreSQL efímero. Cambio de sede SPA, Configuración, alias de Reportes, Personal con revocación de sesión, horario y categorías aisladas.
- La designación Gmail original de Kevin figura revocada en la consulta DEV. No hubo escrituras comerciales de prueba en DEV. El primer ingreso Google de F02 queda abierto. El reinicio de la API requiere autenticar de nuevo al Owner para su checklist manual.
- [Resultados y alcance](VALIDATION.md#auditoría-owner--bloque-1). Producción NO-GO.

## Acceso por vigencia de licencia

- Base `27c2c04a4e05c2ce948fdd3b5fa759809a1533de` con cambios locales de continuidad PEN preservados.
- El directorio proyecta vigencia y fechas por página. El aviso rojo permite operar hasta el límite exacto y el modal cubre selector, sucursales, configuración y workspace.
- L1 95 Vitest focales, TypeScript, ESLint, Vite y .NET. L2 Playwright con PostgreSQL efímero confirmó estados mixtos, Trial vencido, POST 403, recarga, historial, otra sede, reconexión y renovación automática en la misma sesión.
- La contingencia conserva la cola al recargar. Las ventas nuevas requieren vigencia verificada en el documento y el bloqueo conocido se aplica por botica.
- DEV 7243 sirve `index-B2_y96AW.js`, con readiness 200, 38 hashes y Service Worker comprobados en Chrome. Los conteos de solo lectura en 5434 con VerifyFull coinciden antes y después. Se conservan 50 migraciones y 6.437 referencias DIGEMID.
- [Evidencia](VALIDATION.md#acceso-por-vigencia-de-licencia). Captura DEV con lecturas sintéticas y aceptación comercial con reloj controlado en PostgreSQL aislado. Producción NO-GO.

## Continuidad funcional y moneda PEN

- Base `27c2c04a4e05c2ce948fdd3b5fa759809a1533de`, árbol limpio al iniciar. GitNexus está 88 commits atrás.
- Regla implementada. Precios y pagos nuevos en céntimos, redondeo por línea al par, vuelto separado y diferencia de arqueo trazable. Se conservan los valores históricos.
- Catálogo, POS, caja, sencillo y contingencia aplican el contrato. Tarjetas de POS, Productos y Personal reutilizan controles nativos. Notificaciones conserva pendiente y conciliación.
- L1 179 Vitest y 281 .NET focales aprobados. Playwright verificó transición expresa del precio, cobro mixto, stock, ticket, reporte y arqueo sobre la misma venta en PostgreSQL aislado. El piloto de contingencia verificó replay, conflicto, revocación, cambio de versión y recuperación del cobro directo tras pérdida de respuesta. El modo `direct` independiente quedó en FAIL durante la preparación CSRF del fixture.
- DEV HTTPS 7243 sirve `index-CAst4vz8.js`, con readiness 200, 38 archivos cotejados y documento controlado en Chrome por `/sw.js` con caché `medipos-shell-f0046ba554c7b79551e8`. Las lecturas TLS VerifyFull 5434 de antes y después son idénticas. Se conservan 50 migraciones y 6.437 referencias DIGEMID.
- Owner tiene la decisión pendiente sobre dos precios minoristas y uno mayorista incompatibles en RUN-77. F02 real y F04–F05 siguen suspendidos. [Matriz y evidencia](VALIDATION.md#continuidad-funcional-y-precisión-pen). Producción NO-GO.

## Refinamiento visual Blue Studio

- Base auditada `683e542658322f87910e2a10e8cbf3c8f4f6e958`, árbol limpio al iniciar. El corte anterior dejó `index-DEKMYeYV.js` en DEV.
- Los diálogos reúnen secciones blancas sobre fondo azul grisáceo y un pie centrado, con la acción principal antes de Cancelar. Escritorio usa una sola campana flotante. Los anchos compactos conservan menú, botica y sucursal.
- POS usa tarjetas compartidas con stock vendible por sucursal y selector con revalidación. Se comprobó lectura agrupada, cálculo exacto, retorno de foco y venta en PostgreSQL aislado.
- L1 PASS. Compilaciones .NET, TypeScript y Vite, ESLint y 119 casos Vitest focales. Playwright PASS en adopción, recorrido por cuatro roles y editores secundarios. El bundle final pasó la selección fraccionaria del POS.
- DEV 7243 con API PID 6564, readiness 200 y bundle `index-DMUuejpF.js` bajo `/sw.js` con caché `medipos-shell-0e2eae1a0effacaeeaad`. Los 38 archivos cotejados coinciden. PostgreSQL TLS VerifyFull 5434 conserva las 50 migraciones, RLS y los conteos comerciales.
- F02 real y F04–F05 permanecen suspendidos. [Validación y capturas](VALIDATION.md#refinamiento-visual-blue-studio). Producción NO-GO.

## Composición visual Blue Studio

- Base auditada `ed2976d7f62c3180b03836cd991184ded020fdd3`, árbol limpio. El paquete anterior usa `index-CNAeKa_U.js`.
- La composición comparte cabecera, pie fijo, rejillas y fichas. Adopción simple y alta local en una vista. La verificación de fuente permanece en el alta clínica.
- Migrados Catálogo, Plataforma, Personal, Compras, Inventario, Caja, POS, Transferencias, Comisiones, Reportes, Auditoría y Configuración. Cierre seguro y recuperación conservan sus guardas.
- Playwright de adopción PASS con 201 aislado. A 1366×768, cuerpo 822→438 px, desplazamiento 226→0 y dos activaciones→una. Cinco resoluciones verificadas. TypeScript/Vite, ESLint y consumidores focales PASS.
- Instalado en 7243 con 34 assets y cuatro archivos de entrada cotejados. Chrome cargó `index-DEKMYeYV.js` bajo el Service Worker con caché `medipos-shell-5c85cb4ca17956c1f643`. Readiness 200, API PID 8864. PostgreSQL 5434 TLS VerifyFull conserva los conteos y la designación revocada sin membresía.
- PASS Playwright de secundarios y revisión final de arqueo y editor oficial. Persisten suspendidos F02 real y F04–F05. Cargas y publicación oficiales reales fuera de la fase visual. [Validación y matriz visual](VALIDATION.md#composición-visual-blue-studio). Producción NO-GO.

## Consolidación de controles Blue Studio

- Base `edecc89`, árbol limpio al inicio. Se suspende la aceptación real de Kevin y F04–F05. El registro de la designación y los datos comerciales se preservan.
- Inventario ligero desde router, `shared/ui` y consumidores. Inicio por editores de horario y controles especializados. Cobertura de navegación, formularios y validación por familias.
- Horarios compartidos, selectores nativos y controles exactos de dinero, cantidad y porcentaje migrados. RUC de once dígitos en altas fiscales y de proveedor, correos y códigos de barras tratados como identificadores. Superadmin edita componentes documentados en filas.
- TypeScript, ESLint, Vite y 281 pruebas Vitest focales PASS acumuladas. Playwright 1/1 con cuatro roles aislados sobre el paquete final y tres capturas. Quedan editores secundarios y recuperación con incidencias para la aceptación funcional.
- DEV 7243 con API PID 18628, readiness 200 y 33 assets cotejados. El navegador confirmó `index-CNAeKa_U.js` al recargar. Playwright verificó la caché activa `medipos-shell-b92571f7990c24e9d922` y el control de la página por `/sw.js`. [Validación](VALIDATION.md#consolidación-blue-studio).
- La designación de Kevin figura revocada y sin membresía en ambas lecturas de PostgreSQL. DEV permanece en 50 migraciones y conserva 6.437 referencias y perfiles, 2 boticas visibles y, en RUN-77, 1 licencia, 1 entidad fiscal, 2 sucursales, 2 productos y 2 presentaciones. Producción NO-GO.

## RUN-77 F01–F03

- Base de las pruebas aisladas `67e1309` + código RUN-77 `29fcca7b…ee389`. Al reanudar, HEAD `df5e7f01d4254634d4e6fdce34736c0b43e90689`, con 28/28 archivos iguales al manifiesto del código instalado.
- F01 DEV PASS para reclamo y separación de plataforma. F02 DEV PASS para estructura/cupo e invitación emitida, con personal pendiente. F03 DEV PASS para adopción mínima/completa, presentaciones y aislamiento comprobados.
- Playwright Owner real y SQL TLS 18.4 en solo lectura. API 7243/PID 16304, `index-nJmcOt8n.js`. Owner 403 en plataforma, producto 404 bajo Boticas SAS y 0 filas cruzadas por SQL. POS e Inventario consumen el catálogo propio; 0 lotes, movimientos o líneas de compra.
- Datos para F04–F05 en `01a2470a-6834-7a06-a29f-5b134e3c333b`: entidad fiscal de simulación y dos sedes vinculadas. ABUFENE y ALICAM FORTE con SKU distintos y una Tableta base por producto. Versiones 33585/33587. DIGEMID conserva 6.437 referencias y perfiles.
- Brecha RUC reproducida: texto no numérico habilita alta. Marcador fiscal DEV `00000000000` persistido. SKU de 35 caracteres se ve y funciona en búsquedas, con transcripción manual incómoda. La invitación Cajero figura `pending_acceptance`, sin membresía. Falta una segunda identidad real autorizada.
- F02 Personal reabierto sobre `7a4a2f7319653844c190de6be8d1fa7216327013` + diff local. El candidato concentra el alta por Gmail y el reclamo automático. `GmailDesignation`, `UpdateWorker` y `EmployeesPage` conservan nombres por botica, muestran pendientes y habilitan mantenimiento de trabajadores.
- L1 focal: compilan .NET y TypeScript/Vite. Vitest Personal 30/30 más un caso de ocultación tras HTTP 403, frontera .NET 39/39 y EF sin cambios pendientes de modelo. L2 Chrome/OIDC sintético/PostgreSQL 18.4 aislado 24/24 en `backend/obj/run77-personal/personal-final.xml`, incluido mantenimiento y consumo de acceso. DEV TLS en lectura confirma 49 migraciones y 0 columnas de nombres comerciales. SQL 49→50 y candidato API/SPA preparados en `backend/obj/run77-personal`.
- Instalación DEV autorizada sobre HEAD `cd447330278bcf8aef80ded3a900d84d34760c6e`. Clúster `7715467208234314412`, PostgreSQL 18.4 en `127.0.0.1:5434`, TLS VerifyFull y 49 migraciones. Readiness 200 en 7243, bundle activo `index-nJmcOt8n.js`. RUN-77 conserva 1 licencia, 2 sedes, 2 productos y 1 membresía activa. DEV conserva 2 boticas visibles y 6.437 referencias y perfiles.
- Conciliación histórica DEV PASS. La sesión Owner revocó dos invitaciones vencidas de Cajero con el motivo de cierre RUN-77. Tras recargar, las dos permanecían como Revocada. La UI confirmó que la revocación no creó membresías.
- Bloqueo de instalación. Las tablas objetivo pertenecen a `postgres`, con `NOLOGIN` desde RUN-72, y hay cero logins con autoridad para el DDL. El dump histórico pasó hash e índice, pero antecede a los datos vigentes. Habilitar el canal administrativo existente para obtener y verificar un respaldo actual, aplicar `20261205200000_AddTenantWorkerProfiles` e instalar el candidato con Gmail activo. Después preparar el alta de Kevin y cederle el contexto separado de Google. F04–F05 esperan F02. Producción NO-GO.
- Corrección operativa sobre `cd447330`. El PID 17680 servía `frontend/dist` con `index-nJmcOt8n.js` y el servidor anterior. Después de verificar el respaldo frío de 1.789 archivos, PostgreSQL DEV 5434 quedó en la migración 50 y recuperó TLS VerifyFull. La API nueva PID 7340 tiene Gmail habilitado y readiness 200. HTML, SW y 32 assets cotejados. Tras recargar, el navegador ejecuta `index-CZZf1MYh.js`.
- Inventario RUN-77 antes del alta de Kevin, verificado por TLS en solo lectura: 1 Owner activo, 0 trabajadores, 0 asignaciones, 0 horarios de trabajador, 0 designaciones Gmail y 2 invitaciones históricas revocadas. Permanecen 2 boticas visibles, 1 licencia de RUN-77, 1 entidad fiscal, 2 sucursales, 2 productos, 2 presentaciones, 6.437 referencias y 6.437 perfiles.
- Owner reprodujo en DEV el bloqueo con `8:00` y la casilla de día siguiente. El formulario ahora valida en contexto, incluye los horarios en el envío y deja la acción fija en el pie. Vitest focal 4/4, TypeScript, ESLint y Vite PASS. Frontend `index-Vko-Bliq.js`, SW `medipos-shell-deeb4d9462d144bee929` y 33 assets cotejados. Captura real en `backend/obj/run77-personal/formulario-empleado-dev.jpg`.
- Alta de Kevin PASS DEV con Owner mediante un solo envío. PostgreSQL TLS confirmó una sola designación Gmail `01a248a8-6a31-7df1-bab8-f53cb55d7503` en estado pendiente, rol Cajero, nombres correctos y una sola sede autorizada, Primera sede RUN-77. Siete ventanas de 08:00 a 23:59 en Lima, cero membresías de trabajador y un Owner activo. Siguiente paso: primer ingreso Google de Kevin en contexto separado y comprobación de reclamo, sede, turno, licencia y permisos. F02 abierto. Producción NO-GO.

## RUN-76 reparación DIGEMID

- Base `67e13091089cb3e84af8cca6eab007b7a957db38` limpia al iniciar. Índice Nexus histórico, recorrido con `rg`.
- Trace `0e82ade2d45667c79af5889b1453e1af`: `BadHttpRequestException`, HTTP 500 `server.unexpected`, 24,57 ms. El límite de plataforma de 4 KiB se aplicaba al XLSX de 1.137.511 bytes. Sin SQLSTATE en el trace. `psql` confirmó lote y staging exactos 0/0 antes de cualquier reenvío.
- Límite corregido solo en la carga oficial autorizada, mismo tope de archivo, HTTP 400/413 saneados. DEV concilia por origen/versión automáticamente y pagina el procesador con presupuesto temporal y cursor recuperable.
- DEV aislado arrancado desde el PGDATA verificado, PostgreSQL PID `8092` TLS 5434. API PID `8400` en 7243, readiness y SPA 200, plataforma invitado 401, 31 assets verificados, `index-CMtV2Cj8.js`. Manifiesto de fuentes conservado.
- L1 .NET 20/20, Vitest 3/3 focalizados, build TypeScript/Vite, ESLint y diff-check PASS. Google Superadmin real acreditado en navegador y categoría Medicamentos creada. XLSX real `staged` en 22,04 s con 18.460 filas, 17.255 válidas, 1.205 inválidas, 2.895 con coincidencias y 3.901 excepciones combinadas. Sin duplicados de código. Por SQL 0 publicaciones y 0 perfiles tras el primer intento.
- Corregido el cursor de publicación: número entero validado al enviar y respuesta con JSON exacto. Bundle `index-DHWgqtoJ.js` instalado sin reiniciar PID `8400`. React 3/3 incluida recuperación y primer POST del cursor. Se recuperó el lote existente sin volver a subir.
- Publicación final PASS DEV: 18.460/18.460 recorridas, 6.437 publicadas, 6.437 perfiles y códigos únicos, 12.023 no publicadas por revisión conservadora, 0 inconsistencias de procedencia. SQL en una instantánea TLS. Navegador Superadmin PASS por nombre ACITREXOL y código `47131` después de recargar. Adopción diferida por el operador hasta disponer de botica autorizada. Próxima acción: verificar adopción con Owner de esa botica. Producción NO-GO.

## RUN-76 · Incorporación referencial

- Base limpia `3f4c0f49222d2bfe92d222b0d780222518bc365c`. Se conserva RUN-75 y se usa Git/rg por índice histórico.
- Procedencia del XLSX cotejada con SHA y `Zone.Identifier` del Observatorio. Decisión acotada a extracción factual para simulación privada DEV conforme al DL 822, arts. 9.d y 78. Fecha de publicación no acreditada.
- Candidato con manifiesto DEV aislado, procesamiento por páginas de staging con handlers originales, exclusión de filas ambiguas y proyección de código mediante lector dedicado. Normalizador del candidato reprodujo SHA `64121c0d…a1ad`, 8.584.382 bytes.
- Instalado únicamente DEV 7243/5434, PID `19740`, readiness/SPA 200, plataforma anónima 401 y 31 assets cotejados, `index-1xsmNT0h.js`. El manifiesto privado reemplazó el origen sintético y conservó la configuración anterior en custodia. `psql` preinstalación verificó PostgreSQL 18.4 TLS, cero lotes, filas, perfiles, publicaciones y categorías activas Medicamentos.
- L1 PASS: 26 .NET, 6 Vitest de reejecución serial, build y ESLint. Chromium confirmó el bundle nuevo y mostró ingreso Google. Pendiente sesión del Superadmin para crear categoría general, ejecutar XLSX y lotes, reconciliar SQL, búsqueda/recarga y adopción con Owner de simulación. Producción NO-GO.

## RUN-75 · Admisión y frontend

- Corrección posterior. `Modal`, `Drawer` y navegación directa cierran ediciones ordinarias. Conservan petición activa, recuperación persistente y confirmaciones destructivas. Nexus informó índice 79 commits detrás y 16 consumidores directos históricos. La revisión de `rg` se aplicó al árbol actual.
- DIGEMID usa una sola acción XLSX. La UI excluye el origen sintético, muestra referencias confirmadas e invalida directorio, historial y catálogo de boticas mediante una señal sin datos entre pestañas. El lector DEV admite búsqueda por código exacto. El DTO público carece de columna de código.
- DEV sirve `index-CQiKHxyq.js`, PID `23792` conservado, readiness/SPA 200, rutas de plataforma sin sesión 401 y 31 assets cotejados. `psql` verificó 49 migraciones y cero lotes, filas, excepciones, publicaciones, productos y perfiles en 5434. [Evidencia](VALIDATION.md#run-75--cierre-directo-y-frescura-del-catálogo).
- Para ejecutar la carga falta una procedencia atribuible a este XLSX exacto y una base documentada para su incorporación interna a DEV. Ambos hashes y el análisis aislado RUN-69 se conservan. La aceptación autenticada de la publicación y la persistencia visual permanecen pendientes. RESET fuera de esta corrección. Producción NO-GO.

- Base `2b83de740f65d7be7a4c1bba4c6cc5776169a41d`, árbol limpio al iniciar. Nexus `ecfb687` desactualizado; trazado Git/rg.
- A local. OIDC decide antes de emitir cookie, sondeo RLS sin commit, primer Owner/Gmail registrado en la transacción de reclamo; enlace legacy acepta con Google previo a la aprobación y sin abrir sesión. Cookie revalida autoridad vigente.
- C/D local. Modal/SelectField/TextField compartidos, revisión separada de carga y publicación, ficha de atributos disponibles. Se conserva versión y recuperación.
- L1 PASS: 81/81 .NET, 131/131 Vitest, build API/frontend, ESLint. L2 de solo lectura: DEV 5434/PG 18.4, 49 migraciones, 66 tablas de aplicación, 61 FORCE RLS, 23 guardas TRUNCATE. Usuarios 2, autoridad Google verificada 1, boticas 0, categorías 1, medicamentos publicados 0, lotes de simulación 0.
- Candidato instalado en HTTPS 7243. Readiness y SPA 200, plataforma y listado de boticas anónimos 401. 32 assets cotejados. Chromium mostró `index-DZcWH599.js` tras nueva navegación y el ingreso sin desborde horizontal a 390 y 1280 px. [Evidencia](VALIDATION.md#run-75--admisión-privada-y-blue-studio).
- Plantilla de reset aislado preparada, sin ejecutar. Faltan el ejecutor operativo del reset, la limpieza PWA y el retiro del origen sintético tras simulaciones. XLSX con SHA cotejado, sin base acreditada para su incorporación a DEV.
- Siguiente: operador prueba Google con cuenta sin autorización y devuelve la pestaña con sesión Superadmin. Verificar negativa y ausencia de nueva fila, ejecutar simulaciones previas con identidades autorizadas, después completar y ejecutar reset y revalidar. Producción NO-GO.

## RUN-74 · Recuperación funcional de Superadmin

- Base `fa015dd460f300826b170292de29a5bdca39c126`, árbol inicial limpio. El índice GitNexus apunta a `ecfb687`; se usaron referencias, blame y diffs dirigidos. Licencias ya tenía `ScopeAvailable` operativo en Chrome y carecía de acción en vacío.
- Licencias/Propietarios reutilizan el alta atómica si el total es cero, y ofrecen regreso a Boticas en los demás casos. Se conservaron drawer, licencias, recuperación y métricas existentes.
- Gmail se regulariza mediante `initial-owner/change` y el candado existente. Una fila ausente o revocada requiere observación exacta, licencia operativa y ausencia de historial Owner. La fila revocada conserva su estado y el reclamo sigue bajo Google verificado.
- Catálogo conserva pipeline, versión, auditoría y recuperación. Archivo → Revisar → Publicar y preparación desde el resumen. Categoría de simulación creada en Chrome, persistida tras recarga y confirmada por SQL `1`. El selector de archivos automatizado no seleccionó el CSV y SQL confirma lotes/publicaciones `0/0`.
- L1 123 .NET y 48 Vitest PASS, builds/lint y diff-check PASS. DEV PID 15376, readiness 200, 32 assets por hash, `index-eBJFTu05.js`, PostgreSQL 5434; LAB/5432 intactos. [Evidencia](VALIDATION.md#run-74--recuperación-funcional-de-superadmin).
- Siguiente acción: reingreso de Superadmin tras reinicio y selección manual del CSV RUN-73 para retomar el piloto. Alta con Gmail y reclamo dependen de la identidad real autorizada. `DIGEMID_REAL_READY` bloqueado por términos aplicables al XLSX. Producción NO-GO.

## RUN-73 · Desbloqueo operativo de DEV

- Base `0878252da1a25f7b3e4fe5a1c10488ee32b3ec87`. Respaldo privado de DEV en 5432, restauración en 5434 y cotejo de datos, 49 migraciones, ownership, ACL y FORCE RLS aprobados. Se conservaron roles de origen y se revocó el administrador temporal. Rechazos de CA errónea, SAN erróneo, texto plano y lectura global desde runtime aprobados en PostgreSQL real.
- Corte reversible a `127.0.0.1:5434` verificado. El proceso DEV `20932` sirvió la SPA y readiness 200, con plataforma anónima 401. Se comprobó que no conecta a 5432 y que el clúster compartido y LAB conservaron sus listeners.
- Catálogo: el XLSX coincide en SHA-256. La fecha oficial es opcional para staging/publicación inicial y se exige para ordenar un refresh con histórico. La fecha declarada en la hoja no acredita permiso de carga. Artefacto sintético habilitado exclusivamente en DEV aislado, con tres logins separados. L1 52/52, build API 0 errores y 0 advertencias. API final PID 8128 y hash `5A0DBFF6…D35B`; readiness/SPA 200, plataforma y fuentes anónimas 401. Lector real TLS 1.3 devuelve cero propietarios pendientes y cero licencias. [Evidencia](VALIDATION.md#run-73--desbloqueo-operativo-de-dev).
- Siguiente paso: devolver el control de la pestaña tras admitir Google Superadmin en 7243. Verificar `ScopeAvailable=true`, métricas, búsquedas, botica de prueba, licencia y, con el alcance autorizado, usar `backend/obj/run73/simulacion-run73.csv` para el piloto. La reclamación requiere la otra identidad Google real autorizada. Producción NO-GO.

## RUN-72 · Superadmin operativo DEV

- Base `d0fe4fcb1074612f9fa1027c66428e8f1e324c77`, árbol inicial limpio. Compartido 5432 conserva DEV/LAB, 49 migraciones en DEV, 5434 libre; HTTPS DEV 7243 activo.
- Sesión real en navegador de Codex reprodujo avisos de Licencias/Propietarios y DIGEMID desactivado. Se corrigieron el ancho y el texto de ejemplo del buscador; bundle `index-CzJq0WuH.js` instalado y comprobado en Chromium a 390 y 1280 px con la sesión original. Boticas mostró un vacío real y un solo buscador.
- Para copia completa se requiere la credencial local administrativa ya configurada, solo para lectura y respaldo de medipos_dev en 5432. Se solicitó autorización expresa junto con el bootstrap temporal en 5434. La instancia compartida no se modificará.
- El backend rechazaba 5434 en la admisión local. El candidato habilita esa combinación solo con opt-in privado, `127.0.0.1:5434`, `medipos_dev`, `medipos_runtime`, VerifyFull y CA explícita. RED 1/1 en el caso nuevo, GREEN 44/44 en el corte focal. Build de API, build/lint de React y 44/44 Vitest de Plataforma PASS. El candidato backend está compilado y no instalado.
- Siguiente operación tras autorización: `backend/obj/run72/bootstrap.ps1 -AuthorizedSourceBackup`, comprobar TLS/ACL/RLS y restauración exacta, luego `backend/obj/run72/cutover.ps1 -AfterVerifiedRestore` y reingreso Google. Scripts locales ignorados por Git, validados en sintaxis y pendientes de ejecución. `RUN72_PARCIAL`. [Evidencia diferencial](VALIDATION.md#run-72--superadmin-operativo-dev).

## RUN-71 · Desbloqueo operativo DEV

- Base `2ee1c8505108eac9ef3965183266ef0861ca119f` verificada, árbol inicial limpio. DEV PostgreSQL 18.4 con 49 migraciones, cero boticas y referencias. El 7243 estaba apagado. El clúster también aloja LAB; TLS apagado, sin lector y conexión VerifyFull rechazada.
- Se solicitó autorización de alcance y una autoridad de aprovisionamiento delegada. La cuenta de servicio de Windows usa NetworkService y pg_hba vigente admite conexiones loopback con SCRAM. Se preparó rollback de TLS en el runbook. Sin cambios al clúster compartido.
- Los 18.460 registros, ambas huellas y resultados RUN-69/70 se reutilizan. No se ha acreditado el derecho aplicable de reutilización del XLSX exacto ni la fecha oficial de publicación de la versión.
- DEV restablecido en 7243 con las huellas instaladas de RUN-70, HTTP readiness 200. PostgreSQL confirmó cero logins delegados CREATEROLE sin superusuario/BYPASSRLS y un único propietario de los objetos necesarios, no elegible. Los roles son de clúster. PostgreSQL 18 concede al creador CREATEROLE no superusuario una membresía admin automática que no puede retirar por sí solo; los scripts actuales exigen ausencia de membresías.
- DIGEMID: manifiesto admite fecha oficial UTC y la vincula al hash exacto. Conectada revisión/aplicación versionada al diálogo, reutilizando OfficialRefresh, autoridad por sesión, CSRF y revisión conservadora. Corte focal 113 .NET y 49 Vitest PASS, build backend/frontend y lint PASS. Falta navegador real porque el controlador de Chrome se detuvo al no poder establecer la URL de la ventana de Windows.
- **RUN71_BLOQUEADO_OPERATIVO.** Instalado candidato en DEV 7243, PID 16164, readiness 200, 31 assets comprobados y `index-CBDZ2lui.js` activo. PostgreSQL 49 migraciones, cero boticas y referencias. Falta autorización específica de TLS y roles compatibles con las guardas vigentes, o un destino DEV aislado ya aprovisionado. Para DIGEMID se requiere permiso del XLSX exacto, fecha oficial y validación persistida en aislamiento antes de cargar DEV. [Evidencia](VALIDATION.md#run-71--desbloqueo-operativo-dev). Producción NO-GO.


## RUN-70 · Cierre UX y catálogo operativo

- Base verificada: `6a87c5bf9d6f09009bea046eeae5ff1e1246818a`. Árbol limpio al iniciar. Se conservan RESET_DEV_VERIFIED, PF1 y los conteos RUN-69.
- DEV PostgreSQL 18.4, 49 migraciones, cero boticas y referencias globales. TLS apagado, VerifyFull falla y falta el lector dedicado. El mismo clúster aloja LAB; el cambio de TLS global requiere autorización específica adicional.
- Directorio: implementados un SmartSearch y ámbitos SQL previos a paginación. Siguiente: pruebas de permisos/alcance y reorganización del catálogo; publicación real pendiente de procedencia, reutilización y autoridades.
- A PostgreSQL 18.4 aislado PASS con 32 boticas, un propietario fuera de la primera página, ámbito y vigencia antes del límite, escape literal y denegación al runtime aun con GUC de plataforma. DEV continúa con TLS apagado.
- B/C: retirados filtros administrativos de página y acciones repetidas en Personal, Inventario y Productos. Medicamentos y Categorías separados, dialog, detección de capacidad, historial y excepciones consultadas antes de paginar.
- D: colas por lote y preparación por páginas con la clave durable de cada fila; consulta de código DIGEMID exacto a través de una función opcional que solo devuelve IDs ya publicados. Carga, preparación y reconciliación conservan las decisiones versionadas. Piloto sintético diferencial PASS y conteos conciliados. La publicación real espera procedencia, reutilización y autoridades acreditadas.


# Checkpoint RFA
- E: 122 Vitest + 50 HTTP PASS, builds y lint PASS. 30 observaciones en Chromium con doble de transporte. Instalado candidato local, readiness 200 y 31 assets iguales por hash; PID 16140, `index-DmLKF7Xc.js`. Sesión/productos 401 anónimo y oficial 404 desactivado. Conteos posteriores de DEV intactos. [Evidencia y guía](VALIDATION.md#run-70--directorio-y-catálogo-operativo).
- **RUN70_PARCIAL.** Próxima acción exacta: resolver alcance TLS del clúster compartido con el operador, acreditar el permiso de reutilización y las fechas oficiales de origen, y configurar las autoridades separadas. Sigue pendiente ligar el refresco a versiones oficiales ordenadas, certificar adopción y realizar aceptación autenticada. PF1 y RESET_DEV_VERIFIED preservados. Producción NO-GO.

## Ejecución activa

- **RUN-69 · DEV actualizado para revisión parcial**, base cc130423821fcd4d09892bce12e16b65b2f3c1f7. [Evidencia](VALIDATION.md#run-69--catálogo-digemid-y-control-dev). PF1 y RESET_DEV_VERIFIED conservados.
- XLSX original SHA-256 77c28f67946410bc8944937ee0f6ea8cb4300ac41e203daf4d6141d062da3584. GREEN PostgreSQL 18.4 aislado: 18.460 filas reconciliadas, 17.255 válidas, 1.205 inválidas, 2.895 señales de duplicados. Altas propuestas 14.559, excepciones 3.901. Interrupción a las 200 filas, reanudación, replay y trazabilidad PASS. Hash normalizado 64121c0d02fd62230c150bc51f6c981a6eb17b687984dde7d148a817ddaaa1ad.
- Comparación entre versiones, publicación y búsqueda PASS con datos sintéticos; adopción UI verificada hasta abrir el formulario. 147 .NET, 76 Vitest, 133 vistas Chromium sintéticas, builds y lint PASS. Pendientes flujo masivo de preparación clínica, refresh web, código DIGEMID publicado y adopción comercial con una referencia real.
- DEV backend/frontend instalados, PID 20280, readiness 200, plataforma anónima 401, catálogo oficial 404 con flags off. index-v6KBysty.js, 32 assets y HTML/SW verificados. PostgreSQL conserva 49 migraciones y cero boticas y referencias globales.
- Siguiente: acreditar condiciones de reutilización del Observatorio aplicables a MediPOS y aprovisionar las autoridades separadas. El lector SaaS requiere habilitar TLS del servidor PostgreSQL y validar VerifyFull. Con esos requisitos, fijar manifest privado, ensayar publicación aislada de revisiones autorizadas y luego evaluar carga DEV. Producción NO-GO.


## Referencias anteriores

### RUN-68 · Blue Studio\n\n- **RUN-68 · BLUE_STUDIO_UX_GLOBAL_CANDIDATO** sobre f7b8a28. [Evidencia](VALIDATION.md#run-68--blue-studio-ux-global-y-digemid). Cambios locales RUN-67 y PF1 preservados.
- A–D/F: composición, búsqueda, datos, métricas y cuenta compartidos. Build/lint, 212 casos Vitest focalizados (con revalidaciones), 7 unitarias de configuración, build de integración y PostgreSQL 18.4 desechable PASS. Chromium sintético final 133 vistas y controles en escritorio/tablet/móvil PASS. La tabla de licencias móvil permite desplazar hasta la acción con el teclado.
- DEV sirve index-zQGskZrX.js, index/JS/CSS/SW verificados por HTTPS. Readiness 200, plataforma anónima 401, PID 24204. Se conservaron backend, esquema 49 y datos del estado verificado en RUN-67.
- Siguiente: el operador revisa la galería y localhost:7243/plataforma. Búsqueda SaaS ampliada pendiente de credencial dedicada TLS y habilitación explícita del backend; el recorrido Google y el hardware POS quedan para aceptación.
- DIGEMID: falta una exportación oficial concreta con fecha, versión, SHA-256 y condiciones verificables de reutilización, así como roles separados de carga, curación y publicación. Con ese insumo fijar el manifiesto PF1, normalizar y probar publicación y selección en un destino aislado antes de considerar DEV. Publicación real NOT_RUN. Producción NO-GO.

### RUN-67 · Reset y actualización DEV

- RUN-67 sobre f7b8a28c117c8be87a26c069484178df0638c6ef, ci/postgres-diagnostics-8bc6b4c. [Evidencia](VALIDATION.md#run-67--reset-y-actualización-dev).
- **RESET_DEV_VERIFIED.** Respaldo privado completo de 39, restauración comparada con rollback PASS y ensayo del reset/upgrade PASS antes del COMMIT.
- PostgreSQL 18.4, 49 migraciones, 67 tablas, 61 FORCE RLS, un único usuario Google verificado coincidente con la allowlist y cero filas en las demás tablas de datos. Runtime restringido por loopback.
- Blue Studio instalado en frontend/dist. DEV https-local 7243, PID 24204 por loopback en la comprobación, HTTP 200 en readiness/React y coincidencia de JS/CSS/SW. Auth y plataforma anónimos 401.
- Siguiente: limpiar almacenamiento PWA en el perfil DEV, iniciar sesión con Google y comprobar directorio vacío. PF1 y Blue Studio preservados. Producción NO-GO.


### RUN-66 · Blue Studio global

- RUN-66 sobre 6e1235ee306936c6402a06525bc064c0719cecc2, rama ci/postgres-diagnostics-8bc6b4c, árbol inicial limpio. [Evidencia y matriz por módulo](VALIDATION.md#run-66--blue-studio-global-y-preflight-reset-dev).
- **BLUE_STUDIO_GLOBAL_CANDIDATO.** DataTable en 25 usos, filtros nativos compartidos, métricas compactas, cabeceras, estados, navegación y composición comercial preservadas.
- Build TypeScript/Vite, lint y 292 Vitest focales distintos PASS. Chromium 158, 133 capturas por versión más focos y reflow emulado. Cero overflow de página y errores JS en la matriz del bundle final. Filtros de Productos sin cruce en cuatro anchos.
- **RESET_DEV_BLOCKED.** PostgreSQL 18.4, 39 migraciones, 62 tablas y 56 FORCE RLS. El candidato espera 49. La identidad Google verificada coincide con la allowlist. 7243 sin listener. Sin respaldo, borrado, reinstalación del bundle ni revocación.
- Siguiente: el operador revisa la galería local. Para DEV, definir si se autoriza actualizar a 49 o se mantiene una versión compatible con 39 antes de adaptar S4 y ensayar recuperación. PF1 preservado. Producción NO-GO.


### RUN-65 · PF1

- Base 1d1d4571ffb57f859e106a54ad6bf713f02f48e3, rama ci/postgres-diagnostics-8bc6b4c, árbol inicial limpio. Protocolo v1.2 y ub-mode RUN-20.
- **PF1 / RUN-65 · PARCIAL CON BLOQUEOS.** [Evidencia y continuación](VALIDATION.md#run-65--pf1). A: fuentes/versiones por SHA-256, autoridad de plataforma por función e historial de curación; falta ensayo del circuito completo.
- B: descarga multipart por partes con escritor transaccional y revalidación del original. Node 33 MiB 5/5 y 12 vectores SHA nativos. C: lectura limitada a Productos/Inventario con admisión previa y lease vigente, política local PASS.
- D: fixture con drenaje, entrega verificada y retiro sintético; Recovery rechaza copias que contengan boticas congeladas. Fence ordinario impide registrar la custodia final y revocar tras congelar. Falta vía de mantenimiento restringida y evidencia de drenaje, retención/holds y custodia externa.
- Build .NET de integración y pruebas focales 7/7 PASS. Formato C# focal en copia LF y tipos estrictos de APIs TS PASS. Build frontend bloqueado por ausencia de tsc/dependencias. Vitest, E4 de navegador, PostgreSQL aislado, restore y L3 NOT_RUN.
- Siguiente: recuperar dependencias frontend del lockfile en un runner autorizado y ejecutar L1/L2 de A–D sobre el candidato. Para D, acordar autoridad de mantenimiento y evidencia externa antes del ensayo entre dos clusters aislados. Flags off. Producción NO-GO.


### RUN-64 · PWA

- Base 8d09643e0390c57a421046ff717e2d2f4a0451f7, rama ci/postgres-diagnostics-8bc6b4c. Protocolo v1.2, ub-mode RUN-20 y árbol inicial limpio.
- **RUN-64 candidato local.** [Evidencia](VALIDATION.md#run-64--lectura-del-envelope-v1-en-b-02). CI 47019968461 4486/4486 en PG18.7 y B-02 47019821176 5/6 pertenecen a la base publicada.
- Causa RED reproducida: Playwright .NET añade un $id dependiente de la posición de la fila, aunque IndexedDB conserva los nueve campos. El arnés lee JSON como texto y compara la estructura completa.
- GREEN Chromium/IndexedDB real con los dos órdenes de la cola. E2E build PASS y xUnit focal 12/12. Cardinalidad, IDs, conciliación y efectos PostgreSQL siguen en el piloto.
- B-02 con API y PG NOT_RUN local por falta de Docker/runner aislado. L3 del candidato pendiente. Producción NO-GO.
- Siguiente: el operador publica el cambio del arnés y verifica B-02 full por push sobre el SHA nuevo, en especial PWA POS UPGRADE y efectos finales. Usar dispatch full una vez solo si no se dispara por push.

### RUN-63 · Regresiones L3

- Base 8ac1153f47bcbce10a7b376906ab72d01e8ecd28, rama ci/postgres-diagnostics-8bc6b4c, inicio sin cambios locales. Protocolo v1.2 y ub-mode de RUN-20.
- **RUN-63 candidato consolidado local.** [Evidencia](VALIDATION.md#run-63--regresiones-l3-y-diagnóstico-del-upgrade-pwa). CI 46985612808 de la base: PostgreSQL 938/938, arquitectura 8/8, Vitest 754/754, unitarias 2785/2786 y build frontend FAIL.
- RED/GREEN: TS2550 → build limpio PASS. Inventario 106 vs 107 → 107 exactas; Kestrel 4/4 con capacidades Owner y OpenAPI. Vitest 36/36, ESLint focal PASS, filtro XML 11/11 Python, build E2E PASS.
- B-02 46928064022 intento 2 corresponde a 9c6c50f, cinco modos PASS y PWA_POS_UPGRADE FAIL ASSERT, sin atribución al motor.
- Sin Docker CLI, pipe local ni DOCKER_HOST configurado. E4 local del piloto NOT_RUN. Producción NO-GO.
- Siguiente: el operador publica, comprueba B-02 full disparado por push y ejecuta Backend validation - PostgreSQL 18 con scope=full. Ambos sobre el mismo SHA. Si B-02 no se dispara, ejecutar un solo dispatch full.

### MF5 · RUN-62

- Base 02e8e75900f1f327b6ea18ebefdd97c1b95139c6, rama ci/postgres-diagnostics-8bc6b4c. Diferencial local y plan del operador preservados. Protocolo v1.2.
- **MF5_CANDIDATO_FINAL**. [RUN-62](VALIDATION.md#run-62--mf5--cierre-técnico-frontend). 754 PASS, 0 FAIL, 0 SKIP, build/lint frontend PASS, Kestrel sintético 3/3, E2E/IntegrationTests compilados.
- A sincroniza las fronteras de las regresiones sin atribuir los timeouts de MF4 al producto. B–D incluyen chunks, nombres de inventario, densidad/impresión, recuperación de conflictos y capacidades Owner.
- Chrome HTTPS sintético PASS en rutas/roles seleccionados, teclado, PDFs 58/80 mm, fallo de chunk y F5 offline con bloqueo privado. Densidad 220 px, WCAG integral y aceptación comercial pendientes.
- E4/PG real/L3/E5 NOT_RUN para el candidato. Exportación >32 MiB, DIGEMID web y B7 operativo pendientes. Flags off. Producción NO-GO.
- Siguiente: el operador revisa y publica; ejecuta Backend validation - PostgreSQL 18 y B-02 isolated browser pilot con scope=full sobre el mismo SHA final. Validar la proyección de inventario en PostgreSQL 18.

### MF4 · RUN-61

- Base f96bdd2369cf56d62991ab3c0c71e29fd33a37d5, rama ci/postgres-diagnostics-8bc6b4c. Plan local del operador preservado. Protocolo v1.2.
- **MF4 implementado · validación integral BLOCKED**. [RUN-61](VALIDATION.md#run-61--mf4--plataforma-saas).
- Consola, licencias, Gmail, historial, categorías y preparación de exportación Owner sin ruta expuesta.
- Build/lint/diff PASS. L1 85/85 + 20/20. Chrome HTTPS sintético PASS. Suite final 742 PASS, 2 FAIL, 0 SKIP; POS y alta inicial 2/2 en recontrol focal.
- BLOCKED_CONTRACT catálogo oficial y señal autenticada de exportación. E4/L3 nuevos NOT_RUN, B7 y E5 pendientes. Flags off. Producción NO-GO.
- Siguiente: Revisar MF4. En MF5 reproducir POS tras revocación con espera del acceso y alta legal→sede con fronteras observables, y consolidar L3 sobre el SHA final exacto.

### MF3 integrado (RUN-60)

- Base 9c6c50fd0fd721f0f21a3325b6db64d0f3b57a77, rama ci/postgres-diagnostics-8bc6b4c. Plan local del operador preservado. Protocolo v1.2.
- **MF3_CANDIDATO_INTEGRADO**. A–D cerrados localmente. [RUN-60](VALIDATION.md#run-60--mf3--inteligencia-operativa).
- Inicio/Reportes, Comisiones, Notificaciones, Auditoría y Contingencia. Cambios de frontend y evidencia local.
- PASS build, ESLint, diff check y Vitest 722/722 en 70 archivos. Chrome HTTPS sintético PASS 1366/390/320 px. Base acreditada 4446/4446 y B-02 6/6 por SHA.
- E4/L3 nuevos NOT_RUN. Densidad de algunos directorios, lectura offline autorizada fuera del POS, deuda MF2, B7 y E5 pendientes. Flags off. Producción NO-GO.
- Siguiente: Revisar el diferencial de MF3 y continuar con MF4 tras autorización. Mantener L3 consolidado para MF5 sobre el mismo SHA de ambos workflows.


### MF2 integrado (RUN-59)

- Base `9aa65a197bfd12c33b7a86f9b2764b6e30096d47`, rama `ci/postgres-diagnostics-8bc6b4c`. Árbol inicial limpio. Protocolo v1.2.
- **MF2_CANDIDATO_INTEGRADO**. A–D implementados. [RUN-59](VALIDATION.md#run-59--mf2--operación-comercial) registra diferencial y verificación Chrome HTTPS sintética.
- A: PurchasesPage, ReceiptEditor y PurchaseReview. B: búsqueda POS, cobro directo y arqueos. C: directorios de mercadería/sencillo y borradores locales. D: piloto de apertura.
- PASS build y lint finales, diff check, compilación E2E. Vitest 716/716 previo al ajuste visual. Control posterior bajo carga 166/169 y revalidación serial PosPage/TransfersPage 65/65. Chrome: 7 filas de Transferencias, 5 de Caja a 1366×768; foco de lector, pasos móviles y cero escrituras.
- E4 y L3 NOT_RUN para el candidato. Quedan objetivo de 220 px en directorios, impresión real, rendimiento/N+1 de inventario para MF5, pendientes B7 y E5. Flags off. Producción NO-GO.
- Siguiente: publicar el diferencial en la rama diagnóstica. Verificar B-02 full por push del archivo E2E (dispatch full solo si no se disparó). Ejecutar Backend validation full en el mismo SHA y reconciliar resultados antes de acreditar MF0–MF2.


### MF1 integrado (RUN-58)

- Base `79e5c154b453cb1523a4f78ca45128b9da5bda4f`, rama `ci/postgres-diagnostics-8bc6b4c`. Diferencial MF1 en frontend y documentación existente. Plan local del operador preservado.
- **MF1_CANDIDATO_INTEGRADO**. Circuitos A Catálogo, B Excel/apertura, C Inventario y D regresiones acotadas cerrados localmente con protocolo v1.2.
- Símbolos: ProductsPage/CategoriesPage, ImportPage, InventoryOpeningPanel/InventoryPage, BranchSelection y Personal/Gmail. Cuatro circuitos con los contratos vigentes.
- PASS build, ESLint, Vitest 711/711 (70 archivos, 0 omitidas), diff check y Chrome HTTPS sintético. Productos 284→219 px, 5→6 filas. Inventario 277→217 px, 6→7 filas. [RUN-58](VALIDATION.md#run-58--mf1--catálogo-e-inventario).
- E4 NOT_RUN para el diferencial. MF0 CI 46774412334 conserva su evidencia de base, B-02 integrado pendiente. Flags off. Producción NO-GO.
- Siguiente: operador revisa y publica el diferencial. Retomar MF2 cuando lo autorice, con L3 consolidado (Backend validation y B-02) en un SHA exacto al cierre. Mantener aceptación real y riesgos B7 pendientes.

- **BACKEND_PARCIAL_CON_BLOQUEOS** sobre `142bab2283f1bd9704b1a0e43002a2422fa37ede` con cambios locales. Encargo local preservado. [RUN-51](VALIDATION.md#run-51--cierre-backend-diferencial), RUN-50 intacto.
- R/A: B-02 46671501338 cinco modos PASS y `PWA_POS_REPLAY FAIL BROWSER`. Se etiquetaron subpasos sin cambiar el comportamiento ni el gate. Config de roles PASS local; negativo PG y TLS dedicado pendientes.
- C1: 36 proyecciones con actores internos, referencias externas, netos y custodia acotada. Regresiones PG de commit huérfano, sobrescritura, aislamiento y replay preparadas. Volumen >8 MiB y autoridad de entrega con licencia inactiva pendientes.
- C2/D: dry-run no ejecutable bloquea históricos/dudas. Recovery GREEN 45→48 y cobertura 47→48; informe mantiene tráfico bloqueado. Faltan fence, registro/tombstones externos, autoridades/retención/holds y ensayo de backup/cifrado/restore.
- L1 PASS: 80 .NET, 8 arquitectura, 10 Python, build solución/E2E, formato, EF offline y diff. L2 NOT_RUN sin Docker. Catálogo oficial conserva RUN-49, sin cambios posteriores en sus fuentes ni publicación real.
- Próxima acción: operador recoge `pwa-diagnostics` del candidato y ejecuta los casos sintéticos indicados en BACKUP_RECOVERY_RUNBOOK. Después resolver los gates restantes de MB05 y ejecutar L3 consolidada sobre el SHA final. Flags off. Producción NO-GO.

- MB04 Exportación y seguridad sobre `1a9b7cbfcadc9b99b869090a1dd8bec50532ff25`. Árbol inicial limpio. RUN-50 conservado.
- R GREEN local: B-02 #46568326257 PWA_CONTROL FAIL ASSERT. Con precaché retenida, Chrome verificó fin prematuro de WaitForFunction con Promise y controller null; el predicado síncrono produjo controller activo. E4 completo NOT_RUN local.
- A preparado: el runtime no recibe EXECUTE ni membresía. El resumen exige sesión del lector dedicado por TLS y la autorización vigente sigue en la aplicación. La regresión PostgreSQL intenta con una GUC simulada y el runtime restringido.
- C1 implementado: 35 proyecciones comerciales con relaciones y custodia cifrada por intento. La migración 48 y sus grants quedan preparados. C2: política de preparación con fence, drenaje, revocación, retención, legal holds y tombstone externo; sin ejecución de retiro.
- Próxima operación: compilar solución/E2E y ejecutar los tests focalizados. Flags off, producción NO-GO.

- **MB04_CANDIDATO_PARCIAL** sobre `5cd2f8a741cf91482c28e9c4e327d0f7cd052355`, árbol inicial limpio. [RUN-50](VALIDATION.md#run-50), RUN-49 conservado.
- R: Browse/GoTo/SignIn con etiquetas saneadas, 10 Python PASS. Dispatch `pwa-diagnostics` excluido de L3. No hay causa PWA acreditada.
- A: SQL de conteos globales bajo RLS y rol dedicado NOLOGIN, API/React opt-in. C1: ZIP determinista de estructura y licencia con conteos, SHA-256, FK y constancia del hash. Un snapshot cambiado devuelve 409.
- D1: rechazo de permisos de escritura por columna; backup inspecciona la función opcional. Reconciliar propietario dedicado antes de habilitarla en un destino recuperado.
- Build solución, E2E y frontend, formato focalizado, ESLint, 110 .NET y 3 Vitest focalizados PASS. Primera pasada de plataforma 29/30 con timeout de revocación, aislado PASS. Casos PostgreSQL compilados; PostgreSQL/E4 NOT_RUN sin Docker.
- Próxima acción del operador: ejecutar B-02 con `pwa-diagnostics` sobre el SHA candidato cuando esté disponible; si el push ya inició la matriz, usar su job PWA. Después, ejercicio aislado del SQL de agregado, exportación sintética y guarda de backup; L3 exige ambos workflows y la matriz B-02 completa sobre el mismo SHA. Flags off. Producción NO-GO.

- MB04 · Control diferencial R sobre `837a8925b3a04530a5197d3b90c8716273ebb750`, árbol inicial limpio. [RUN-49](VALIDATION.md#run-49). B-02 #46562147538: legacy/direct/pricing/opening/access PASS; PWA `PWA_POS_SESSION FAIL ASSERT`, sin código HTTP ni aserción individual. Se conservan renovación, deltas, resync y las tres variantes E4. Causa sin acreditar; control MB03/L3 abierto, flags off.
- A/B · Dashboard de plataforma y directorio implementados sobre el GET protegido existente. Total global de boticas bajo opción de resumen; indicadores de licencias/propietarios acotados a la página y etiquetados. Búsqueda literal de razón comercial antes del cursor, vigencia derivada por el servidor y transiciones de licencia existentes. RED de UI confirmado, GREEN 29 Vitest, lint y build frontend PASS. Regresión PostgreSQL preparada.
- A/B · Catálogo: RED demuestra que refresh aceptaba otra fila con la misma huella. GREEN exige identidad de lote/fila más checksums; la publicación devuelve su ID y revisión aprobada y staging expone SHA de fila y filtro de duplicados. Se conservan las autorizaciones independientes y los snapshots comerciales.
- **MB04_AVANCE_INDEPENDIENTE.** L1: 156 pruebas .NET focalizadas y 29 Vitest, sin fallos ni omitidas; builds, ESLint focalizado, formato .NET focalizado y diff check PASS. L2: 133 pruebas HTTPS con dobles de identidad y persistencia PASS; PostgreSQL/E4 local NOT_RUN sin Docker.
- Siguiente acción del operador: publicar el candidato y acreditar L3 sobre su SHA con Backend validation y B-02. Mantener separado el fallo PWA de MB03, que requiere la aserción saneada de preparación de sesión. Exportación, purga y restore fuera de alcance. Flags off. Producción NO-GO.

- **MB03_CANDIDATO_INTEGRADO** sobre `36fb6f437c0c373cb0606330b04815ed4baa735d`, rama diagnóstica, árbol inicial limpio. [RUN-48](VALIDATION.md#run-48), RUN-47 intacto.
- B-02 de la base: cinco modos PASS y PWA_POS_PREPARE FAIL ASSERT. Se agregó diagnóstico por frontera. Backend 4361/4361 pertenece a 69aa72a.
- Renovación y deltas en integratedPosControls/workflow/api: RED/GREEN, TTL limitado, lock por navegador, catálogo y cursor atómicos, eventos intactos.
- E4 preparado en BrowserHost/CashPilotTests y gate XML: reinicio real, v1→v2 y acuse online durante corte. L1 33 Vitest, 11 preflight, 9 del verificador; builds, lint, formato y diff check PASS.
- E4 NOT_RUN sin Docker. L3 pendiente para el mismo SHA final. Flags off y producción NO-GO. Alertas/EXPLAIN conservan sus límites anteriores.
- Próxima acción: operador publica un solo SHA para el cierre del macrobloque, recoge B-02 automático y ejecuta Backend validation sobre ese SHA. Exigir PWA POS y sus tres variantes antes de aceptar o activar.

## MB02 · Control integrado

Base `a435500cc5f0c0c5911010335317b9a4da891237`. RUN-34 acredita los gates del candidato parcial MB01.

| Frente | MODIFY / ADD / conservar | Consumidores y comprobación |
|---|---|---|
| B1 | PlatformLicenseEndpoints, CreateTenantIdempotentlyHandler, NewTenantDialog | Añadir alta por reloj servidor con replay. Conservar hash por fechas. Revisar EmployeeInvitationSql y ServerSessionTicketStore antes de alterar autoridad. |
| B2 | SaleLine, OfflineSaleProcessor, configuración de ProductUnit | Preservar snapshots v1 hasta disponer de consumidores y pruebas de upgrade compatibles. |
| B3 | PurchasingStore, ConfirmPurchaseHandler, InventoryLot y FefoAllocation | Comprobar transacción, procedencia y orden de lotes. |
| B4 | PosPage, SaleConfirmationPosting y VoidSaleHandler | Preservar aislamiento de carrito, conciliación durable y reversiones originales. |

**Reanudación sobre 3c16feb.** B1: EvaluateOperationalAccess comunica el fin exclusivo de la ventana vigente en Lima. prepareOffline limita la autorización local por sesión, turno, licencia y 30 minutos. Falta la política de sesión 10h/4h y la modalidad de designación Gmail: la RLS legacy permite al destinatario aceptar, y requiere un Owner activo para aprobar. Preservar esa modalidad. Próximo paso de identidad: tabla/políticas aditivas para designación y reclamo verificado, con revalidación y pruebas de concurrencia bajo runtime.

B2: carrito y offline_sale.v1 utilizan la misma multiplicación exacta y redondeo ToEven final de línea (basePriceLine). La configuración de precios independientes permanece pendiente. SaleLine.ValidateSnapshots y el payload v1 reconstruyen el total a partir del precio base: una caja de 3 a S/1 no admite un precio base exacto con escala 4. Introducir snapshot de precio por presentación y payload offline versionado antes de habilitar edición; conservar eventos v1 pendientes.

B3: PurchasesPage/ReceiptEditor y purchasingApi preparan líneas con la revisión observada y envían una sola recepción. El marcador solo guarda el UUID de intención; Web Locks coordina pestañas, GET de constancia recupera tras F5. Compilación candidata con VITE_MB02_DIRECT_POSTING=true; el flujo ordinario conserva legacy. Falta ejecutar contrato PG/recepción concurrente, origen independiente de saldos de apertura y plantilla de carga inicial.

**0850958 · B3.** Recepción directa conserva la revisión de catálogo del momento de preparación. La recarga consulta automáticamente la constancia original por GET. Si no aparece, conserva el marcador y bloquea otra escritura. Consultar después abre la recepción real y actualiza existencias. Prueba DOM de recepción y pérdida de respuesta añadida. Stock de apertura sin compra documentada y plantilla de inventario independientes pendientes: lote, transferencia y valorización dependen de la línea de compra original. Una recepción real sí puede registrar las existencias iniciales. No usar una compra ficticia.

**0850958 · B4.** POS reconsulta una vez la operación original al entrar y conserva el bloqueo cuando el GET no acredita el resultado. El carrito sigue limitado al workspace y al identificador de caja. El ticket se abre por ID confirmado, con actualización de caché de stock y caja. El escenario PostgreSQL directo ahora compara movimientos originales/reversos, pagos mixtos, cierre de caja, comisiones, reporte, ticket y auditoría. Su ejecución aislada sigue pendiente.

### Control comercial MB02 · candidato anterior

**MB02_COMERCIAL_PARCIAL_CON_BLOQUEOS.** [RUN-34](VALIDATION.md#run-34) acredita MB01. [RUN-35](VALIDATION.md#run-35) registra los escenarios directos con dobles y los tests PostgreSQL preparados. El flujo directo en React se habilita en el artefacto de pruebas con `VITE_MB02_DIRECT_POSTING=true`. El build ordinario usa legacy. El operador despacha una vez Backend validation y B-02 sobre el mismo SHA publicado. Las rutas de este cambio no activan B-02 por push. En el navegador aislado y con el build directo, repetir recepción y checkout con pérdida de acuse, recarga, una sola escritura y anulación. La evidencia P0–P5 previa corresponde al build legacy.

En el runner PostgreSQL efímero, los escenarios nuevos se localizan con `dotnet test tests/MediPOS.IntegrationTests --filter "FullyQualifiedName~RecoverableOperationPostgreSqlTests"` desde `backend/`. El CI integral ya incluye este fixture. La aceptación directa en navegador requiere un artefacto separado compilado con el flag.

Siguiente tarea de B3: diseñar el documento de apertura y referencias de origen mutuamente excluyentes, preservar el origen en transferencias y exponer costo y fecha en valorización/vencimientos. Incorporar plantilla distinta de catálogo con validación por lote, confirmación explícita y constancia por unidad de trabajo. Verificar el upgrade y el aislamiento con PostgreSQL antes de habilitar una entrada sin compra documentada. B1/B2 quedan para la entrega del mismo MB02. Producción NO-GO.

### MB02_COMERCIAL_CANDIDATO sobre 9d5742d

B3: apertura documental Owner, línea con cantidad y costo base, relación de lote y copia de origen a transferencias. La plantilla Excel previsualiza el conjunto y la confirmación registra todas las filas en una transacción idempotente. Migración 41 preparada con FORCE RLS, claves y verificaciones diferidas de documento, auditoría y movimiento. Downgrade rechazado si existen aperturas. El fixture PostgreSQL comprueba replay, ausencia de compra nueva y procedencia de apertura conservada en sede destino.

B4: B-02 ejecuta builds legacy y directo en jobs aislados. P0–P5 permanecen en legacy. El escenario directo comprueba recepción y checkout con pérdida de acuse y recarga, carrito SPA, anulaciones, movimientos y pagos. El fixture de competencia usa dos cajas y dos actores. Docker ausente, PG/E4 NOT_RUN local. [RUN-36](VALIDATION.md#run-36)

Próxima acción: publicar un único SHA y despachar una vez B-02 y Backend validation sobre ese SHA. B-02 queda manual. Si falta su registro en la rama por defecto, usar el runner Linux aislado con el procedimiento de dos modos. Exigir P0–P5 en legacy, RECEIPT/CHECKOUT en directo y el gate PostgreSQL de apertura, transferencias y contención. Mantener el checkout directo opt-in hasta esa evidencia.

### MB02 fundamentos sobre 1f63e74

RUN-37 confirmó SQLSTATE 42703 durante ConfirmPurchase sobre esquema 34. El fixture ahora prepara los datos con el modelo EF correspondiente y usa las migraciones oficiales para llevar únicamente su base desechable a 34 antes de comparar el upgrade 34→37. Añadido 40→41 con comparación de filas y procedencia. La reversión de una comisión exige el importe opuesto. B-02 recupera el push limitado y conserva ambos modos. PG/E4 del candidato pendientes.

| Frente | Operación y archivos | Dependencia pendiente |
|---|---|---|
| B1 | MODIFY autenticación Google y `ServerSessionTicketStore`, directorio de titularidad y proveedor React. ADD POST `/auth/activity` y migración 42 de turnos nocturnos. `ExtendedPrivilegedSessions` es opt-in, sin valor nuevo en configuración. | Reclamo Gmail preautorizado sin implementar. El ticket actual acota su UPDATE RLS al paso pendiente de aprobación. Hace falta un flujo aditivo con autorización persistida, acceso por identidad verificada (id/subject y correo), verificación vigente del emisor bajo lock de licencia, y un único commit de membresía, sedes, horario, auditoría y consumo. Probar rollback, revocación y carrera en PG como runtime. |
| B2 | ADD resolución decimal en `SalePrice`. MODIFY selección de precio base común en `SaleLine` y `OfflineSaleProcessor`. La cotización de dominio distingue override, fallback legacy y mayorista indisponible. | Persistencia versionada, escritura de catálogo, snapshot con base del precio explícita en venta y offline v2 pendientes. Mantener API, cola v1 y precio base actuales mientras dichos consumidores no estén implementados y certificados. |

Licencia por reloj servidor y categorías se conservan de la base. La migración 42 cambia exclusivamente el CHECK horario y admite solo ventanas positivas inferiores a 24 h. Su Down fallará al validar el CHECK anterior si existen turnos nocturnos. Sin cambios de GRANT ni migraciones aplicadas.

**Estado MB02_FUNDAMENTOS_PARCIAL_CON_BLOQUEOS.** [RUN-38](VALIDATION.md#run-38--fundamentos-mb02-validación-local) acredita los checks locales. Publicar el candidato en la rama diagnóstica y comprobar el B-02 de push para ese SHA en ambos modos. Ejecutar una vez `Backend validation - PostgreSQL 18` por dispatch para el mismo SHA. Revisar primero `Historical34To37UpgradePreservesTwoTenantCommercialDataAndAddsEmptyInvitationStorage`, `Upgrade40To41PreservesPurchaseOriginsAndCommercialHistory`, la reversión de comisión del checkout directo, `ExplicitOvernightWorkWindowPersistsInItsStartingDay` y `PrivilegedEligibilityFindsOnlyOwnActiveOwnershipAndLeavesNoDiscoveryScope`. El siguiente cambio de B1 es caracterizar claim/revoke con los candados de `EmployeeInvitationHandler` y el rol runtime de `EmployeeInvitationStore`, antes de añadir la nueva modalidad. Sin activaciones ni MB03. Producción NO-GO.

### MB02 · Segunda reanudación sobre 1f63e74

**MB02_FUNDAMENTOS_PARCIAL_CON_BLOQUEOS.** GO para publicar como candidato de CI. Producción NO-GO.

| Frente | Cambio candidato | Frontera pendiente |
|---|---|---|
| Prioridad 1 | Se preservan la expectativa de signo, la preparación histórica y el trigger B-02 de RUN-38. | Nueva ejecución aislada de ambas regresiones y B-02 legacy/direct. |
| B1 | Gmail verificado preautorizado, diseño aditivo en migración 43, política específica de Owner y reclamante, revocación y replay de emisión. El callback OIDC abre ámbitos separados y la transacción de licencia coordina membresía, sucursales, turnos, auditoría y estado. El panel Owner recupera por GET con la intención original. | `Authentication:Google:PreauthorizedEmployeeInvitations` desactivado. Exigir la suite PostgreSQL aislada para concurrencia, expiración/rollback, alcance y revocación, y aceptación del callback con identidad verificada. Requiere `SELECT, INSERT, UPDATE (status, membership_id, completed_at)` sobre la tabla nueva al preparar el rol runtime de un destino autorizado. El fixture aislado ya concede esos permisos. |
| B2 | Migración 44 añade precios opcionales de catálogo y versión del snapshot por presentación. `SaleLine` separa cantidad vendida de cantidad base y preserva snapshot y ticket. La edición interna tiene versión y auditoría con el lock de catálogo existente. La migración deja los registros existentes en modo legacy y bloquea Down si existe estado V2. | Quedan por conectar edición versionada de catálogo, revisión/checkout y eventos offline v2 junto al v1. Los contratos de venta actuales, el outbox y el flujo directo conservan comportamiento legacy. |

[RUN-39](VALIDATION.md#run-39--fundamentos-mb02-segunda-reanudación) conserva los resultados locales y las fronteras sin ejecutar.

Siguiente comprobación operativa: CI integral y B-02 sobre un único SHA publicado por el operador. Priorizar regresiones históricas y los fixtures `GmailDesignationPostgreSqlTests` y `Upgrade43To44KeepsLegacySaleAndCatalogPriceSemantics`. Para B2, conectar el editor al mismo `ProductUnitConfigurationHandler` y su versión, luego las proyecciones de POS y de catálogo offline y un evento versionado. Habilitar únicamente tras equivalencia de estos consumidores. No hay migraciones aplicadas en destinos operativos. Producción NO-GO.

### MB02 · Integración B2 sobre 2655004

| Circuito | Implementación local | Evidencia pendiente |
|---|---|---|
| Catálogo y venta en línea | Editor de precios en la configuración versionada, proyección de precio efectivo, revisión de importe, factor y versión. Checkout y confirmación validan con el producto bloqueado. Ticket y borrador conservan la base del snapshot. | Acreditar conflicto real sin cobro ni movimiento y anulación con pagos/stock persistidos en PostgreSQL y navegador aislados. |
| Contingencia | Catálogo negociado v1/v2, cursores por versión y proyección de cambios con precio observado. V2 conserva UUID/hash en outbox y valida el precio tras bloquear caja y productos. V1 preserva su payload y cálculo. | Compilar migración aditiva, ejecutar regresiones y observar sincronización/replay reales en runner aislado. |
| Remates | Entrada manual se prepara en la misma apertura documental y usa el cliente de constancias existente. | Aceptación aislada de Gmail/sesiones separada del gate comercial de B-02. |

## MB01 v1.1 · Control B

**MB01_B_PARCIAL_CON_BLOQUEOS** sobre `caa21a581ed61de34ddbba733dbced382fc5725b`, rama `ci/postgres-diagnostics-8bc6b4c`. RUN-32 acredita F-010 y Compras en la base. B-02 quedó en 429 al adquirir CSRF. El candidato reutiliza CSRF en el arnés, incorpora los periodos de licencia y añade el directorio Owner de categorías. El reclamo preautorizado, la política de sesiones por rol y los precios por presentación siguen pendientes. Sin migraciones nuevas. [RUN-33](VALIDATION.md#run-33)

El operador publica una vez, verifica el SHA y deja que el push inicie B-02. Si no se activa, usa dispatch una vez. En paralelo, ejecuta Backend validation - PostgreSQL 18 una vez en la misma rama. Comprobar ambos SHA y exigir P0–P5, incluido 409 real, y suites unitarias, arquitectura, PG18 y frontend sin fallos u omitidas. Los bloqueos funcionales de B1/B2 requieren diseño y comprobación aislada aun si el candidato pasa. Producción NO-GO.

## MB01 · Control A

**MB01_A_CANDIDATO_ESTABILIZACION** sobre `3e6c521f84a1d55c8beeb8cf51622e0bad30356e`, rama `ci/postgres-diagnostics-8bc6b4c`. B0.1 corrige F-010 con RED/GREEN. B0.2 estabiliza COM-11 y delimita F-009 con diagnóstico de CSRF y envío del PUT obsoleto. La causa de UNITS_STALE sigue abierta. Sin cambios de contratos o migraciones. [RUN-31](VALIDATION.md#run-31)

El operador publica el candidato una vez, verifica el SHA remoto y deja que el push active B-02 por el cambio en `.github/workflows/b02-browser-pilot.yml`. En paralelo, inicia un único dispatch de `Backend validation - PostgreSQL 18` en esa rama. Ambos deben acreditar el mismo SHA. Solo usar dispatch de B-02 si el push no inicia el run.

**Reanudación:** `REANUDAR MB01 DESDE CONTROL A` con el SHA y ambos runs aprobados. Exigir unitarias, arquitectura, PostgreSQL y frontend PASS con cero omitidas, P0–P5 PASS y revalidación de F-009, F-010 y Compras. Si algún gate falla, conservar B1/B2 bloqueados y diagnosticar ese resultado en MB01. Producción NO-GO.

## RFA5B · Cierre definitivo para revisión

**RFA5B_CANDIDATO_CIERRE_DEFINITIVO · RADIOGRAFIA_CERRADA_CON_LIMITACIONES · PRODUCCION_NO_GO.** RFA5A_CIERRE_CON_BLOQUEOS. [RUN-30](VALIDATION.md#run-30) identifica los dos intentos sobre `f9ea19ebd09e46c1e141000049796fe3ab429448`. Se preservan RUN-01–29 y los diez hallazgos. F-009 queda delimitado a la rama de versión obsoleta sin estado HTTP. F-010 registra 23 casos fallidos y la hipótesis de composición sin dependencia atribuida.

**Cobertura acumulada.** 156 UC únicos en nueve familias. E1/E2/E3/E4/E5 = 2/24/102/28/0. PASS/BLOCKED/NOT_RUN/N/A = 19/135/1/1. Los totales de suites y los veredictos comerciales se contabilizan por separado. [Matriz](MATRIX.csv) · [Revisión arquitectónica](TO_BE.md#revision-final) · [Siete etapas y condiciones de release](ROADMAP.md#release).

**Comprobación documental.** 156/156 IDs únicos emparejados con su ficha, nivel y veredicto en nueve familias; 737 referencias Markdown locales resueltas, con destinos, anclas y rangos de líneas comprobados. `git diff --check` pasó. La revisión local se limitó a documentos.

**Acción final.** El operador revisa el diff documental y publica el cierre si lo acepta. El registro de pruebas conserva el SHA ejecutado; la publicación documental no requiere otra ejecución. E5, certificación técnica completa y autorización comercial quedan pendientes.

## Histórico · RFA5A candidato de validación integral

**RFA5A_CANDIDATO_VALIDACION** sobre `70a084d4493d2be2cfcc10e79dfd22133a22cf84` en `ci/postgres-diagnostics-8bc6b4c`. [RUN-29](VALIDATION.md#run-29) prepara el diagnóstico de F-009 y conserva los 156 UC y sus veredictos. Docker ausente, P0–P5 y gates integrales locales NOT_RUN.

El operador publica una sola vez y verifica el SHA final. El push del arnés activa B-02. En paralelo hace un único dispatch de Backend validation - PostgreSQL 18 sobre la misma rama y el mismo SHA. [Gates y acciones exactas](ROADMAP.md#gates-rfa5a). RUN-30 se reserva para el resultado externo. Si algún gate falla, la ronda cierra con bloqueos explícitos para RFA5B. Producción NO-GO.

## RFA4B · candidato de cierre

**RFA4B_CANDIDATO_CIERRE** sobre `f5dbea241e8e73d9b2e4cf9356c5db412b096bf2` en `ci/postgres-diagnostics-8bc6b4c`. [RUN-27](VALIDATION.md#run-27) cierra el encargo prioritario RFA4A con pendientes y conserva P5 FAIL en EDIT/UNITS. [RUN-28](VALIDATION.md#run-28) acredita la simplificación local del panel de conciliación. POS KEEP y cambios comerciales opcionales DEFER. Se conservan 156 UC y sus veredictos.

El operador revisa el candidato. La siguiente fase se inicia con los [gates RFA5A](ROADMAP.md#gates-rfa5a), empezando por identificar la aserción fallida de UNITS sobre un SHA y build acreditados. Frontend integral histórico 645/646, E5 y producción NO-GO.

## RFA4A · candidato de conciliación CAT-21

**RFA4A_CONCILIACION_CANDIDATA** sobre `55de01125954154f0a67ad61ff5ca812e760f14b`. [RUN-25](VALIDATION.md#run-25) acredita F-008 corregido en el alta local y CAT-21 hasta reentrada. [RUN-26](VALIDATION.md#run-26) registra la caracterización local y las etiquetas acotadas. CAT-21 E4 parcial/BLOCKED. Los 156 UC conservan sus veredictos.

El operador publica una sola vez en `ci/postgres-diagnostics-8bc6b4c` para activar B-02. Revisar el resumen del SHA y parar en la primera frontera fallida o presentar P5 completo para revisión. Producción NO-GO.

## RFA4A · corrección candidata F-008

**RFA4A_CORRECCION_CANDIDATA** sobre `2248381ffcd808533f2f8204ff8aeece4ce028cd` en `ci/postgres-diagnostics-8bc6b4c`. [RUN-23](VALIDATION.md#run-23) acredita el alta prematura. [RUN-24](VALIDATION.md#run-24) documenta el RED/GREEN de identidad de botón, confirmación y recuperación. Los 156 UC conservan sus veredictos. CAT-09 sube a E4 por el fallo real del baseline, con el candidato aún BLOCKED. CAT-21 permanece E2/BLOCKED.

**Siguiente acción del operador.** Publicar el candidato una vez en la rama diagnóstica. El push de la prueba E2E activa B-02. Revisar el resumen del nuevo SHA y conciliar por separado F-008 y el gate global de P5. RFA4B y L-06C–I siguen pendientes. Producción NO-GO.

## RFA4A · candidato F-008

RFA3 aprobada en `e1df3ec9e9fb1b346118a1b168450cf832862801`. **RFA4A_CANDIDATO** sobre ese HEAD en `ci/postgres-diagnostics-8bc6b4c`. [RUN-22](VALIDATION.md#run-22) registra la compilación, la validación del filtro y el alcance del arnés. Chromium/API/PostgreSQL NOT_RUN local por ausencia de Docker. Los 156 UC conservan sus niveles y veredictos. F-008 sigue abierto.

**Siguiente acción del operador.** Publicar el candidato en esa rama. El push de los cambios del arnés activa B-02 una sola vez. Revisar el resumen saneado del SHA publicado, desde P0 hasta P5, incluidos el recuento de POST y la lectura runtime. Detenerse en la primera frontera fallida. RFA4B, L-06C–I y producción quedan fuera de este intento.

## RFA3 · Candidato de cierre

- **RFA3_CANDIDATO_CIERRE.** Rama `ci/postgres-diagnostics-8bc6b4c`, HEAD `1deb4dae9ce5f11c4f9fc0f374837c5d67e1d1d4`. El diff desde `c521e9c5019b25371d45b9a661bb90588554e389` tiene 15 archivos de arnés y documentos. Sin cambios de aplicación frente a `52a5ced168dbef2e80145b4e9d115113f0a63755`. El MD de encargo preexistente sigue aparte.
- **RFA2_CIERRE_CON_LIMITACIONES.** [RUN-21](VALIDATION.md#run-21) concilia P0–P4 y P5 SEED/SEARCH. 156 UC, nueve familias, 2 E1 / 25 E2 / 103 E3 / 26 E4 / 0 E5. Veredictos sin cambios. P5 FAIL en CREATE/POST_LOST_ACK y etapas posteriores no alcanzadas. Aserción individual y causa indeterminadas. F-007 sigue E2.
- Análisis focalizado del arnés y contrato de alta, con los principios de ub-mode MIT ya leídos en RUN-20 (`3da62bf3fcfd2034de41f30d920d2739e566171f`). Sin instalación, pruebas ejecutadas ni CI. [F-008](FINDINGS.md#f-008--el-piloto-de-alta-local-falla-en-la-pérdida-inducida-del-acuse)
- **Checks documentales PASS:** índice/matriz/fichas, decisión TO-BE para 156 UC, nueve familias, ocho hallazgos, 668 enlaces locales y `git diff --check`.
- **Reanudación:** el operador revisa y decide si autoriza [el primer encargo RFA4A](ROADMAP.md#primer-encargo-rfa4a) en un runner aislado. Un solo intento de diagnóstico de alta con contraste de persistencia posterior y conservación de P0–P4. Frontend 645/646 de otro SHA, DEV sin atribución, E5 pendiente y producción NO-GO. L-06C–I siguen sin abrirse.

## RFA2 · Candidato de cierre anterior a RUN-21

- **RFA2_CANDIDATO_CIERRE**, aún parcial. Rama `ci/postgres-diagnostics-8bc6b4c`. HEAD documental `c521e9c5019b25371d45b9a661bb90588554e389`, aplicación `52a5ced168dbef2e80145b4e9d115113f0a63755`. [RUN-20](VALIDATION.md#run-20) detalla nueve familias, alcance, resultados y límites.
- 156 UC, 2 E1 / 28 E2 / 103 E3 / 23 E4 / 0 E5. AVI-05 sube a E2 en el detalle aislado y mantiene BLOCKED para la validación real. Veredictos acumulados: 19 PASS / 135 BLOCKED / 1 NOT_RUN / 1 N/A. CAT-22 N/A e INT-16 NOT_RUN.
- El operador publicó la instrumentación y suministró el resumen del único run. [RUN-21](VALIDATION.md#run-21) registra el resultado y el límite alcanzado.

## Cierre documental RFA0–RFA3 · 27/11/2026

- **RADIOGRAFÍA_DOCUMENTAL_CONSOLIDADA.** Rama `ci/postgres-diagnostics-8bc6b4c`, HEAD `52a5ced168dbef2e80145b4e9d115113f0a63755`. Se conserva el MD de L-06C aportado por el operador fuera de la carpeta de trabajo documental. [Entrada canónica](README.md).
- RFA0–RFA1 inventariados y RFA3 consolidada. RFA2 **PARCIAL**: 156/156 UC, nueve familias, 3 E1 / 27 E2 / 103 E3 / 23 E4 / 0 E5. Veredictos: 19 PASS / 135 BLOCKED / 1 NOT_RUN / 1 N/A. El cotejo documental con Python verificó los IDs de índice/matriz/fichas, estados, clasificación TO-BE, lotes asociados, F-001–007 y 631 enlaces locales. `git diff --check` PASS.
- [RUN-19](VALIDATION.md#run-19) acredita P0–P4 del SHA publicado. P5 falló sin aserción identificada. Frontend integral 645/646, DEV sin atribución, variantes por rol y E5 pendientes. Producción **NO-GO**.
- **Reanudación:** esperar instrucción explícita del operador que identifique fase, UC y alcance. Para investigar P5, pedir solo evidencia saneada de la primera aserción fallida o una reproducción aislada autorizada con SHA/build comprobados. No iniciar diagnóstico ni abrir L-06C–I con este cierre.

## RFA4 · L-06B · corte local previo a RUN-19

- Gate de entrada satisfecho con GO explícito, resumen sanitizado y HEAD `5a94de91a17592d5d3739426db8ec08223976758`. [RUN-17](VALIDATION.md#run-17) concilia P0–P4 por UC. L-06A acreditado para el recorrido ejecutado. Frontend integral y DEV siguen pendientes.
- **L-06B_CANDIDATO.** Filtros de texto, categoría y estado en servidor antes de paginar, recuperación de alta con el código original y P5 preparado. [RUN-18](VALIDATION.md#run-18) registra los 22 UC, F-003/F-007, verificaciones y variantes pendientes.
- El operador publicó el candidato. El resultado posterior quedó registrado en RUN-19 y las acciones operativas quedaron suspendidas.

## RFA4 · L-06A · corte local anterior a RUN-17

- Base `c26ee5090ebbc2d48a27bb25b8817554f6ec7adf`. [RUN-15](VALIDATION.md#run-15) reconcilia el CI B-02 45933239638 P0–P3 con PostgreSQL 18.7 y navegador real. L-01 acreditado para Owner. F-001 demuestra brecha de entrada limpia y persistencia por ID. DEV sigue sin atribución.
- **L-06A_CANDIDATO.** GET y pestaña Cierres (nuevo UC-CAJ-19), protección del borrador vaciado y pilotos P3/P4. [RUN-16](VALIDATION.md#run-16) incluye tabla de 19 UC, RED/GREEN, pruebas focalizadas y alcance pendiente. P3/P4 del candidato están NOT_RUN por Docker ausente. RFA2 parcial y gate frontend 645/646.
- El operador publicó la revisión de L-06A y suministró el resultado saneado de P0–P4. La entrada de L-06B y las variantes pendientes quedan registradas en RUN-17.

## RFA4 · B-02

- Baseline `781277c0032e8d4f364893191137254b3e024c2e`. Composición reutilizable implementada en `backend/tests/MediPOS.E2E`. Reutiliza fixture, seed, host y cookie/CSRF. Pilotos secuenciales P0→P3 preparados. [RUN-14](VALIDATION.md#run-14).
- **B02_CANDIDATO_PENDIENTE_RUNNER.** Restore en modo bloqueado por lockfile, compilaciones y preflight local aprobados. P0–P3 NOT_RUN por Docker ausente. L-01 pendiente GET HTTP+PostgreSQL. F-001 mantiene E3 exacta de RUN-13 y reentrada E4 pendiente. Frontend permanece en 645/646 en RUN-13. RFA2 parcial.
- Próximo paso del operador: revisar y publicar el candidato. Ejecutar **B-02 isolated browser pilot** sobre su SHA si el workflow ya está registrado en la rama por defecto, o seguir los comandos del [arnés](../../../backend/tests/MediPOS.E2E/README.md) en runner Linux aislado. Reconciliar los hitos y efectos por UC antes de autorizar L-06A.

## RFA4 · L-05B y cobertura global

- HEAD `e2ffd12f577234c943237e71361a8ee0716a8eb8`, rama `ci/postgres-diagnostics-8bc6b4c`. RUN-13 importado del MD. PostgreSQL 18.7 acredita el caso exacto F-001 y el estado L-01 por `StatusAsync`. Pendientes GET respaldado por PostgreSQL y B-02/E4. CI frontend 645/646.
- Compras 1/1 focalizado y 27/27 en su archivo. FAIL CI NOT_REPRODUCED, aserción fallida desconocida. Sin ajuste de prueba ni atribución al producto.
- RFA2 parcial, 155 UC, 119 E3 / 33 E2 / 3 E1 / 0 E4. L-06A–I definidos en ROADMAP, con L-02/03/04 incorporados a sus cortes y un habilitador común B-02 pendiente de autorización.
- Próximo paso exacto: revisar RUN-13 y recuperar solo la aserción fallida sanitizada del caso Compras si existe. El operador decide si combina un CI nuevo con el siguiente lote autorizado y si encarga B-02. Producción NO-GO.

## RFA4 · L-05 y evidencia de Caja

- HEAD de entrada `bc36ecc5b7b9e2e0cd4c52d6c8b9f00ab7790b76`. L-05 queda como candidato local. Los dos casos F-006 modificados pasan, con 44/44 en la repetición acotada. Se conservan los cinco fallos de otros casos de la primera corrida posterior y el fallo histórico sin nombre. Diagnóstico CI acotado validado con 11 fixtures. [RUN-12](VALIDATION.md#run-12).
- L-01 sigue `L01_CANDIDATO_PENDIENTE_CONTRATO_REAL`: HTTP del host con dobles PASS, prueba PostgreSQL NOT_RUN. F-001 exacto 100→10 compilado, NOT_RUN. E4 y causa DEV pendientes.
- Próxima acción del operador: revisar y publicar manualmente el candidato combinado y disparar **una ejecución nueva** de `Backend validation - PostgreSQL 18` sobre el SHA publicado. Reconciliar el resultado de ambas pruebas PostgreSQL y del job frontend. Luego acreditar el GET respaldado por PostgreSQL en aislamiento. L-02 requiere una decisión separada sobre alcance y permisos de historial.

## RFA4A · L-01

- Baseline `50b97a2c451a15ac59a21d06c11d266b81a77a68`; solo dos MD del operador sin rastrear al iniciar. Docker ausente. RED focalizado: caja abierta con esperado nulo dejó deshabilitado el botón en `toBeEnabled()`.
- **`L01_CANDIDATO_PENDIENTE_CONTRATO_REAL`.** Alternativa A implementada, 24/24 regresiones E2, lint/tipos y compilación aislada de tests .NET en PASS. [RUN-11](VALIDATION.md#run-11) conserva los resultados del baseline y separa contrato preparado de evidencia ejecutada. Próxima acción del operador: revisar el diff, ejecutar CI del candidato y verificar el GET aislado de estado abierto con JSON null siguiendo RUN-11. RFA2 sigue parcial y producción NO-GO.

## Corte RFA3 · FASE_03_COMPLETA para revisión del operador

26/11/2026. Rama `ci/postgres-diagnostics-8bc6b4c`, HEAD `5d3889806e11fea23a3ba19402c22c15635a1301`. El árbol de entrada contenía cambios documentales de 02B y los MD del operador sin rastrear. Se incorporó copia idéntica del resumen saneado que estaba en `docs/`. No hubo nueva ejecución. Gobierno, contratos, aplicación, tests y entornos operativos conservados.

- 9/9 familias y 155/155 UC clasificados en [TO_BE](TO_BE.md). [ROADMAP](ROADMAP.md) distingue el bugfix, las capacidades opcionales y las validaciones de los circuitos conservados. Seis hallazgos, un P1 reproducido a E2, sin P0 demostrado.
- RFA2 permanece **FASE_02_PARCIAL** conforme al corte inmediatamente inferior. E4 cero. Falta atribuir el FAIL frontend del run 45891472332. La falta de nombre no identifica un séptimo defecto.
- **Próxima acción exacta del operador:** revisar [L-01](ROADMAP.md) y aprobar, si procede, caracterización del GET de caja abierta en destino efímero y corrección mínima A en la guarda de Sencillo. Cualquier nuevo campo de saldo, directorio de arqueos/compras o búsqueda transversal precisa decisión independiente. RFA4/RFA5 siguen sin iniciar. **NO-GO producción.**

## Corte 02B · reconciliación cerrada, FASE_02_PARCIAL

HEAD y run coinciden en `5d3889806e11fea23a3ba19402c22c15635a1301`. RUN-10 importado después de RUN-09; 905/905 en 99 clases contra PostgreSQL 18.7, frontend 641/642 y fallo innominado. 3 E1, 34 E2, 118 E3. 133 BLOCKED, 1 FAIL, 1 N/A, 1 NOT_RUN, 19 PASS. Los 155 IDs se conservan. B-01 queda resuelto para las aserciones citadas en [VALIDATION](VALIDATION.md#run-10). Quedan el cierre exacto 100→10 y GET open de Sencillo, B-02 de navegador y B-03 externo. UC-TRA-01 conserva FAIL comercial E2 pese a la evidencia E3 del ledger. Sigue el diagnóstico RFA3 autorizado.

## Continuación 02B · preflight

- HEAD `5d3889806e11fea23a3ba19402c22c15635a1301`, rama `ci/postgres-diagnostics-8bc6b4c`. Sin cambios rastreados al iniciar. Entre `2c54e1f7` y este SHA solo cambió documentación, por lo que RUN-01–08 conservan su alcance. Se preservan los dos MD de 02B sin rastrear.
- El encargo no incluye URL ni resumen del run nuevo. Solicitado exclusivamente el resumen sanitizado. Docker ausente en PATH y en la ubicación estándar, sin destino aislado acreditado. Mantener B-01/B-02 y el FAIL E2 de Sencillo hasta incorporar evidencia válida. Trabajar mientras tanto en el contraste de aserciones y F-005 multi-ID.
- RUN-09 / F-005, 1 PASS, 0 FAIL, 0 SKIP. Tres GET en frío, cero en la vista de Lotes con caché vigente y tres GET de otra sede. Límite E2. Se cotejaron candidatos de Caja/Sencillo y los cuatro NOT_RUN sin importar resultados aún.
- **FASE_02_PARCIAL.** 155 casos, 128 E2, 27 E1, 0 E3/E4. Próximo paso exacto al recibir el resumen: conciliar SHA, attempt, motor y clases completas, vincular primero aserciones de Caja/Sencillo en VALIDATION y reflejar el alcance por UC. Conservar los huecos de 100→10 y del GET `open` si el resumen no los demuestra. E4 requiere B-02. RFA3 solo podría planificarse de forma condicionada tras revisión del operador. Producción NO-GO.

## FASE_02_PARCIAL · RFA2

- Preflight 26/11/2026 Lima. HEAD `2c54e1f71aa6f66a67190d37eacda6ada71f4b0f` en `ci/postgres-diagnostics-8bc6b4c`, sin diferencias rastreadas. Se conservan los dos MD del operador sin rastrear. Docker no disponible en PATH, sin destino PostgreSQL aislado acreditado. E3/E4 bloqueados y DEV excluido. Fixture revisado: crea su propio Testcontainers, aplica migraciones allí y utiliza roles de prueba. Próxima acción: piloto E2 de Caja, antes de Sencillo.
- F-001. CashPage en jsdom, 12 PASS, 0 FAIL, 0 SKIP. Se ejercitó confirmación, cierre incierto, reconsulta y alcance con respuestas simuladas. Secuencia real 100→10, persistencia y reentrada por navegador requieren E3/E4. Siguiente: Sencillo, comparar el doble heredado con el contrato de caja abierta.
- F-002. Sencillo heredado 14 PASS y caracterización DOM fiel del campo nulo 1 PASS, 0 FAIL, 0 SKIP del runner. Veredicto comercial de la variante DOM: FAIL, botón deshabilitado y cero POST pese a caja abierta y saldo inicial positivo. Persistencia y E4 pendientes. Siguiente: POS y lotes agrupados de las nueve familias.
- POS: RUN-03, 42 PASS DOM. Confirmación, pérdida de respuesta, ticket y anulación ejercitados con doble. E3/E4 pendientes.
- Catálogo: RUN-03, 35 PASS. F-003 reproducido como filtro de página en RUN-04, sin incumplimiento acreditado.
- Compras / Inventario: RUN-03, 44 PASS. RUN-04 confirma acceso de compra sin referencia por ID y 1 GET de nombre en frío, sin nuevas lecturas al cambiar a Lotes con el mismo ID. Pago, stock, RLS y rollback requieren B-01.
- Mercadería: RUN-03, 15 PASS y 1 FAIL de sincronización de una aserción. RUN-05 permite observar el caso PASS aislado. Custodia, concurrencia y acuses reales pendientes.
- Reportes / Comisiones: RUN-03, 21 PASS. Auditoría / Avisos: 15 PASS. Ambos E2, reconciliación de agregados, deduplicación y persistencia pendientes.
- Acceso: RUN-03, 54 PASS y RUN-06 añade 14 PASS de invitaciones. Plataforma: RUN-03, 27 PASS y un FAIL de lectura en curso. El mismo caso pasa en RUN-05. Ninguna prueba usó Google real ni concedió autoridad operacional.
- Contingencia: RUN-03, 5 PASS y RUN-06 añade el PASS de exclusión de APIs en la caché del shell. Restan E3/E4 y controles de Recovery/integraciones.
- RUN-07 cierra el hueco DOM de F-001: un POST de 10, faltante 90 en acuse simulado, URL limpia sin historial y GET por dirección original. Fila, importe calculado y auditoría reales quedan bloqueados.
- .NET: salida segregada bajo obj evitó archivos ocupados sin detener procesos. VSTest abortó por conexión testhost; RUN-08 en proceso xUnit, 688 PASS, 0 FAIL, 0 SKIP. Frontend total: 306 PASS, 2 FAIL y 0 SKIP ejecutados, con los dos fallos verdes en el recheck estricto. F-006 registra el riesgo de repetibilidad sin adjudicar un defecto de aplicación.
- Gate acumulativo: 155 UC, 128 E2 y 27 E1, E3/E4 cero. 148 BLOCKED, 4 NOT_RUN, 1 N/A, 1 PASS y 1 FAIL. Doce escenarios en 9/9 familias, seis hallazgos. Bloqueos B-01/B-02 en [VALIDATION](VALIDATION.md). Pendiente de revisión del operador.
- Siguiente acción exacta: una vez disponible Docker en un runner autorizado, verificar aislamiento y ejecutar el comando PostgreSQL piloto de VALIDATION. Empezar por F-001 con caja sintética 100→10 y luego F-002 con el GET real de caja abierta y despacho/recepción. Recuperar primero E3/E4 sobre esos mismos IDs. RFA3 requiere otro encargo.

## Cierre previo

**FASE_01_COMPLETA · RFA0–RFA1.** Baseline de cierre `939ad83a5da8de3ceb7d4308879f6ac470546b9f`, rama `ci/postgres-diagnostics-8bc6b4c`. Árbol limpio y sin diferencias con la referencia al iniciar. Orden de trabajo original Sol/Medium. Inventario inicial preservado desde `7d453285252d2bf9279cb7c42e1ac95f4f8c70c6` con cambios UAX registrados en el [inventario](USE_CASES.md).

- Caja/POS quedó en 18/18 E1. Se añadió solo la referencia de políticas SQL para confirmación. La reanudación comenzó en UC-CAT-08, después cerró Compras, Transferencias, Reportes, Avisos, Acceso, Plataforma y Contingencia. Los 74 E0 iniciales se trazaron y reposición interna se registró como UC-REP-17.
- Gate estático: 9/9 familias, 27/27 declaraciones del router mapeadas o justificadas y 123/123 contratos HTTP en inventario, ficha y matriz. 155/155 IDs únicos con E1 y NOT_RUN, 0 E0. Los checks cotejaron nivel, estado, enlaces, referencias de pruebas y cinco IDs de hallazgo. Se cuentan ocho Mermaid por inspección del texto.
- Artefactos: [cobertura y fuentes canónicas](README.md), [inventario](USE_CASES.md), [matriz](MATRIX.csv), nueve fichas accesibles desde la cobertura y [hallazgos con recetas](FINDINGS.md). Las referencias a tests no aportan ejecución. Build servido, datos reales y esquema activo no se determinaron.
- Siguiente acción exacta: revisión documental por el operador. Solo con nuevo encargo de RFA2, retomar primero F-001 desde la [receta de Caja](flows/01-caja-pos.md), comparar listado de activas, consulta por ID y arqueo para el caso S/100 → S/10 sin movimientos en un entorno aislado autorizado. Después contrastar F-002 con caja abierta, saldo positivo y consulta de estado del servidor. F-001 y F-002 tienen confirmación estática externa y reproducción pendiente.
