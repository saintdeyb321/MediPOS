# B05 · Dominio comercial de MediPOS

**R0–R2 aprobados. R3–R6 autorizados sobre `cc3346858a71a309692654a9f49b2a5a694cdc00`. Producción NO-GO.**

## Decisiones aprobadas para la reconstrucción

- Productos ofrece Venta general, Medicamentos y Categorías. Sus fichas consultan stock, lotes, costos e historial con proyecciones acotadas. Añadir existencias deriva a Abastecimiento con el producto preseleccionado.
- `features/supply` posee Ingresos, Proveedores, Costos y Pendientes. Una grilla manual/XLSX captura compra y apertura con sus permisos, documentos y transacciones propios.
- Proveedores reúne identificación, contacto, historial, costos y obligaciones. Owner administra. Farmacéutico puede dar un alta contextual mínima con autorización explícita de sede y turno.
- Todo lote sujeto a vencimiento participa en avisos, consultas, elegibilidad y FEFO. Capital abarca todos los productos con costo conocido. Físico, vencido, reservado, vendible y tránsito conservan su significado y se concilian sin duplicar existencias.
- La apertura puede distribuirse mediante las reservas y traslados existentes. Sus lotes conservan procedencia de apertura. Inventario conserva ajustes, mermas, mínimos, vencimientos y movimientos.
- Presentaciones converge en el contrato versionado preservando clientes y recuperaciones admitidos. Retirar mutaciones y componentes exclusivos de XML UBL, PDF, consulta SUNAT y Clave SOL del flujo operativo. Conservar custodia, lectura histórica y deduplicación documental. SUNAT/CPE deshabilitado.

HEAD y upstream registrado localmente coincidían, con diff inicial vacío. Este paquete gobierna B05. B04 conserva su evidencia y sus invariantes verificadas. Las rutas de los cuadros se leen bajo `frontend/src` o `backend/src` según el proyecto. En HTTP, `T` representa `/api/tenants/{tenantId}` y `S`, `T/branches/{branchId}`.

**Método y límites.** GitNexus 1.6.12 tenía a MediPOS indexado en `ecfb687f`, 94 commits detrás de HEAD. El intento con `gitnexus analyze --index-only --skip-agents-md --skip-skills --workers 2 .` terminó con código 1 y el índice conservó su SHA anterior. El analizador también informó cobertura parcial de enlaces C#. Todos los recorridos y decisiones citados se obtuvieron de Git, `rg` y lectura dirigida de rutas, contratos, DI, SQL, migraciones y pruebas. Evidencia de auditoría estática. Los resultados de ejecución de B04 se citan como antecedentes.

## R0 · Diagnóstico AS-IS

