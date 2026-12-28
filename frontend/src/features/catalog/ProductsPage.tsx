import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { EditLocalProduct } from './EditLocalProduct'
import { useContext, useEffect, useState } from 'react'
import type { ReactNode } from 'react'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { PageControls } from '../../shared/ui/PageControls'
import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { Eye, LayoutGrid, List, Package, Pill, Pencil } from 'lucide-react'
import { ApiErrorState, errorMessage, isUuid, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { consolidatedKey, scopedKey, tenantKey } from '../../shared/api/contracts'
import { compare, decimalLabel, divide, isCommercialMoney, multiply, zero } from '../../shared/api/decimal'
import { expirationBand } from '../../shared/api/expiration'
import { Button, IconButton } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { Notice } from '../../shared/ui/Notice'
import { PageHeader } from '../../shared/ui/PageHeader'
import { SelectField, SmartSearch, TextField } from '../../shared/ui/TextField'
import { Drawer, Modal } from '../../shared/ui/Modal'
import '../../shared/styles/operations.css'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { useToast } from '../../shared/ui/toastContext'
import { NavigationRegistry } from '../../shared/ui/NavigationProtection'
import { Badge } from '../../shared/ui/Badge'
import { EmptyState } from '../../shared/ui/States'
import { catalogApi } from './api'
import { useCategories } from './useCategories'
import { useAvailability } from './useAvailability'
import type { BusinessProduct, CatalogProductFilters, ProductDetail } from './api'
import { useCatalogWrite } from './useCatalogWrite'
import { MedicineView } from './ProductFields'
import { EditPrices, EditStatus, UnitEditor } from './ProductDetailPanel'
import { displayUnitPrice } from './forms'
import { ReadOnlyFields } from '../../shared/ui/FormLayout'

type ProductTab = 'data' | 'prices' | 'stock' | 'costs'
import { AdjustmentForm, InventoryMovements, inventoryApi, useInventoryWrite } from '../inventory'
import type { LotStock } from '../inventory'
import { CategoriesPage } from './CategoriesPage'
import { ContextualProductDialog } from './ContextualProductDialog'
import { purchasingApi } from '../purchasing'
import { PurchaseCostHistory } from '../purchasing'
import './catalog.css'

const pageSize = 50
function directoryOffset(value: string | null) {
  const offset = Number(value)
  return value && /^\d{1,6}$/.test(value) && offset <= 10_000 && offset % pageSize === 0 ? offset : 0
}

export function ProductsPage() {
  const w = useTenantWorkspace()
  if (w.access.role === 'pharmacist' && w.branchId)
    return <OperationalProducts key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} branchId={w.branchId} />
  if (w.access.role !== 'owner') return <Panel role="alert"><h1>Productos requiere acceso de propietario</h1><p>El servidor conserva la autorización de cada operación.</p></Panel>
  return <CatalogWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}`} />
}

function ProductTable({ products, categoryName, stock, actions }: {
  products: BusinessProduct[]; categoryName: (id: string) => string
  stock: (id: string) => ReactNode; actions: (product: BusinessProduct) => ReactNode
}) {
  return <DataTable label="Catálogo de productos" tableClassName="business-product-table" density="compact">
    <thead><tr><th scope="col">Producto</th><th scope="col">Categoría</th><th scope="col" className="catalog-price">Precio</th>
      <th scope="col" className="catalog-price">Disponible</th><th scope="col">Acciones</th></tr></thead>
    <tbody>{products.map(item => <tr key={item.id}>
      <th scope="row">{item.name}{item.medicine && <small className="data-caption">{[item.medicine.normalizedStrength, item.medicine.dosageForm, item.brandOrLaboratory].filter(Boolean).join(' · ')}</small>}{!item.isActive && <small>Inactivo</small>}</th>
      <td>{categoryName(item.categoryId)}</td><td className="catalog-price">S/ {decimalLabel(item.retailPrice, 2)}</td>
      <td className="catalog-price">{stock(item.id)}</td><td>{actions(item)}</td>
    </tr>)}</tbody>
  </DataTable>
}

function OperationalProducts({ branchId }: { branchId: string }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const scope = { tenantId: w.tenantId, branchId }
  const key = (resource: string) => scopedKey(scope, resource, w.session.userId, w.access.membershipId)
  const [draft, setDraft] = useState('')
  const [search, setSearch] = useState('')
  const [category, setCategory] = useState('')
  const [offset, setOffset] = useState(0)
  const [selected, setSelected] = useState<BusinessProduct | null>(null)
  const [tab, setTab] = useState<Exclude<ProductTab, 'costs'>>('data')
  const [lotOffset, setLotOffset] = useState(0)
  const searching = draft.trim() !== search
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) }, Boolean(http))
  const categories = useQuery({ queryKey: key('operational-categories'), queryFn: async ({ signal }) => {
    const rows = []
    for (let offset = 0; offset <= 10_000; offset += 100) {
      const page = await catalogApi(http!).operationalCategories(scope, offset, 100, signal)
      rows.push(...page)
      if (page.length < 100) break
    }
    return rows
  }, enabled: Boolean(http), retry: false, staleTime: 60_000 })
  const products = useQuery({ queryKey: [...key('operational-products'), search, category, offset],
    queryFn: ({ signal }) => catalogApi(http!).operationalList(scope, search, category, offset, pageSize, signal),
    enabled: Boolean(http), retry: false, staleTime: 30_000 })
  const rows = !searching && !products.isError ? products.data : undefined
  const availability = useAvailability({ ids: rows?.map(row => row.id) ?? [], activeOnly: true })
  const detail = useQuery({ queryKey: [...key('operational-product'), selected?.id],
    queryFn: ({ signal }) => catalogApi(http!).posProduct(scope, selected!.id, signal),
    enabled: Boolean(http && selected && tab === 'prices'), retry: false, staleTime: 15_000 })
  const lots = useQuery({ queryKey: [...key('operational-product-lots'), selected?.id, lotOffset],
    queryFn: ({ signal }) => inventoryApi(http!).lots(scope, selected!.id, lotOffset, 20, signal),
    enabled: Boolean(http && selected && tab === 'stock'), retry: false })
  const pricedProduct = detail.data
  const units = pricedProduct?.units.filter(unit => unit.isActive) ?? []
  const categoryName = (id: string) => categories.data?.find(row => row.id === id)?.name ?? '—'
  function stock(id: string) {
    const item = !availability.isError && availability.data?.find(row => row.businessProductId === id)
    return item ? decimalLabel(item.sellableStockBase) : availability.isFetching ? 'Consultando…' : 'Sin verificar'
  }
  const selectedStock = !availability.isError && availability.data?.find(row => row.businessProductId === selected?.id)
  return <div className="catalog-page">
    <PageHeader icon={Package} title="Productos" action={<Link className="button secondary" to={w.base + '/inventario'}>Lotes y vencimientos</Link>} />
    {!http && <Notice tone="warning">Esta pantalla requiere conexión HTTPS real con MediPOS.</Notice>}
    <DataSection className="catalog-directory" toolbar={<div className="catalog-filters">
      <SmartSearch label="Buscar en mis productos" placeholder="Nombre o código" maxLength={128} value={draft}
        onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />
      <SelectField label="Categoría" value={category} onChange={event => { setCategory(event.target.value); setOffset(0) }}>
        <option value="">Todas</option>{categories.data?.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}
      </SelectField>
    </div>} footer={!searching && <PageControls size={pageSize} offset={offset} change={setOffset} count={rows?.length} busy={products.isFetching} />}>
      {categories.isError && <ApiErrorState error={categories.error} retry={() => void categories.refetch()} />}
      {products.isError && <ApiErrorState error={products.error} retry={() => void products.refetch()} />}
      {availability.isError && <ApiErrorState error={availability.error} title="No pudimos verificar las existencias" retry={() => void availability.refetch()} />}
      {http && (searching || products.isPending) && <p role="status">Consultando productos…</p>}
      {rows?.length ? <ProductTable products={rows} categoryName={categoryName} stock={stock} actions={item =>
        <IconButton label={`Ver ${item.name}`} onClick={() => { setSelected(item); setTab('data'); setLotOffset(0) }}><Eye size={17} aria-hidden="true" /></IconButton>}
      /> : rows && <EmptyState title="Sin productos en esta página" description="Ajusta los filtros o vuelve a la página anterior." />}
    </DataSection>
    {selected && <Drawer key={selected.id} open size="lg" dismissOnEscape title={selected.name} description={w.branch?.name} onClose={() => setSelected(null)}>
      <div className="catalog-product-editor catalog-product-reader operation-body">
        <nav className="task-tabs" aria-label="Secciones del producto">
          {([['data', 'Datos'], ['prices', selected.productType === 'medicine' ? 'Presentaciones y precios' : 'Precios'], ['stock', 'Existencias']] as const).map(([id, label]) =>
            <Button key={id} variant="quiet" aria-pressed={tab === id} onClick={() => setTab(id)}>{label}</Button>)}
        </nav>
        {tab === 'data' && <section className="catalog-editor-section operation-body" aria-label="Datos del producto">
          <ReadOnlyFields columns={2} entries={[
            ['Nombre', selected.name], ['Categoría', categoryName(selected.categoryId)],
            ['Marca o laboratorio', selected.brandOrLaboratory || 'No indicado'], ['Código de barras', selected.barcode ?? 'No indicado'],
            ['Estado', selected.isActive ? 'Activo' : 'Inactivo'],
          ]} />
          <MedicineView value={selected.medicine} />
        </section>}
        {tab === 'prices' && <>
          {detail.isPending && <p role="status">Consultando presentaciones…</p>}
          {detail.isError && <ApiErrorState error={detail.error} retry={() => void detail.refetch()} />}
          {detail.data === null && <p>El producto ya no está disponible en el catálogo activo.</p>}
          {detail.data && !units.length && <p>Sin presentaciones activas.</p>}
          {pricedProduct && units.length > 0 && <section aria-label="Presentaciones activas" className="operation-body">
            {units.map(unit => <section className="catalog-editor-section" key={unit.id}>
              <h3>{unit.name}</h3>
              <ReadOnlyFields columns={3} entries={[
                ['Unidades base', decimalLabel(unit.conversionToBase)],
                ['Minorista', displayUnitPrice('retail', unit, pricedProduct.retailPrice)],
                ['Mayorista', displayUnitPrice('wholesale', unit, pricedProduct.wholesalePrice)],
              ]} />
            </section>)}
          </section>}
        </>}
        {tab === 'stock' && <section className="catalog-editor-section operation-body" aria-label="Existencias de la sucursal">
          {availability.isError && <ApiErrorState error={availability.error} retry={() => void availability.refetch()} />}
          {selectedStock && <ReadOnlyFields columns={2} entries={[
            ['Existencia física', decimalLabel(selectedStock.physicalStockBase)],
            ['Existencia vendible', decimalLabel(selectedStock.sellableStockBase)],
          ]} />}
          {lots.isPending && <p role="status">Consultando lotes…</p>}
          {lots.isError && <ApiErrorState error={lots.error} retry={() => void lots.refetch()} />}
          {lots.data?.length ? <DataTable label="Lotes del producto en la sucursal" density="compact">
            <thead><tr><th scope="col">Lote</th><th scope="col">Vencimiento</th><th scope="col">Físico</th><th scope="col">Vendible</th></tr></thead>
            <tbody>{lots.data.map(lot => <tr key={lot.inventoryLotId}>
              <th scope="row">{lot.batchNumber ?? '—'}</th><td><DateText value={lot.expirationDate} dateOnly /></td>
              <td>{decimalLabel(lot.quantityAvailableBase)}</td><td>{lot.sellableQuantityBase === undefined ? '—' : decimalLabel(lot.sellableQuantityBase)}</td>
            </tr>)}</tbody>
          </DataTable> : lots.isSuccess && <p>No hay lotes en esta página.</p>}
          <PageControls offset={lotOffset} count={lots.data?.length} busy={lots.isFetching} change={setLotOffset} />
        </section>}
      </div>
    </Drawer>}
  </div>
}

function CatalogWorkspace() {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const navigation = useContext(NavigationRegistry)
  const [params, setParams] = useSearchParams()
  const inventoryProduct = params.get('inventoryProduct')
  const [detailOpen, setDetailOpen] = useState(() => isUuid(inventoryProduct))
  const [creating, setCreating] = useState(false)
  const [tab, setTab] = useState<ProductTab>(() => isUuid(inventoryProduct) ? 'stock' : 'data')
  const [basePriceEdit, setBasePriceEdit] = useState(false)
  const [historicalUnitsOpen, setHistoricalUnitsOpen] = useState(false)
  const [history, setHistory] = useState(false)
  const [costHistoryOpen, setCostHistoryOpen] = useState(false)
  const [generalLotsOpen, setGeneralLotsOpen] = useState(() => isUuid(inventoryProduct))
  const [editSnapshot, setEditSnapshot] = useState<ProductDetail | null>(null); const [savedSections, setSavedSections] = useState<Record<string, number>>({})
  const navigate = useNavigate()
  const toast = useToast()
  const categoriesOpen = params.get('catalogo') === 'categories'
  const offset = directoryOffset(params.get('catalogPage'))
  const viewKey = `medipos-products-view/${w.tenantId}/${w.access.membershipId}`
  const [view, setView] = useState<'table' | 'cards'>(() => {
    try { return localStorage.getItem(viewKey) === 'table' ? 'table' : 'cards' }
    catch { return 'cards' }
  })
  function changeView(next: typeof view) {
    setView(next)
    try { localStorage.setItem(viewKey, next) } catch { /* Keep the current view if storage is unavailable. */ }
  }
  const category = params.get('categoria')
  const status = params.get('estado')
  const filters: CatalogProductFilters = {
    text: (params.get('q') ?? '').trim().slice(0, 128),
    categoryId: isUuid(category) ? category : '',
    status: status === 'all' || status === 'inactive' ? status : 'active',
  }
  const filterKey = JSON.stringify(filters)
  const [draft, setDraft] = useState<{ base: string; filters: CatalogProductFilters }>()
  const filterInput = draft?.base === filterKey ? draft.filters : filters
  function setFilterInput(next: CatalogProductFilters) { setDraft({ base: filterKey, filters: next }) }

  function updateDirectory(changes: Record<string, string | null>, replace = false) {
    setParams(current => {
      const next = new URLSearchParams(current)
      for (const [name, value] of Object.entries(changes)) {
        if (value) next.set(name, value)
        else next.delete(name)
      }
      return next
    }, { replace: replace || Boolean(write.pending) })
  }
  function toggleCategories() {
    const protectedWrite = navigation && [...navigation.entries.values()].some(entry => entry.busy || entry.pending)
    if (!write.locked && !protectedWrite) updateDirectory({ catalogo: categoriesOpen ? null : 'categories' })
  }
  function applyFilters(value: CatalogProductFilters) {
    setDraft(undefined)
    updateDirectory({ q: value.text.trim(), categoria: value.categoryId, estado: value.status === 'active' ? null : value.status, catalogPage: null }, true)
  }
  const [selected, setSelected] = useState(() => isUuid(inventoryProduct) ? inventoryProduct : '')
  const [reviewed, setReviewed] = useState(false)
  const [recoveryCode, setRecoveryCode] = useState('')
  const [recoveryOpen, setRecoveryOpen] = useState(false)
  const write = useCatalogWrite(id => { setSelected(id) }, (verified, section) => {
    setEditSnapshot(verified)
    if (section) setSavedSections(current => ({ ...current, [section]: (current[section] ?? 0) + 1 }))
  })
  useEffect(() => {
    if (write.error && !write.pending) toast('error', errorMessage(write.error) ?? 'No pudimos guardar el producto.')
  }, [toast, write.error, write.pending])
  const key = (resource: string, ...values: unknown[]) => tenantKey(w, resource, w.session.userId, w.access.membershipId, ...values)
  const api = () => { if (!http) throw new ApiError(0, 'client.https_required'); return catalogApi(http) }
  const products = useQuery({ queryKey: key('catalog-products', offset, filters), queryFn: ({ signal }) => api().list(w, offset, pageSize, signal, filters), enabled: Boolean(http && !categoriesOpen), retry: false, staleTime: 30_000, gcTime: 180_000 })
  const categories = useCategories()
  const detail = useQuery({ queryKey: key('catalog-detail', selected), queryFn: ({ signal }) => api().ownerDetail(w, selected, signal), enabled: Boolean(http && selected && detailOpen), retry: false, staleTime: 30_000, gcTime: 180_000 })
  const observed = editSnapshot ?? detail.data
  const general = observed?.product.productType === 'retail'
  const verifiedRevision = editSnapshot?.revision
  const showStock = detailOpen && tab === 'stock'
  const showCosts = detailOpen && tab === 'costs'
  function startIntake(id?: string) {
    void navigate(w.base + '/abastecimiento?nueva=1&origen=opening' + (id ? '&producto=' + encodeURIComponent(id) : ''))
  }
  const categoryName = (id: string) => categories.data?.find(row => row.id === id)?.name ?? (categories.isPending ? '…' : '—')
  const filtered = Boolean(filters.text || filters.categoryId || filters.status !== 'active')
  const draftFilterKey = JSON.stringify({ ...filterInput, text: filterInput.text.trim() })
  const searching = draftFilterKey !== filterKey
  const visibleProducts = searching ? undefined : products.data
  const balances = useAvailability({ ids: visibleProducts?.map(row => row.id) ?? [] }, false, !categoriesOpen && !products.isError)
  const branchBalances = useAvailability({ ids: selected ? [selected] : [] }, true, showStock)
  const latestCost = useQuery({ queryKey: tenantKey(w, 'purchase-costs', w.session.userId, w.access.membershipId, '', selected),
    queryFn: ({ signal }) => purchasingApi(http!).costs(w, [selected], signal), enabled: Boolean(http && showCosts && selected) })
  const intakeCost = useQuery({ queryKey: tenantKey(w, 'stock-intake-cost', w.session.userId, w.access.membershipId, selected),
    queryFn: ({ signal }) => purchasingApi(http!).intakeCost(w, selected, signal), enabled: Boolean(http && showCosts && selected), retry: false })
  const costs = intakeCost.data?.cost
  const currentPrice = detail.data?.product.retailPrice
  const suggestedPrice = costs?.previousCostBase && currentPrice && compare(costs.previousCostBase, zero) > 0 &&
    compare(costs.lastCostBase, zero) > 0 && compare(currentPrice, zero) > 0
    ? divide(multiply(costs.lastCostBase, currentPrice), costs.previousCostBase, 2) : null
  const stock = new Map(w.viewReady !== false && !balances.isError ? balances.data?.map(row => [row.businessProductId, row]) : [])
  function stockCell(id: string) {
    const row = stock.get(id)
    return row ? <span>{decimalLabel(row.sellableStockBase)}</span>
      : <small>{balances.isFetching ? 'Consultando…' : 'Sin verificar'}</small>
  }
  useDebouncedCommit(draftFilterKey, filterKey, () => applyFilters(filterInput), Boolean(http) && !write.pending)
  function clearFilters() { applyFilters({ text: '', categoryId: '', status: 'active' }) }
  function editProduct(item: BusinessProduct) {
    setReviewed(false); setSelected(item.id); setHistory(false); setCostHistoryOpen(false); setGeneralLotsOpen(false)
    setEditSnapshot(null); setSavedSections({}); setTab('data'); setBasePriceEdit(false); setHistoricalUnitsOpen(false); setDetailOpen(true)
  }
  function actions(item: BusinessProduct) {
    return <div className="catalog-row-actions">
      <IconButton className="selectable-surface-control" label={`Editar ${item.name}`} disabled={write.locked}
        onClick={() => editProduct(item)}><Pencil size={17} aria-hidden="true" /></IconButton>
      {item.isActive && <Button className="catalog-intake-action" size="sm" variant="secondary" disabled={write.locked}
        aria-label={`Registrar existencias de ${item.name}`} onClick={() => startIntake(item.id)}>Registrar existencias</Button>}
    </div>
  }
  const openRecovery = () => { setReviewed(false); setRecoveryOpen(true); void write.consult(selected || undefined) }
  const recovery = write.pending && <div className="catalog-body"><p>Compara el producto con el cambio solicitado antes de realizar otra operación.</p>
    {write.error != null && <ApiErrorState error={write.error} />}
    {!write.originalIdentified && <Notice tone="warning">Esta solicitud anterior no conservó su identificador original. Solicita a soporte que la verifique antes de continuar.</Notice>}
    <Button variant="secondary" disabled={write.busy} onClick={openRecovery}>Comprobar resultado</Button>
    {write.observed && <><p>Producto consultado: {write.observed.product.name} · Código {write.observed.product.internalCode}. Revisa sus atributos contra la solicitud original.</p>
      <p>{write.observed.product.brandOrLaboratory} · {categoryName(write.observed.product.categoryId)} · {write.observed.product.isActive ? 'Activo' : 'Inactivo'} · Barras: {write.observed.product.barcode ?? 'No indicado'}</p>
      <p>Minorista base: S/ {decimalLabel(write.observed.product.retailPrice, 2)} · Mayorista: {write.observed.product.wholesalePrice ? `S/ ${decimalLabel(write.observed.product.wholesalePrice, 2)}` : 'Sin configurar'}</p>
      <MedicineView value={write.observed.product.medicine} />
      <ul>{write.observed.units.map(unit => <li key={unit.id}>{unit.name} · factor {decimalLabel(unit.conversionToBase)} · {unit.isBaseUnit ? 'Base' : 'Presentación'} · {unit.isActive ? 'Activa' : 'Inactiva'}</li>)}</ul>
      <TextField label="Código interno de la solicitud original" value={recoveryCode} maxLength={64} onChange={event => { setRecoveryCode(event.target.value); setReviewed(false) }} />
      <label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué el código y los atributos; la operación quedó conciliada, sin otra solicitud en curso.</label>
      <Button variant="secondary" disabled={!reviewed || write.busy || !write.canAcknowledge || recoveryCode.trim() !== write.observed.product.internalCode} onClick={() => { write.acknowledge(recoveryCode); setReviewed(false); setRecoveryCode(''); setRecoveryOpen(false) }}>Continuar</Button></>}
  </div>
  if (categoriesOpen) return <CategoriesPage onBack={toggleCategories} />
  return <div className="catalog-page">
    <PageHeader icon={Package} eyebrow="" title="Productos" action={
      <div className="operation-actions">
        {write.pending ? <Button data-recovery-focus disabled={write.busy} onClick={openRecovery}>Comprobar resultado</Button>
          : <Button disabled={!http || write.locked} onClick={() => setCreating(true)}>Nuevo producto</Button>}
        <Button variant="secondary" disabled={!http || write.locked} onClick={() => startIntake()}>Registrar existencias</Button>
        <Button variant="secondary" disabled={write.locked} onClick={toggleCategories}>Categorías</Button>
      </div>} />
    {creating && <ContextualProductDialog open source="guided" close={() => setCreating(false)}
      onSelectProduct={value => setSelected(value.product.id)} onRegisterStock={value => startIntake(value.product.id)} />}
    {!http && <Notice tone="warning">Esta pantalla requiere conexión HTTPS real con MediPOS.</Notice>}
    {categories.isError && <ApiErrorState error={categories.error} title="No pudimos consultar las categorías" retry={() => void categories.refetch()} />}
    <DataSection className="catalog-directory"
      toolbar={
        <form className="catalog-filters" aria-label="Filtros de mis productos" onSubmit={event => {
          event.preventDefault()
          if (draftFilterKey !== filterKey) applyFilters(filterInput)
        }}>
          <SmartSearch onClear={() => setFilterInput({ ...filterInput, text: '' })} label="Buscar en mis productos" placeholder="Nombre o código" maxLength={128} value={filterInput.text} onChange={event => setFilterInput({ ...filterInput, text: event.target.value })} />
          <SelectField className="catalog-filter-select" label="Categoría" value={filterInput.categoryId} onChange={event => setFilterInput({ ...filterInput, categoryId: event.target.value })}><option value="">Todas</option>{!categories.isError && categories.data?.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</SelectField>
          <SelectField className="catalog-filter-select" label="Estado" value={filterInput.status} onChange={event => setFilterInput({ ...filterInput, status: event.target.value as CatalogProductFilters['status'] })}>
            <option value="active">Activos</option><option value="inactive">Inactivos</option><option value="all">Todos</option>
          </SelectField>
          <Button variant="quiet" onClick={clearFilters}>Restablecer filtros</Button>
          <div className="catalog-view-toggle" role="group" aria-label="Vista de productos">
            <Button size="sm" variant={view === 'cards' ? 'secondary' : 'quiet'} aria-pressed={view === 'cards'}
              onClick={() => changeView('cards')}><LayoutGrid size={16} aria-hidden="true" />Tarjetas</Button>
            <Button size="sm" variant={view === 'table' ? 'secondary' : 'quiet'} aria-pressed={view === 'table'}
              onClick={() => changeView('table')}><List size={16} aria-hidden="true" />Tabla</Button>
          </div>
        </form>
      }
      footer={!searching && <PageControls size={pageSize} offset={offset} change={value => updateDirectory({ catalogPage: value ? String(value) : null })} count={products.isError ? undefined : products.data?.length} busy={products.isFetching} />}>
      {balances.isError && <ApiErrorState error={balances.error} title="No pudimos verificar las existencias de esta página" retry={() => void balances.refetch()} />}
      {(searching || products.isPending) && <p role="status">Consultando productos…</p>}
      {!searching && products.isError && <ApiErrorState error={products.error} title="No pudimos consultar los productos" retry={() => void products.refetch()} />}
      {visibleProducts && !products.isError && <>{!visibleProducts.length ? <EmptyState
        title={offset > 0 ? 'No hay productos en esta página' : filtered ? 'Sin coincidencias en mis productos' : 'Sin productos'}
        description={offset > 0 ? 'Vuelve a la página anterior.' : filtered ? 'Ajusta los filtros para buscar de nuevo.' : 'Crea tu primer producto para empezar el catálogo.'}
        action={!filtered && offset === 0 && <Button variant="secondary" disabled={!http || write.locked} onClick={() => setCreating(true)}>Nuevo producto</Button>} />
        : view === 'table' ? <ProductTable products={visibleProducts} categoryName={categoryName} stock={stockCell} actions={actions} />
        : <ul className="catalog-card-grid">{visibleProducts.map(item => <li key={item.id} className="catalog-product-card">
          <div className="catalog-card-heading">
            <span className="module-icon">{item.productType === 'medicine' ? <Pill size={19} aria-hidden="true" /> : <Package size={19} aria-hidden="true" />}</span>
            {!item.isActive && <Badge tone="neutral">Inactivo</Badge>}
          </div>
          <div><small>{categoryName(item.categoryId)}</small><h3>{item.name}</h3>{item.medicine && <small>{[item.medicine.normalizedStrength, item.medicine.dosageForm, item.brandOrLaboratory].filter(Boolean).join(' · ')}</small>}</div>
          <div className="catalog-card-price"><strong>S/ {decimalLabel(item.retailPrice, 2)}</strong>
            <div className="catalog-stock"><small>Disponible</small>{stockCell(item.id)}</div>
          </div>
          {actions(item)}
        </li>)}</ul>}</>}
    </DataSection>
    <Drawer open={detailOpen} title="Editar producto" size="lg" dockedActions compactFeedback
      description={observed && `${observed.product.name} · ${observed.product.productType === 'medicine' ? 'Medicamento' : 'Venta general'} · ${observed.product.isActive ? 'Activo' : 'Inactivo'}`}
      busy={write.busy} recovery={write.pending || params.has('inventoryPending')} onClose={() => setDetailOpen(false)}
      onRecoveryClose={write.pending ? () => setDetailOpen(false) : undefined}
      headingActions={write.pending && <Button disabled={write.busy} onClick={openRecovery}>Comprobar resultado</Button>}
      cancelLabel={tab === 'prices' || tab === 'data' ? 'Cancelar' : 'Cerrar'}>
      <div className="catalog-product-editor">
      {write.error != null && !write.pending && <ApiErrorState error={write.error} title="No pudimos guardar el producto" />}
      {detail.isPending && <p role="status">Consultando detalle…</p>}
      {detail.isError && <ApiErrorState error={detail.error} title="No pudimos consultar este producto" retry={() => void detail.refetch()} />}
      {(detailOpen || write.pending) && observed && <>
        <nav className="task-tabs" aria-label="Secciones del producto">
          {([['data', 'Datos'], ['prices', general ? 'Precios' : 'Presentaciones y precios'], ['stock', 'Existencias'], ['costs', 'Costos']] as const).map(([id, label]) =>
            <Button key={id} variant="quiet" aria-pressed={tab === id} disabled={write.locked || params.has('inventoryPending')} onClick={() => {
              if (!navigation || ![...navigation.entries.values()].some(entry => entry.busy || entry.pending)) setTab(id)
            }}>{label}</Button>)}
        </nav>
        <section className="catalog-editor-section" hidden={tab !== 'data'}>
          {observed.product.globalProductId ? <>
            <ReadOnlyFields columns={2} entries={[
              ['Nombre', observed.product.name], ['Categoría', categoryName(observed.product.categoryId)],
              ['Laboratorio', observed.product.brandOrLaboratory], ['Código de barras', observed.product.barcode ?? 'No indicado'], ['Origen', 'DIGEMID'],
            ]} />
            <MedicineView value={observed.product.medicine} />
            <EditStatus key={`${selected}/${observed.product.isActive}/${savedSections.status ?? 0}`}
              detail={observed} write={write} docked={tab === 'data'} />
          </> : <EditLocalProduct key={`${selected}/${savedSections.metadata ?? 0}/${savedSections.status ?? 0}`} detail={observed} categories={categories.data ?? []} write={write}
            verifiedRevision={verifiedRevision} docked={tab === 'data'} />}
        </section>
        <section className="catalog-editor-section" hidden={tab !== 'prices'}>
          {general ? <p className="data-caption">Unidad base: {observed.units.find(unit => unit.isBaseUnit)?.name ?? 'Sin configurar'}</p>
            : <Button variant="quiet" size="sm" disabled={write.locked} aria-expanded={basePriceEdit}
            onClick={() => setBasePriceEdit(!basePriceEdit)}>{basePriceEdit ? 'Ocultar precios base' : 'Editar precios base'}</Button>}
          <section hidden={!general && !basePriceEdit}>
            <EditPrices key={`${selected}/${savedSections.prices ?? 0}`} detail={observed} write={write} verifiedRevision={verifiedRevision}
              showAction={!general || !historicalUnitsOpen} docked={tab === 'prices' && (general || basePriceEdit)} />
          </section>
          {general && (observed.units.length > 1 || !observed.units.some(unit => unit.isBaseUnit)) &&
            <Button variant="quiet" size="sm" aria-expanded={historicalUnitsOpen} disabled={write.locked}
              onClick={() => setHistoricalUnitsOpen(!historicalUnitsOpen)}>Presentaciones registradas</Button>}
          <section hidden={general && !historicalUnitsOpen}>
            <UnitEditor key={`${selected}/${savedSections.units ?? 0}`} detail={observed} write={write}
              active={tab === 'prices' && (!general || historicalUnitsOpen)}
              docked={tab === 'prices' && (general ? historicalUnitsOpen : !basePriceEdit)} />
          </section>
          {!general && <p className="data-caption">Guarda los precios base y las presentaciones por separado.</p>}
        </section>
      </>}
      {showStock && detail.data && !detail.isError && <div className="operation-body catalog-editor-section">
        <h3>Existencias por sucursal</h3>
        {detail.data.units.find(unit => unit.isBaseUnit)?.name && <p className="data-caption">Unidad de conteo: {detail.data.units.find(unit => unit.isBaseUnit)?.name}</p>}
        {branchBalances.isError ? <ApiErrorState error={branchBalances.error} /> : branchBalances.isPending ? <p role="status">Consultando existencias…</p>
          : branchBalances.data?.[0]?.branches.length ? <DataTable label="Existencias del producto por sucursal">
            <thead><tr><th scope="col">Sucursal</th><th scope="col">Físico (base)</th><th scope="col">Vendible (base)</th></tr></thead>
            <tbody>{branchBalances.data[0].branches.map(branch => <tr key={branch.branchId}><th scope="row">{branch.branchName}</th>
              <td>{decimalLabel(branch.physicalStockBase)}</td><td>{decimalLabel(branch.sellableStockBase)}</td></tr>)}</tbody>
          </DataTable> : <p>Sin existencias consultables.</p>}
        <InfoAccordion heading="Lotes y movimientos" description="Detalle de existencias e historial de inventario." open={params.has('inventoryPending') || (general ? generalLotsOpen : undefined)} onToggle={event => { if (general) setGeneralLotsOpen(event.currentTarget.open) }}>
        {(!general || generalLotsOpen || params.has('inventoryPending')) && <ProductLots key={detail.data.product.id} productId={detail.data.product.id} productName={detail.data.product.name}
          branches={branchBalances.data?.[0]?.branches ?? []} />}
        <Button variant="quiet" aria-expanded={history} onClick={() => setHistory(!history)}>Historial de movimientos</Button>
        {history && <InventoryMovements key={selected} productId={selected} />}
        </InfoAccordion>
      </div>}
      {showCosts && detail.data && !detail.isError && <div className="operation-body catalog-editor-section">
        <h3>Costos de compra</h3>
        {intakeCost.isError ? <ApiErrorState error={intakeCost.error} retry={() => void intakeCost.refetch()} /> : intakeCost.data?.cost ? <dl className="data-summary">
          <div><dt>Último por unidad base</dt><dd>S/ {decimalLabel(intakeCost.data.cost.lastCostBase, 2)}</dd></div>
          <div><dt>Promedio por unidad base</dt><dd>S/ {decimalLabel(intakeCost.data.cost.averageCostBase, 2)}</dd></div>
        </dl> : intakeCost.isSuccess && <p>Sin costo registrado en los ingresos nuevos.</p>}
        {suggestedPrice && isCommercialMoney(suggestedPrice) && <div className="operation-actions">
          <p>Precio sugerido S/ {decimalLabel(suggestedPrice, 2)}</p>
          <Button variant="quiet" size="sm" disabled={write.locked} onClick={() => { setTab('prices'); setBasePriceEdit(true) }}>Revisar precio</Button>
        </div>}
        {latestCost.isError ? <ApiErrorState error={latestCost.error} /> : latestCost.isPending ? <p role="status">Consultando costo…</p>
          : latestCost.data?.[0] ? <p>Costo neto histórico S/ {decimalLabel(latestCost.data[0].unitCost, 2)} · {latestCost.data[0].unitName}
            {latestCost.data[0].supplierName && <> · {latestCost.data[0].supplierName}</>}
            {latestCost.data[0].commercialDate && <> · <DateText value={latestCost.data[0].commercialDate} dateOnly /></>}</p>
          : null}
        {Boolean(latestCost.data?.length) && <InfoAccordion heading="Historial de costos" description="Costos registrados en los ingresos previos." open={costHistoryOpen} onToggle={event => setCostHistoryOpen(event.currentTarget.open)}>
          {costHistoryOpen && <PurchaseCostHistory key={selected} productId={selected} />}
        </InfoAccordion>}
      </div>}
      </div>
    </Drawer>
    <Modal open={recoveryOpen && write.pending} title="Resultado del cambio de producto" size="sm"
      onClose={() => setRecoveryOpen(false)} busy={write.busy}>{recovery}</Modal>
  </div>
}

function ProductLots({ productId, productName, branches }: {
  productId: string; productName: string; branches: { branchId: string; branchName: string }[]
}) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [params] = useSearchParams()
  const today = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Lima', year: 'numeric', month: '2-digit', day: '2-digit' })
    .format(new Date(w.access.evaluatedAtUtc))
  const [selection, setSelection] = useState(() => params.get('inventoryBranch') ?? w.branchId ?? '')
  const [offset, setOffset] = useState(0)
  const [adjusting, setAdjusting] = useState<LotStock | null>(null)
  const branchId = branches.some(branch => branch.branchId === selection) ? selection : ''
  const scope = { tenantId: w.tenantId, branchId }
  const write = useInventoryWrite(branchId, productId)
  const audience = [w.session.userId, w.access.membershipId, productId, offset] as const
  const lots = useQuery({ queryKey: branchId ? scopedKey(scope, 'inventory-lots', ...audience) : consolidatedKey(w, 'inventory-lots', ...audience),
    queryFn: ({ signal }) => inventoryApi(http!).lots(scope, productId, offset, 20, signal), enabled: Boolean(http && branchId) })
  if (!branches.length) return null
  return <div className="operation-body">
    <h3>Lotes del producto</h3>
    <SelectField label="Sucursal para consultar lotes" value={branchId} disabled={write.pending || write.busy}
      onChange={event => { setSelection(event.target.value); setOffset(0) }}>
      <option value="">Selecciona una sucursal</option>
      {branches.map(branch => <option key={branch.branchId} value={branch.branchId}>{branch.branchName}</option>)}
    </SelectField>
    {branchId && <>
      {lots.isError && <ApiErrorState error={lots.error} />}
      {lots.isPending && <p role="status">Consultando lotes…</p>}
      {lots.data && (lots.data.length > 0 ? <DataTable label="Lotes del producto" density="compact">
        <thead><tr><th scope="col">Partida</th><th scope="col">Lote fabricante</th><th scope="col">Vencimiento</th><th scope="col">Físico</th>
          <th scope="col">Reservado</th><th scope="col">Vendible</th><th scope="col">Acción</th></tr></thead>
        <tbody>{lots.data.map(lot => {
          const band = expirationBand(lot.expirationDate ? (Date.parse(lot.expirationDate) - Date.parse(today)) / 86_400_000 : null)
          return <tr key={lot.inventoryLotId}><th scope="row">{lot.internalLotCode ?? '—'}</th>
          <td>{lot.batchNumber ?? '—'}</td><td><DateText value={lot.expirationDate} dateOnly />
            {band && <Badge tone={band.tone}>{band.label}</Badge>}</td><td>{decimalLabel(lot.quantityAvailableBase)}</td>
          <td>{lot.reservedQuantityBase === undefined ? '—' : decimalLabel(lot.reservedQuantityBase)}</td>
          <td>{lot.sellableQuantityBase === undefined ? '—' : decimalLabel(lot.sellableQuantityBase)}</td>
          <td><Button variant="quiet" size="sm" disabled={write.locked} onClick={() => setAdjusting(lot)}>Ajustar</Button></td></tr>
        })}</tbody>
      </DataTable> : <p>No hay lotes en esta página.</p>)}
      <PageControls offset={offset} count={lots.data?.length} busy={lots.isFetching} change={setOffset} />
    </>}
    {write.result && 'stockMovementId' in write.result && <p role="status">Ajuste registrado.</p>}
    {write.error != null && <ApiErrorState error={write.error} />}
    {write.pending && <Button variant="secondary" disabled={write.busy || !write.recoverable}
      onClick={() => void write.reconcile()}>Consultar constancia original del ajuste</Button>}
    <Modal open={Boolean(adjusting)} title="Ajustar stock" size="sm" dockedActions busy={write.busy} recovery={write.pending}
      onClose={() => setAdjusting(null)} onRecoveryClose={() => setAdjusting(null)}>
      {adjusting && <AdjustmentForm key={adjusting.inventoryLotId} lot={adjusting} write={write}
        productName={productName} branchName={branches.find(branch => branch.branchId === branchId)?.branchName}
        onSaved={() => setAdjusting(null)} />}
    </Modal>
  </div>
}