| Hallazgo | Evidencia y consecuencia |
|---|---|
| Productos actúa como anfitrión de operaciones ajenas | `ProductsPage` monta `InventoryPage` en Lotes, `InventoryMovements` en la ficha, `PurchasesPage embedded` y `SupplierUblReceipt` en Pedido. `CatalogIntake` vuelve a seleccionar sede y origen y monta otra compra o `InventoryOpeningPanel`. La ficha tiene consultas válidas, pero el tab Lotes arrastra ajustes y apertura. [Productos](../../../frontend/src/features/catalog/ProductsPage.tsx#L250) · [Ingreso contextual](../../../frontend/src/features/catalog/CatalogIntake.tsx#L14) |
| Abastecimiento es una variante de Compras | `SupplyPage` monta `PurchasesPage continuous`. La página decide entre grilla directa, editor previo, UBL y borrador persistido según flags, props y URL. `InventoryPage` aún enlaza a `/compras?nueva=1&origen=inventario` y monta apertura propia. `GlobalPurchases` y `PurchaseHistory` conservan enlaces a ambas familias. El mismo resultado físico tiene varias entradas y protocolos de recuperación distintos. [Compras](../../../frontend/src/features/purchasing/PurchasesPage.tsx#L45) · [Inventario](../../../frontend/src/features/inventory/InventoryPage.tsx#L62) · [Rutas](../../../frontend/src/app/router/routes.tsx#L65) |
| La duplicidad cambia el contrato | `DirectPurchaseHandler` llama a crear, reemplazar líneas y confirmar dentro de la constancia. El flujo previo expone las tres operaciones separadas y recupera por intención de alta, versión o estado del documento. Ambos llegan a `ConfirmPurchaseHandler` y `IPurchaseReceiptWriter`. Apertura sí tiene otra semántica y un DTO base con SKU sin presentación. Su experiencia manual más XLSX está duplicada, aunque sus efectos documentales son legítimos. [Compra directa](../../../backend/src/MediPOS.Application/Modules/Purchasing/DirectPurchaseHandler.cs#L21) · [Contratos HTTP](../../../backend/src/MediPOS.Api/Tenant/PurchasingEndpoints.cs#L58) · [Apertura](../../../backend/src/MediPOS.Application/Modules/Inventory/InventoryOpeningHandler.cs#L14) |
| UBL enlaza historia y escrituras en curso | `SupplierUblImportStore` crea un borrador con vínculos por línea. `PurchasingStore.HasSupplierInvoiceAsync` protege las líneas y `DocumentExistsAsync` consulta facturas vinculadas para impedir duplicado. `PurchaseDirectoryReader.PurchaseAsync` proyecta `FromSupplierInvoice`. Retirar la UI o el parser es separable de preservar esas reglas y evidencia. [Store](../../../backend/src/MediPOS.Infrastructure/Modules/Purchasing/Persistence/PurchasingStore.cs#L11) · [Lector](../../../backend/src/MediPOS.Infrastructure/Modules/Purchasing/Persistence/PurchaseDirectoryReader.cs#L71) · [Parser y conversión](../../../backend/src/MediPOS.Infrastructure/Modules/Purchasing/Ubl/SupplierUblImportStore.cs#L87) |
| Las lecturas no emplean un vocabulario uniforme | `InventoryDirectoryReader.StockAsync` entrega disponible sin reserva y físico aparte. `LotStockDetails.SellableQuantityBase` solo resta reserva. `OperationalInventoryQueries.Stock` y POS aplican actividad y fecha. `BranchCatalogPolicy.Project` llama físico a la suma de buckets que SQL ya redujo por reserva. Es dato del snapshot de contingencia. Además `InventoryExpirationQueries.InRange` y `CapitalLots` filtran o clasifican solo medicamentos aunque POS excluye lotes vencidos de venta general. Los permisos y la fecha Lima forman parte de estas proyecciones. [Inventario](../../../backend/src/MediPOS.Infrastructure/Modules/Inventory/Persistence/InventoryDirectoryReader.cs#L34) · [Vencimientos](../../../backend/src/MediPOS.Application/Modules/Inventory/InventoryExpirationQueries.cs#L22) · [Capital](../../../backend/src/MediPOS.Application/Modules/Reporting/Operational/OperationalInventoryQueries.cs#L104) · [Offline](../../../backend/src/MediPOS.Application/Modules/OfflineSync/BranchCatalogPolicy.cs#L23) |
| Hay dos contratos de presentación y un flag con mayor alcance | `PUT /products/{id}/units` usa `ReplaceProductUnitsHandler`. `PUT /products/{id}/unit-configuration` usa `ProductUnitConfigurationHandler` con versión y precios. La ficha usa el segundo. `VITE_MB02_DIRECT_POSTING` decide también el checkout de POS y participa en el gate offline, por lo que retirar su uso en compras exige conservar esos consumidores. [Catálogo HTTP](../../../backend/src/MediPOS.Api/Tenant/CatalogEndpoints.cs#L98) · [POS](../../../frontend/src/features/pos/PosPage.tsx#L38) · [Contingencia](../../../frontend/src/shared/api/posOffline.ts#L1) |
| Proveedor y caché tienen caminos fragmentados | `SuppliersPanel` selecciona, crea y concilia en compra y UBL. Los endpoints de lista por sede y por tenant aplican ámbitos diferentes. `GlobalPurchases` muestra un listado legacy, mientras los costos y obligaciones tienen paneles separados. Apertura, confirmación legacy y compra directa invalidan conjuntos distintos de claves. El directorio de administración usa su propio ámbito. [Proveedor](../../../frontend/src/features/purchasing/SuppliersPanel.tsx#L36) · [Compra legacy](../../../frontend/src/features/purchasing/usePurchaseReceipt.ts#L40) · [Invalidación](../../../frontend/src/shared/api/workspaceFreshness.ts#L3) |
| Dos paquetes B04 figuraban como activos | `git ls-files -s` devolvió el mismo blob `3d0be72ca990e5de288cf5002d9202b48a9441e7` para `docs/B04_ACTIVO.md` y `docs/audit/rfa/B04_ACTIVO.md`. El [checkpoint](CHECKPOINT.md) nombra B05 como único paquete activo. La copia de nivel raíz se trata como referencia histórica y su consolidación documental queda en R6. |

La redundancia de pantalla y de coordinadores de solicitud está verificada. El trazado no acredita motores separados de confirmación de compra ni un ciclo de llamadas en runtime. Sí acredita ida y vuelta de dependencias entre catálogo, compra e inventario en React, y tipos de procedencia de Traslados dentro de Inventario en dominio. Las propiedades de navegación y obsolescencia se verificaron en fuente. La frecuencia de uso de rutas antiguas requiere inventario de consumidores o aprobación de su corte en R5.

### Dependencias verificadas

```mermaid
flowchart LR
  Routes["Router"] --> P["ProductsPage"]
  Routes --> I["InventoryPage"]
  Routes --> H["PurchasesPage"]
  Routes --> S["SupplyPage"]
  S -->|continuous| H
  P -->|tab Lotes| I
  P -->|ficha| M["InventoryMovements"]
  P -->|pedido manual| H
  P -->|pedido XML| X["SupplierUblReceipt"]
  P --> C["CatalogIntake"]
  C -->|compra| H
  C -->|apertura| O["InventoryOpeningPanel"]
  I --> O
  I -->|enlace compras| H
  H -->|XML| X
  H -->|directa| D["DirectPurchaseHandler"]
  H -->|legacy| F["ConfirmPurchaseHandler"]
  X -->|conversión| B["Borrador de compra vinculado"]
  B -->|confirmación posterior| F
  D --> F
  D --> R["PurchaseDistribution"]
  F --> W["IPurchaseReceiptWriter"]
  O --> A["InventoryOpeningHandler / Store"]
  W --> DB[("Lotes / movimientos")]
  A --> DB
  R --> DB
  DB --> V["Disponibilidad / POS / reportes / offline"]
```

```mermaid
sequenceDiagram
  participant UI as Compras o Abastecimiento
  participant API as PurchasingEndpoints
  participant D as DirectPurchaseHandler
  participant F as ConfirmPurchaseHandler
  participant DB as PostgreSQL
  participant Q as Consultas operativas
  alt Recepción directa
    UI->>API: POST purchase-receipts, líneas versionadas, intención
    API->>D: DirectPurchaseInput
    D->>DB: Recuperar intención o abrir transacción
    D->>DB: Crear y preparar compra, bloquear versiones
    D->>F: Confirmar con revisión
    F->>DB: Compra confirmada, lotes y movimientos
    opt Precio autorizado o reparto
      D->>DB: Actualizar precio o reservar / despachar
    end
    D->>DB: Commit junto con constancia
  else Compras legacy o borrador vinculado a UBL
    UI->>API: Alta o conversión, líneas, luego confirmación
    API->>F: Confirmar documento y revisión
    F->>DB: Registrar efectos de inventario y auditoría
  end
  UI->>Q: Revalidar vistas del ámbito
  Q->>DB: Leer estado confirmado
```

### Entradas, responsabilidad y escritores reales

| Capacidad | UI → HTTP y entrada | Aplicación y propiedad → persistencia → consumidor |
|---|---|---|
| Identidad y adopción | `ProductsPage`, `ContextualProductDialog`, `CreateProductForm`, `useCatalogWrite` → POST `T/products/local`, `T/products/from-global`. PUT `T/products/{id}/local-data`, `/status`. Lectura `T/global-products` | `CatalogEndpoints` → `CreateLocalBusinessProductHandler`, `CreateBusinessProductFromGlobalHandler`, `UpdateLocalProductHandler`, `SetBusinessProductStatusHandler` → `BusinessProductStore`, `BusinessProduct` y unidades iniciales. SKU/constancias de catálogo. Consumen búsqueda operacional, POS, grilla, XLSX y proyecciones offline. |
| Categorías y referencias DIGEMID | `CategoriesPage` → GET/POST `T/categories`, PUT `T/categories/{id}`. `OfficialCatalogWebEndpoints` para catálogos oficiales, `CatalogDirectoryQueries.GlobalProductsAsync` para consultar/adoptar | `TenantCategoryMaintenance` modifica categorías privadas. Curación/publicación oficial usa autoridades de plataforma y sus propios stores. Adopción crea el producto del tenant sin escribir la referencia global. Mantener categorías referenciadas, RLS y las dos autoridades. |
| Alta de catálogo desde Excel | `ImportPage`, `/importacion` → POST `T/product-imports`, GET plantilla/resultado, POST recuperación del trabajo | `ImportEndpoints` → `ImportProductsFromExcelHandler` → `ProductImportStore` escribe trabajo, resultados, producto, unidad base y auditoría. Capacidad de catálogo independiente de XLSX de mercadería. No crea stock. |
| Presentaciones y PVP | `ProductDetailPanel/UnitEditor`, `catalogApi` → PUT `T/products/{id}/unit-configuration`, `/units`, `/prices`. La compra directa puede aceptar un precio | `ProductUnitConfigurationHandler` / `ReplaceProductUnitsHandler` → `ProductUnitConfigurationStore` / `ProductUnitStore`. `UpdateBusinessProductPricesHandler` conserva reglas de catálogo y deja trazabilidad de la línea de compra cuando aplica. Mantener versión, factores, snapshots, precio por presentación y mayorista. |
| Compra | `PurchaseLineGrid`, `ReceiptEditor`, `PurchaseTermsFields` → POST `S/purchase-receipts` con `DirectPurchaseInput` y clave, o POST `S/purchases`, PUT `T/purchases/{id}/lines`, POST `T/purchases/{id}/confirm` | `CreatePurchaseHandler`, `ReplacePurchaseLinesHandler`, `ConfirmPurchaseHandler`, `PurchaseRevision`, `Purchase`, `PurchaseLine`, `PurchasingStore`. `PurchaseReceiptWriter` agrega lotes y movimientos. Inventario, POS, costos, reparto y auditoría leen los efectos confirmados. |
| Apertura | `InventoryOpeningPanel` desde Inventario y Catálogo → GET plantilla, POST vista previa y POST `S/inventory/openings` con `InventoryOpeningInput` | `InventoryOpeningHandler.ReceiveAsync` bloquea licencia y productos, exige Owner y referencia, resuelve SKU y escribe vía `InventoryOpeningStore.StageAsync`. `InventoryOpeningLine` mantiene procedencia y costo base. Inventario, traslados y capital consumen esa fuente. |
| XLSX de mercadería y UBL | `PurchaseWorkbookActions` → GET `S/purchase-workbook`, POST `/preview`. `SupplierUblReceipt` → `S/supplier-ubl-imports`, revisión y conversión | `PurchaseWorkbookService` y `PurchaseWorkbook` validan paquete y resuelven referencias sin escritura comercial. Los handlers UBL persisten evidencia y revisión. Conversión escribe borrador y enlaces, sin stock. `ConfirmPurchaseHandler` realiza la recepción posterior si corresponde. |
| Proveedores, costos y obligaciones | `SuppliersPanel`, `PurchaseHistory`, `SupplyReadViews`, `PurchasePaymentPanel` → `T/suppliers`, `S/suppliers`, `T/purchases/history`, `/costs[/{id}]`, `/payables`, `/{id}/payments` | `CreateSupplierHandler` y `PurchasingStore` crean o reutilizan. `PurchaseCosts` / `PurchaseDirectoryReader` leen snapshots confirmados y comparables. `PurchasePayments` registra asiento o reversión, controla saldo bajo bloqueo y conserva auditoría. Caja usa sus propios contratos. |
| Lotes, mínimo, mermas y ajuste | `InventoryPage`, `InventoryForms`, `useInventoryWrite` → GET disponibilidad/movimientos, stock/lotes/vencimientos. PUT `S/products/{id}/stock-threshold`. POST `T/inventory/lots/{id}/adjustments` | `InventoryDirectoryQueries` / `InventoryDirectoryReader` leen. `AdjustStockHandler` / `StockAdjustmentTransaction` aplican delta al lote bloqueado, con movimiento, motivo y sin consumir reserva. El mínimo es configuración independiente y no mueve stock. |
| Distribución y traslados | `PurchaseLineGrid` envía asignaciones y `dispatchNow`. `TransfersPage`, `DispatchGoods`, `ReceiveGoods` consumen POST `T/transfers` y `/{id}/approve\|dispatch\|receive\|cancel` | `PurchaseDistribution.PlanAsync` llama a los handlers de Traslados, usa `PurchaseDistributionStore` y `PurchaseTransferReservation.Create` sobre el lote adquirido. `TransferTransaction` y `TransferStockFlow` despachan, liberan o crean el lote destino con procedencia de compra/apertura. Cambios físicos con movimientos, reservas sin movimiento físico. |
| POS, devolución y caja | `GlobalPos` lee stock agregado. `PosPage` → POST `S/checkout` o borrador, líneas y confirmación en `S/sales`. POST `S/sales/{id}/void`, GET ticket, `S/cash-sessions` y `T/cash-transfers` | `DirectCheckoutHandler` / `ConfirmSaleHandler` → `SaleConfirmationPosting`, `SaleStockAllocation`, `SaleCheckoutTransaction`. FEFO, lotes, caja, pagos y auditoría. `VoidSaleHandler` / `SaleVoidTransaction` revierten por movimiento original. Caja y sencillo comparten sucursal y actor, con estados y conciliación propios. |
| Offline y auditoría | `OfflinePage`, cola de POS, `AuditPage` → POST `T/sync/batches`, conflictos y catálogo por dispositivo. GET `T/audit` | `ProcessOfflineSyncBatchHandler` / `OfflineSaleProcessor` reutilizan `SaleConfirmationPosting`. `SyncStores` conserva idempotencia de evento y conflictos. Snapshot/delta leen buckets por lote/fecha. `GetAuditHistoryHandler` / `AuditHistoryReader` son lectura autorizada. Cada escritor registra su evento en la transacción del efecto. |

**Guardas verificadas en fuente.** `TenantOperationAuthorizer` conserva compra e inventario para Owner y Farmacéutico bajo sede, licencia y turno, apertura y administración para Owner, y búsqueda también para Cajero. `RecoverableOperations` conserva tipo, actor/membresía, tenant/sede, hash e intención con relectura autorizada. `20261216000103_AddOperationalBranchLifecycle` guarda inserciones por sede. `20261217013959_AddPurchaseCommercialTermsAndPayments` conserva identidad documental, FORCE RLS y trigger de saldo. `20261217020051_TrackComparablePurchaseCosts` añade la evidencia del neto. `20261217020752_ReservePurchaseDistribution` impone `0 ≤ reservado ≤ físico`, concilia mediante triggers diferidos y actualiza la proyección offline. Los lotes y el historial UBL tienen vínculos y restricciones propios. Las pruebas B04 son evidencia previa en [VALIDATION](VALIDATION.md#b04--recuperación-c0c6).
## R1 · Decisiones por componente

| Decisión | Archivos, símbolos, uso e impacto |
|---|---|
| **RECONSTRUIR** Abastecimiento | Crear `features/supply/SupplyPage.tsx` y su entrada en `app/router/routes.tsx`. Sustituye el wrapper de `features/purchasing/PurchasesPage.tsx`. Una grilla y una acción final, incluida apertura. Conservar compra para los dos perfiles autorizados y recuperación al cambiar URL. |
| **REFACTORIZAR** Catálogo e Inventario | `ProductsPage.tsx`, `ProductDetailPanel.tsx`, `CategoriesPage.tsx`, `InventoryPage.tsx`, `GlobalInventory.tsx`, `InventoryMovements.tsx` y `features/inventory/api.ts`. Extraer las lecturas acotadas de lotes y kardex para la ficha. Conservar ajustes, mínimos, vencimientos y operación en Inventario. Reemplazar Añadir stock por enlace oficial y retirar `CatalogIntake.tsx` e `InventoryOpeningPanel.tsx` cuando sus intenciones y operaciones queden cubiertas. |
| **FUSIONAR** captura y revisión de filas | `PurchaseLineGrid.tsx`, `ReceiptEditor.tsx`, `receipt.ts`, `PurchaseTermsFields.tsx`, `PurchaseWorkbookActions.tsx`, `InventoryOpeningPanel.tsx`. Integrar validación de presentación, cantidad, costo y trazabilidad. El origen determina el contrato documental. Conservar edición legacy para borradores autorizados durante transición. |
| **REUTILIZAR** producto contextual, proveedor y consultas | `ContextualProductDialog.tsx`, `ProductLookup.tsx`, `SuppliersPanel.tsx`, `useSuppliers.ts`, `PurchaseHistory.tsx`, `PurchaseReview.tsx`, `SupplyReadViews.tsx`, `PurchasePaymentPanel.tsx`. `CreateSupplierHandler`, `PurchaseDirectoryQueries`, `PurchaseDirectoryReader`, `PurchaseCosts`, `PurchasePayments`. Unir selección, alta autorizada, contacto e historial en contexto. Retirar superficies sin uso demostrado cuando se acredite su reemplazo. |
| **REUTILIZAR** el núcleo de Purchasing | `DirectPurchaseHandler.cs`, `CreatePurchaseHandler.cs`, `ReplacePurchaseLinesHandler.cs`, `ConfirmPurchaseHandler.cs`, `PurchaseRevision.cs`, `PurchaseDocument.cs`, `PurchasingStore.cs` y configuraciones de compra, línea, proveedor y pago. Representan el documento, la historia, la revisión, la autoridad y el saldo. Mantener contratos por efecto y las tablas actuales. |
| **FUSIONAR** reglas de entrada en Inventario | `InventoryOpeningHandler.cs`, `InventoryOpeningStore.cs`, `InventoryOpening.cs`, `IPurchaseReceiptWriter.cs`, `PurchaseReceiptWriter.cs`, `InventoryLot.cs`, `StockMovement.cs`. Compartir validación de entrada y persistencia conjunta de lote/movimiento desde los casos existentes. Mantener fábricas por procedencia, documento y valuación. |
| **REFACTORIZAR** proyecciones de saldo | `InventoryDirectoryQueries.cs`, `InventoryDirectoryReader.cs`, `InventoryExpirationQueries.cs`, `OperationalInventoryQueries.cs`, `PosProductProjection.cs`, `ProductSearchStore.cs`, `SaleStockAllocation.cs`, `BranchCatalogPolicy.cs` y SQL de catálogo por dispositivo. Cotejar fecha, reserva y saldo. Las proyecciones con semántica distinta conservan nombre y contrato explícitos. |
| **CONSERVAR** escritores y guardas transaccionales | `PurchaseDistribution.cs`, `PurchaseDistributionStore.cs`, `TransferTransaction.cs`, `TransferStores.cs`, `TransferStockFlow.cs`, `SaleConfirmationPosting.cs`, `SaleCheckoutTransaction.cs`, `SaleVoidTransaction.cs`, `StockAdjustmentTransaction.cs`, `OfflineSaleProcessor.cs`, `SyncStores.cs`, `RecoverableOperations.cs`. Conservar invariantes, bloqueos, acuses y consumidores. Verificar el efecto cruzado de los nuevos contratos de entrada. |
| **ELIMINAR** UBL operativo al drenar | `SupplierUblReceipt.tsx`, `ublApi.ts`, `pedido=xml`, `?ubl`, `invoiceLine`. Mutaciones de `SupplierUblEndpoints.cs` y composición en `TenantEndpoints.cs`/DI. `ImportSupplierUblInvoiceHandler`, `ReviewSupplierUblImportHandler`, `ConvertSupplierUblImportToPurchaseDraftHandler`, `ISupplierUblInvoiceParser`, `SupplierUblInvoiceParser`, escrituras exclusivas de `SupplierUblImportStore`. Mantener lectura, vínculo y dedupe histórico. |
| **ELIMINAR** modos sustituidos al drenar | `pedido=manual`, `origenIngreso`, `sucursalIngreso`, `productoIngreso`, `intakePending`, `receiptPending`, `receiptRequest`, `supplierPending`. Resolver alias de `/compras`, `/productos?catalogo=stock` y `catalogo=movements`. Revisar enlaces en `PurchaseHistory.tsx`, `GlobalPurchases.tsx`, `WorkspaceShell.tsx`, `WorkspaceNavigation.tsx`. Retirar props `embedded`/ `continuous` de Compras cuando queden sin consumidores. Mantener flag de POS y offline. |
| **CONSERVAR** custodia e integraciones independientes | `MediPosDbContext.SupplierUbl.cs`, `SupplierUblConfigurations.cs`, `SupplierUblSql.cs`, modelos UBL que requieran EF y el archivo, `SupplierUblImportQueries.cs`, `SupplierUblQueryHandlers.cs`, y migración `20261012140111_AddSupplierUblImports`. Conservar DIGEMID, Excel de catálogo y Excel de mercadería. No se encontró adaptador PDF, consulta SUNAT ni Clave SOL conectado a la recepción inspeccionada. R5 comprobará rutas, DI y dependencias. SUNAT/CPE deshabilitado. |

## R2 · Arquitectura objetivo

```mermaid
flowchart LR
  Cat["Productos: identidad y precios"] -->|lectura| V["Proyecciones de stock, lotes y costos"]
  Cat -->|enlace con productId| S["Abastecimiento: una experiencia"]
  X["XLSX: vista previa"] -->|filas revisables| S
  S -->|contrato de catálogo| Cat
  S -->|adquisición| P["Purchasing: compra, proveedor y deuda"]
  S -->|apertura legítima| I["Inventario: lotes y movimientos"]
  P -->|entrada confirmada| I
  P -->|plan opcional de compra| T["Distribución: Traslados"]
  T -->|reserva, despacho y recepción| I
  Pos["POS y offline conciliado"] -->|venta o reversión| I
  Pos -->|sesión y pagos| Caja["Caja"]
  I --> V
  P --> V
  I --> H["Auditoría e historial"]
  P --> H
  T --> H
  Caja --> H
```

Las aristas representan navegación, contratos y lecturas. Se conservan las capas del monolito. La entrada contextual desde Productos es navegación. La consulta/alta contextual desde Abastecimiento usa el contrato de Catálogo. Abastecimiento coordina casos existentes en aplicación. Inventario decide elegibilidad y mutación de lotes. IDs de procedencia permiten lectura e historia. La infraestructura conserva transacciones, SQL y RLS.

| Autoridad | Agregado, contrato y estado |
|---|---|
| Productos | `BusinessProduct` y presentaciones versionadas. `Category` y `GlobalProduct` conservan sus ámbitos. Alta idempotente y precio explícito. La ficha muestra proyecciones y deriva a la ruta oficial. |
| Abastecimiento y Purchasing | Abastecimiento tiene su propia experiencia y coordina casos existentes. `Purchase`/líneas/snapshots, `Supplier` y pagos administrativos quedan en Purchasing. Borrador normal en cliente. Documento confirmado en servidor dentro de una operación. |
| Inventario | `InventoryLot`, `StockMovement`, `InventoryOpening` y mínimo por sede/producto. Apertura registra referencia, costo base y procedencia. Ajuste/merma aplica delta autorizado y motivo. Vencimiento altera elegibilidad. El descarte físico requiere movimiento propio. |
| Distribución | `Transfer`, líneas, asignaciones y reservas. Solicitado → aprobado → tránsito → recibido, o cancelado según transición autorizada. La reserva está ligada a lotes exactos. El origen conserva físico hasta despacho. El destino reconoce la cantidad recibida. Parcial y diferencia conservan su historia. |
| POS y Caja | `Sale`, `SalePayment`, ticket, `CashSession` y sencillo. Venta autorizada con FEFO, anulación por movimientos de la venta original. Pago administrativo de compra y arqueo son distintos. Devolución a proveedor queda fuera de alta/ajuste hasta contar con contrato autorizado. |
| Auditoría y offline | Los escritores registran el evento con el efecto. La auditoría solo consulta. Offline conserva evento, catálogo y conflicto recuperable y reutiliza la asignación de lotes autorizada en el servidor. |

### Flujo, estados y fronteras transaccionales

1. Abastecimiento presenta Ingresos, Proveedores, Costos y Pendientes. Nueva entrada fija sede activa y origen. La ficha abre el editor oficial con preselección. Vista global exige sede antes de confirmar. Apertura mantiene Owner y referencia operativa obligatoria.
2. Una grilla manual/XLSX por presentación y lote cuando aplica. Seleccionar producto, alta local o adopción DIGEMID devuelve automáticamente a la misma fila. Si el catálogo ya guardó el producto aparte, mostrar el resultado y su constancia. Usar Blue Studio, teclado, errores por fila y una acción principal. Mantener 200 filas, opciones según permisos y validación de producto, versión, factor, cantidad, lote y vencimiento en servidor.
3. Compra pide proveedor, documento manual, condición, fecha, vencimiento y total según origen y contrato. La identidad estructurada mantiene dedupe con UBL vinculado. Apertura registra existencia previa y costo base sin deuda de compra. Las sugerencias requieren dato comparable y decisión Owner. El proveedor muestra identificación, contacto, compras, costos comparables y obligaciones. RUC de referencia conserva validación local y procedencia.
4. Borrador local → validando/confirmando → confirmada, rechazada editable o incierta. La acción ejecuta un único POST del origen seleccionado. Reusar `S/purchase-receipts` y `S/inventory/openings`. En apertura v1 mantener recuperación actual. Cuando se requiera presentación y versión, evolucionar con contrato aditivo y resolver y convertir bajo los bloqueos de producto de la misma transacción. Las intenciones v1 se siguen leyendo por su tipo. Un 404 de la constancia no acredita que una escritura falló.
5. Compra mantiene documento, lotes/movimientos, auditoría, precio aceptado, reparto y constancia en la transacción existente. Apertura mantiene documento, líneas, lotes/movimientos, auditoría y constancia. Crear la reserva en origen junto a la compra o apertura. El despacho diferido, la recepción del destino, los pagos, la venta y el ajuste son transacciones propias. La procedencia del lote sigue vinculada al documento de ingreso.
6. Tras commit, revalidar historial, catálogo afectado, saldo global y por sede, lotes, movimientos, costos, pendientes y reparto con claves de tenant, sede y audiencia. El físico cuenta reservado y vencido. El vendible los excluye junto a stock fuera de ámbito. Tránsito aparte. Offline conserva cola, versión y conflicto y revalida por dispositivo y fecha de negocio.

```mermaid
sequenceDiagram
  participant UI as Abastecimiento
  participant A as API y autorización
  participant DB as Transacción PostgreSQL
  participant V as Consumidores
  opt Excel
    UI->>A: Vista previa XLSX acotada por sede
    A-->>UI: Filas y errores sin escritura comercial
  end
  UI->>A: Confirmar una vez con origen e intención
  alt Compra
    A->>DB: Compra, lotes, movimientos y plan autorizado
  else Apertura
    A->>DB: Apertura, lotes, movimientos y plan autorizado
  end
  DB-->>A: Commit con auditoría y constancia
  alt Respuesta recibida
    A-->>UI: Constancia y destino
  else Resultado incierto
    UI->>A: GET de la intención original
    A-->>UI: Constancia o conciliación pendiente
  end
  UI->>V: Revalidar vistas del ámbito
```

### Sustitución, custodia y riesgos

- **Alias y recuperaciones.** Sustituir primero accesos ordinarios. Preservar `purchase` y el destino de constancias en redirecciones por rol y sede. Si hay intención pendiente en URL o almacenamiento, abrir su conciliación antes de redirigir. Mantener detalle y reanudación por ID mientras haya clientes, borradores o intenciones admitidos. Mantener códigos en `RecoverableOperations.Policy` mientras existan recibos que leer. Comprobar HTML previo, Service Worker, recarga, historial y pérdida de respuesta.
- **UBL.** Inventariar importados, revisados y borradores convertidos mediante lecturas acotadas cuando se autorice R5. Los confirmados conservan compras, archivos y vínculos. Los documentos sin compra quedan disponibles como archivo autorizado. Un borrador convertido se recupera por ID y continúa sujeto a reglas del documento original si la política lo autoriza. Casos sin resolución se dejan por conciliar. Luego retirar mutaciones de carga, revisión y conversión. Mantener GET de historia, protecciones de edición, dedupe normalizado, FK y pruebas que los cubren. Conservar modelos, DI y restricciones de EF que sigan prestando lectura o custodia.
- **Proveedor.** El Farmacéutico puede dar de alta un proveedor en su sucursal y turno autorizados. La administración y las obligaciones permanecen bajo Owner. Si se habilitan edición de contacto o baja, definir auditoría, deduplicación y preservación de snapshots. Mantener el pago como asiento administrativo. La validación remota y las credenciales fiscales no participan en la recepción.
- **Stock y proyecciones.** Abastecimiento, despacho y cobro compiten sobre los mismos lotes. Acreditar orden de locks y reconciliación en dos conexiones. Preservar la exclusión de venta vencida existente. Los lotes retail con fecha participan en avisos y capital. El backend de contingencia distingue la cantidad física de la vendible con una proyección interna aditiva y conserva la lectura de buckets históricos. Comparar costos en unidad base y base tributaria equivalente.
- **Límites.** La instalación incremental está autorizada únicamente en DEV aislado. Se conserva historia, migraciones aplicadas y RLS. Conservar rollback de aplicación compatible con el esquema. La copia documental de B04 fuera de RFA puede pasar a referencia histórica en R6 tras verificar enlaces.

### Frontera HTTP y de persistencia para el corte

| Operación | Tratamiento verificable |
|---|---|
| Nueva entrada y recepción | Preservar POST `S/purchase-receipts` y POST `S/inventory/openings` de `PurchasingEndpoints.MapPurchasing` e `InventoryEndpoints.MapInventory`. GET `S/operations/{requestId}` y GET `T/catalog/operations/{requestId}` conservan custodia. `PurchaseRevision` protege lectura/continuación de borradores. |
| Borradores y archivo | Clasificar POST `S/purchases`, PUT `T/purchases/{purchaseId}/lines`, POST `T/purchases/{purchaseId}/confirm` por consumidor. Mantener GET `S/purchases/{purchaseId}` y `/search`. R5 verifica cada consumidor de `PurchaseRequest`, `PurchaseLinesRequest`, `PurchaseConfirmationRequest` y `PurchaseView`, incluida `FromSupplierInvoice`. |
| XLSX | `PurchaseWorkbookService.TemplateAsync/PreviewAsync` y `InventoryOpeningHandler.PreviewAsync` se adaptan al editor. Conservar `ProductImportPackageValidation`, límites y ClosedXML compartido. Archivos de catálogo conservan `ImportEndpoints`. Las filas de compra/apertura no entran al job de altas. |
| Retirada UBL | Inventario exacto bajo `S/supplier-ubl-imports`: POST raíz, PUT `/{importId}/review`, POST `/{importId}/purchase-draft` son mutaciones a retirar. GET raíz, `/{importId}` y `/{importId}/lines` conservan lectura mientras den acceso al archivo. Verificar `UblReviewRequest`, `UblVersionRequest`, `SupplierUblImportDetails`, `SupplierUblLinePage` y `SupplierUblEvidence`. Mantener tablas `supplier_ubl_imports`, `supplier_ubl_import_lines`, `supplier_ubl_purchase_line_links`, el hash del documento y la consulta de duplicidad. |
| Invariantes PostgreSQL | Inspeccionar `MediPosDbContext` y las configuraciones `InventoryLotConfiguration.cs`, `InventoryOpeningConfiguration.cs`, `StockMovementConfiguration.cs`, `PurchaseConfiguration.cs`, `PurchaseLineConfiguration.cs`, `PurchasePaymentConfiguration.cs`, `BusinessProductConfiguration.cs`. Conservar el histórico de migraciones de apertura `20261128213636` y las guardas de sucursal, pagos, costos y reservas identificadas en R0. Mantener inmovilidad de historial, datos de prueba existentes y autoridad del runtime. |

## R3–R6 · Paquete ejecutable autorizado

| Circuito | Cambio tras aprobación | Criterio verificable de salida |
|---|---|---|
| **R3 · Entrada única** | Crear feature independiente e integrar grilla, origen, autorización, navegación contextual, proveedor y Excel. Usar casos de compra/apertura existentes. Primera prueba compara compra y apertura del mismo producto/presentación y verifica procedencias distintas. | Playwright y PostgreSQL efímero con individual y múltiple, medicamento y retail, alta local/DIGEMID que vuelve a fila, apertura, proveedor nuevo/reutilizado, crédito y XLSX inválido. Cero stock al previsualizar. Confirmación atómica con una intención. Pérdida de respuesta y recarga sin otro POST. Negar versión obsoleta, tenant y sede ajenos. |
| **R4 · Inventario, ventas y distribución** | Reemplazar páginas embebidas por proyecciones acotadas. Alinear lecturas de saldo, reserva, vencimiento y costos donde corresponda. Mantener ajustes/mermas, anulación, caja y traslados en sus fronteras. | Conciliar físico, reservado, vendible y tránsito por lote. Correr carreras de recepción/reparto, venta/ajuste/traslado y cierre de caja/cobro con conexiones separadas. Probar cancelación, parcial, diferencia, FEFO, sede inactiva y reactivación, RUC incompatible, anulación y conflicto offline. Verificar actualización de consumidores tras confirmación y reconexión. |
| **R5 · Retirada segura** | Inventariar llamadas y pendientes históricos. Eliminar entradas ordinarias redundantes y mutaciones UBL exclusivas cuando exista paridad y custodia. Consolidar alias de frontend. Revisar el contrato antiguo de unidades con inventario de consumidores. | Verificar métodos y rutas antes/después, constancias anteriores y archivo UBL consultable. Cargas XML retiradas, dedupe cruzado con documento histórico vigente, borradores e intenciones conciliables. Confirmar que Excel, DIGEMID, checkout y contingencia siguen operativos y SUNAT/CPE permanece deshabilitado. |
| **R6 · Cierre técnico y aceptación** | Integrar evidencias, actualizar contratos canónicos afectados y preparar rollback y aceptación. Consolidar referencias históricas de B04 en los enlaces. | Build, tipos, lint, pruebas focales y Playwright móvil/tablet/escritorio, teclado y foco. PostgreSQL efímero con runtime restringido, dos boticas y los tres roles operativos. Verificar RLS, recuperaciones, paridad, snapshots, saldos y conservación de historia. Instalación autorizada en DEV tras comprobar recuperación. La aceptación comercial con cuenta real corresponde al operador. |

**Pruebas a reutilizar por impacto.** `CashPilotTests.B04.cs` para grilla, costos/pagos, Excel y reservas. `CashPilotTests.B03.cs` para compatibilidad. `InventoryOpeningTests.cs`, `InventoryOpeningWorkbookTests.cs`. `PurchaseWorkflowIntegrationTests.cs`, `RecoverableOperationPostgreSqlTests.cs`. `SupplierUblStructureIntegrationTests.cs` y `SupplierUblIntegrationTests.cs` para historia, custodia y dedupe. `TransferConcurrencyTests.cs`, `SaleCheckoutConcurrencyTests.cs`, `SaleCheckoutIsolationTests.cs`, `OfflineSalePostingTests.cs`. `PurchasesPage.test.tsx`, `receipt.test.ts`, `purchaseCosts.test.ts`, `InventoryPage.test.tsx`, `IntegratedPos.test.tsx`, `WorkspaceOutboxSync.test.tsx`. Las pruebas que escriben van a PostgreSQL efímero autorizado. Añadir solo regresiones faltantes.

**Estado.** R0–R2 aprobados. R3, R4 y R5 pasan la validación focal. R6 pasa la certificación técnica instalada en DEV. Consulte el [checkpoint](CHECKPOINT.md#ejecución-activa--b05) y la [evidencia](VALIDATION.md#b05--dominio-comercial). Producción NO-GO.

## Implementación verificada

- `SupplyPage` y `PurchaseLineGrid` concentran compra y apertura. `DirectPurchaseHandler` e `InventoryOpeningHandler` confirman cada documento y reutilizan el planificador `PurchaseDistribution`. `InventoryLot`, `StockMovement` y Transferencias conservan la autoridad sobre el stock y la procedencia.
- `ProductsPage` conserva las tres pestañas y usa proyecciones por producto. Inventario mantiene ajustes y consultas. Capital y exportación comparten la misma lectura de saldos y tránsito. La ruta `/compras` reenvía a Abastecimiento y mantiene el destino de las constancias.
- Salieron `PurchasesPage`, `GlobalPurchases`, `CatalogIntake`, `InventoryOpeningPanel`, `ReceiptEditor`, `PurchaseLookup`, `SupplierUblReceipt` y su transporte XML. Se retiraron las mutaciones UBL y el PUT `/units`. El archivo, la identidad documental, los borradores recuperables y el PUT `/unit-configuration` permanecen.

## Aceptación comercial en DEV

1. Como Owner, abre Productos en las dos boticas. Confirma las tres pestañas y que «Añadir stock» abra Abastecimiento con el producto seleccionado.
2. En una sucursal autorizada, registra una compra y una apertura manual o XLSX y consulta sus constancias. Comprueba existencias, lotes, movimientos, costo y deuda cuando corresponda.
3. Reserva una parte, despacha y recibe en la sede de destino. Comprueba vendible en origen, tránsito durante el traslado y procedencia al recibir.
4. En los roles operativos disponibles, comprueba POS, Caja, permisos de sede y alta contextual de proveedor. Contrasta que la segunda botica conserve un directorio y saldos propios.
