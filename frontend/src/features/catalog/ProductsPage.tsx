import { EditLocalProduct } from './EditLocalProduct'
import { useCallback, useContext, useEffect, useState } from 'react'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { PageControls } from '../../shared/ui/PageControls'
import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { Package, Pill, Pencil, Plus } from 'lucide-react'
import { ApiErrorState, errorMessage, isUuid, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { tenantKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { Button, IconButton } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { Notice } from '../../shared/ui/Notice'
import { PageHeader } from '../../shared/ui/PageHeader'
import { SmartSearch, TextField } from '../../shared/ui/TextField'
import { Drawer, Modal } from '../../shared/ui/Modal'
import '../../shared/styles/operations.css'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { SectionTabs } from '../../shared/ui/SectionTabs'
import { useToast } from '../../shared/ui/toastContext'
import { NavigationRegistry } from '../../shared/ui/NavigationProtection'
import { Badge } from '../../shared/ui/Badge'
import { EmptyState } from '../../shared/ui/States'
import { GlobalReferenceCards } from './GlobalReferenceTable'
import { catalogApi } from './api'
import { useCategories } from './useCategories'
import { useAvailability } from './useAvailability'
import type { CatalogProductFilters, GlobalProduct, ProductDetail } from './api'
import { useCatalogWrite } from './useCatalogWrite'
import { AdoptProductForm, CreateProductForm } from './CreateProductForm'
import { MedicineView } from './ProductFields'
import { EditPrices, EditStatus, ProductDetailPanel, UnitEditor } from './ProductDetailPanel'
import { CatalogIntake } from './CatalogIntake'
import type { IntakeOrigin } from './CatalogIntake'
import type { ProductTask } from './ProductDetailPanel'
import { ChooseOperationBranch } from '../branches/ChooseOperationBranch'
import { InventoryMovements } from '../inventory/InventoryMovements'
import { InventoryPage } from '../inventory/InventoryPage'
import { CategoriesPage } from './CategoriesPage'
import { PurchasesPage } from '../purchasing/PurchasesPage'
import { purchasingApi } from '../purchasing/api'
import { PurchaseCostHistory } from '../purchasing/SupplyReadViews'
import { SupplierUblReceipt } from '../purchasing/SupplierUblReceipt'
import './catalog.css'

const pageSize = 50
const sections = [{ id: 'retail', label: 'Venta general' }, { id: 'medicine', label: 'Medicamentos' },
  { id: 'categories', label: 'Categorías' }, { id: 'lots', label: 'Lotes y existencias' }] as const

function directoryOffset(value: string | null, maximum = 10_000) {
  const offset = Number(value)
  return value && /^\d{1,6}$/.test(value) && offset <= maximum && offset % pageSize === 0 ? offset : 0
}

export function ProductsPage() {
  const w = useTenantWorkspace()
  if (w.access.role !== 'owner') return <Panel role="alert"><h1>Productos requiere acceso de propietario</h1><p>El servidor conserva la autorización de cada operación.</p></Panel>
  return <CatalogWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}`} />
}
function CatalogWorkspace() {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const navigation = useContext(NavigationRegistry)
  const [createOpen, setCreateOpen] = useState(false); const [detailOpen, setDetailOpen] = useState(false)
  const [task, setTask] = useState<ProductTask | null>(null)
  const [taskOpen, setTaskOpen] = useState(false)
  const [history, setHistory] = useState(false)
  const [costHistoryOpen, setCostHistoryOpen] = useState(false)
  const [formEpoch, setFormEpoch] = useState(0)
  const [editSnapshot, setEditSnapshot] = useState<ProductDetail | null>(null); const [editEpoch, setEditEpoch] = useState(0)
  const [params, setParams] = useSearchParams()
  const rawIntake = params.get('productoIngreso')
  const intakeId = isUuid(rawIntake) ? rawIntake : ''
  const requestedOrigin = params.get('origenIngreso')
  const intakeOrigin = requestedOrigin === 'opening' || requestedOrigin === 'purchase' ? requestedOrigin : ''
  const toast = useToast()
  const legacyReference = params.get('catalogo') === 'global'
  const requestedSection = params.get('catalogo')
  const mode = requestedSection === 'medicine' || legacyReference ? 'medicine' : 'retail'
  const section = requestedSection === 'categories' || requestedSection === 'lots' ? requestedSection : mode
  const showProducts = section === 'retail' || section === 'medicine'
  const [digemid, setDigemid] = useState(legacyReference)
  const requestedOrder = params.get('pedido')
  const orderMode = mode === 'medicine' && (requestedOrder === 'manual' || requestedOrder === 'xml') ? requestedOrder : ''
  const receiptLocked = params.has('receiptPending') || params.has('supplierPending')
  const offset = directoryOffset(params.get('catalogPage'))
  const globalOffset = directoryOffset(params.get('globalPage'), 100_000)
  const globalSearch = (params.get('globalQ') ?? '').trim().slice(0, 128)
  const [globalDraft, setGlobalDraft] = useState<{ previous: string; value: string }>()
  const globalText = globalDraft?.previous === globalSearch ? globalDraft.value : globalSearch
  const globalEditing = globalText.trim() !== globalSearch
  const category = params.get('categoria')
  const status = params.get('estado')
  const filters: CatalogProductFilters = {
    text: (params.get('q') ?? '').trim().slice(0, 128),
    categoryId: isUuid(category) ? category : '',
    status: status === 'all' || status === 'inactive' ? status : 'active',
    type: mode,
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
  function setMode(next: typeof sections[number]['id']) {
    const protectedWrite = navigation && [...navigation.entries.values()].some(entry => entry.busy || entry.pending)
    if (next !== section && !receiptLocked && !write.locked && !protectedWrite) {
      updateDirectory({ catalogo: next, catalogPage: null })
    }
  }
  function applyFilters(value: CatalogProductFilters) {
    setDraft(undefined)
    updateDirectory({ q: value.text.trim(), categoria: value.categoryId, estado: value.status === 'active' ? null : value.status, catalogPage: null }, true)
  }
  const directorySearch = new URLSearchParams()
  for (const key of ['q', 'categoria', 'estado', 'catalogPage']) {
    const value = params.get(key)
    if (value) directorySearch.set(key, value)
  }
  const importLocation = { pathname: w.base + '/importacion', search: directorySearch.toString() }
  const [selected, setSelected] = useState(''); const [global, setGlobal] = useState<GlobalProduct | null>(null)
  const [reviewed, setReviewed] = useState(false)
  const [recoveryCode, setRecoveryCode] = useState('')
  const write = useCatalogWrite(id => { setSelected(id) }, verified => { setEditSnapshot(verified); setEditEpoch(value => value + 1) })
  useEffect(() => {
    if (write.error && !write.pending) toast('error', errorMessage(write.error) ?? 'No pudimos guardar el producto.')
  }, [toast, write.error, write.pending])
  useEffect(() => { if (write.notice) toast('success', write.notice) }, [toast, write.notice])
  const key = (resource: string, ...values: unknown[]) => tenantKey(w, resource, w.session.userId, w.access.membershipId, ...values)
  const api = () => { if (!http) throw new ApiError(0, 'client.https_required'); return catalogApi(http) }
  const products = useQuery({ queryKey: key('catalog-products', offset, filters), queryFn: ({ signal }) => api().list(w, offset, pageSize, signal, filters), enabled: Boolean(http && !orderMode), retry: false, staleTime: 30_000, gcTime: 180_000 })
  const categories = useCategories()
  const globals = useQuery({ queryKey: key('catalog-global', globalOffset, globalSearch), queryFn: ({ signal }) => api().global(w, globalOffset, pageSize, signal, globalSearch), enabled: Boolean(http && digemid && !global), retry: false, staleTime: 30_000, gcTime: 180_000 })
  const detail = useQuery({ queryKey: key('catalog-detail', selected), queryFn: ({ signal }) => api().ownerDetail(w, selected, signal), enabled: Boolean(http && selected && (detailOpen || taskOpen)), retry: false, staleTime: 30_000, gcTime: 180_000 })
  const intake = useQuery({ queryKey: key('catalog-detail', intakeId), queryFn: ({ signal }) => api().ownerDetail(w, intakeId, signal),
    enabled: Boolean(http && intakeId), retry: false, staleTime: 30_000, gcTime: 180_000 })
  const intakePending = params.has('intakePending')
  const markIntakePending = useCallback((pending: boolean) => {
    if (pending === intakePending) return
    setParams(current => {
      const next = new URLSearchParams(current)
      if (pending) next.set('intakePending', '1')
      else next.delete('intakePending')
      return next
    }, { replace: true })
  }, [intakePending, setParams])
  function changeIntake(origin: IntakeOrigin, branch: string) {
    updateDirectory({ origenIngreso: origin || null, sucursalIngreso: branch || null }, true)
  }
  function closeIntake() {
    updateDirectory({ productoIngreso: null, origenIngreso: null, sucursalIngreso: null, intakePending: null }, true)
  }
  function startIntake(id: string) {
    closeCreate(); setTaskOpen(false)
    updateDirectory({ productoIngreso: id }, true)
  }
  const categoryName = (id: string) => categories.data?.find(row => row.id === id)?.name ?? 'No disponible en las categorías consultables'
  const filtered = Boolean(filters.text || filters.categoryId || filters.status !== 'active')
  const draftFilterKey = JSON.stringify({ ...filterInput, text: filterInput.text.trim() })
  const searching = draftFilterKey !== filterKey
  const visibleProducts = searching ? undefined : products.data
  const balances = useAvailability({ ids: visibleProducts?.map(row => row.id) ?? [] }, false, !orderMode && !products.isError)
  const branchBalances = useAvailability({ ids: selected ? [selected] : [] }, true, detailOpen)
  const latestCost = useQuery({ queryKey: tenantKey(w, 'purchase-costs', w.session.userId, w.access.membershipId, '', selected),
    queryFn: ({ signal }) => purchasingApi(http!).costs(w, [selected], signal), enabled: Boolean(http && detailOpen && selected) })
  const stock = new Map(w.viewReady !== false && !balances.isError ? balances.data?.map(row => [row.businessProductId, row]) : [])
  function stockCell(id: string) {
    const row = stock.get(id)
    return row ? <><span>{decimalLabel(row.sellableStockBase)} vendible</span><small>{decimalLabel(row.physicalStockBase)} físico</small></>
      : <small>{balances.isFetching ? 'Consultando…' : 'Sin verificar'}</small>
  }
  useDebouncedCommit(draftFilterKey, filterKey, () => applyFilters(filterInput), Boolean(http) && !write.pending)
  useDebouncedCommit(globalText.trim(), globalSearch, () => {
    setGlobalDraft(undefined)
    updateDirectory({ globalQ: globalText.trim(), globalPage: null }, true)
  }, Boolean(http) && digemid && !write.pending)
  function clearFilters() { applyFilters({ text: '', categoryId: '', status: 'active', type: mode }) }
  function openDetail(id: string) { setReviewed(false); setSelected(id); setHistory(false); setCostHistoryOpen(false); setDetailOpen(true) }
  function closeCreate() {
    setCreateOpen(false); setDigemid(false); setGlobal(null); setFormEpoch(value => value + 1)
    if (legacyReference) updateDirectory({ catalogo: 'medicine' }, true)
  }
  function openCreate(reference: GlobalProduct | null) {
    write.clearFeedback()
    setTask(null); setTaskOpen(false); setGlobal(reference); setFormEpoch(value => value + 1); setCreateOpen(true)
    if (!reference) setDigemid(mode === 'medicine')
  }
  function edit(value: ProductTask) { setDetailOpen(false); setEditSnapshot(detail.data ?? null); setEditEpoch(epoch => epoch + 1); setTask(value); setTaskOpen(true) }
  const taskDetail = editSnapshot ?? detail.data
  const createVisible = createOpen || digemid
  const recoverySurface = createVisible ? 'create' : taskOpen && task !== null ? 'task' : 'page'
  const recovery = write.pending && <Panel><div className="catalog-body"><h2>Operación pendiente de conciliación</h2><p>No reenvíes la solicitud. Conserva el código original; una consulta sin cambios no demuestra que la escritura falló.</p>
    {!write.originalIdentified && <Notice tone="warning">Esta solicitud anterior no conservó su identificador original. Solicita a soporte que la verifique antes de continuar.</Notice>}
    <Button variant="secondary" disabled={write.busy} onClick={() => { setReviewed(false); void write.consult(selected || undefined) }}>Consultar producto de la operación</Button>
    {write.observed && <><p>Producto consultado: {write.observed.product.name} · Código {write.observed.product.internalCode}. Revisa sus atributos contra la solicitud original.</p>
      <p>{write.observed.product.brandOrLaboratory} · {categoryName(write.observed.product.categoryId)} · {write.observed.product.isActive ? 'Activo' : 'Inactivo'} · Barras: {write.observed.product.barcode ?? 'No indicado'}</p>
      <p>Minorista base: S/ {decimalLabel(write.observed.product.retailPrice, 2)} · Mayorista: {write.observed.product.wholesalePrice ? `S/ ${decimalLabel(write.observed.product.wholesalePrice, 2)}` : 'Sin configurar'}</p>
      <MedicineView value={write.observed.product.medicine} />
      <ul>{write.observed.units.map(unit => <li key={unit.id}>{unit.name} · factor {decimalLabel(unit.conversionToBase)} · {unit.isBaseUnit ? 'Base' : 'Presentación'} · {unit.isActive ? 'Activa' : 'Inactiva'}</li>)}</ul>
      <TextField label="Código interno de la solicitud original" value={recoveryCode} maxLength={64} onChange={event => { setRecoveryCode(event.target.value); setReviewed(false) }} />
      <label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué el código y los atributos; la operación quedó conciliada, sin otra solicitud en curso.</label>
      <Button variant="secondary" disabled={!reviewed || write.busy || !write.canAcknowledge || recoveryCode.trim() !== write.observed.product.internalCode} onClick={() => { write.acknowledge(recoveryCode); setReviewed(false); setRecoveryCode('') }}>Continuar tras conciliación verificada</Button></>}
  </div></Panel>
  return <div className="catalog-page">
    <PageHeader icon={Package} eyebrow="" title="Productos" action={showProducts && <div className="operation-actions">
      {!orderMode && <Link className="button secondary" to={importLocation}>Importar Excel</Link>}
      {!orderMode && mode === 'medicine' && <Button variant="secondary" disabled={write.locked} onClick={() => updateDirectory({ pedido: 'manual' })}>Registrar pedido</Button>}
      <Button disabled={write.locked || receiptLocked} onClick={() => openCreate(null)}><Plus size={18} aria-hidden="true" />{mode === 'medicine' ? 'Añadir medicamento' : 'Añadir producto'}</Button>
    </div>} />
    {!http && <Notice tone="warning">Esta pantalla requiere conexión HTTPS real con MediPOS.</Notice>}
    {recoverySurface === 'page' && recovery}
    {write.pending && recoverySurface === 'page' && <Button data-recovery-focus variant="secondary" disabled={write.busy} onClick={() => { if (task) setTaskOpen(true); else setCreateOpen(true) }}>Revisar solicitud pendiente sin reenviar</Button>}
    {categories.isError && <ApiErrorState error={categories.error} title="No pudimos consultar las categorías" retry={() => void categories.refetch()} />}
    <Modal open={createVisible} size="lg" icon={mode === 'medicine' ? Pill : Package} dockedActions title={mode === 'medicine' ? 'Añadir medicamento' : 'Añadir producto'} onClose={closeCreate} onRecoveryClose={() => { setCreateOpen(false); setDigemid(false) }} busy={write.busy} recovery={write.pending}>
      <div className="catalog-body">{write.pending && write.error != null && <p role="status" className="form-support">{errorMessage(write.error)}</p>}{recoverySurface === 'create' && recovery}
        {mode === 'medicine' && !write.pending && !write.notice && <div className="operation-actions">
          <Button size="sm" variant={digemid ? 'secondary' : 'quiet'} aria-pressed={digemid} onClick={() => { setCreateOpen(true); setDigemid(true); setGlobal(null) }}>Buscar en DIGEMID</Button>
          <Button size="sm" variant={!digemid && !global ? 'secondary' : 'quiet'} aria-pressed={!digemid && !global} onClick={() => { setCreateOpen(true); setDigemid(false); setGlobal(null) }}>Registrar manualmente</Button>
        </div>}
        {digemid && !global ? <DataSection toolbar={<SmartSearch label="Buscar en DIGEMID" placeholder="Nombre, ingrediente, concentración o registro"
          maxLength={128} disabled={!http || write.pending} value={globalText}
          onChange={event => setGlobalDraft({ previous: globalSearch, value: event.target.value })}
          onClear={() => setGlobalDraft({ previous: globalSearch, value: '' })} />}
          footer={!globalEditing && <PageControls size={pageSize} offset={globalOffset} maxOffset={100_000} change={value => updateDirectory({ globalPage: value ? String(value) : null })} count={globals.isError ? undefined : globals.data?.length} busy={globals.isFetching} />}>
          {(globalEditing || globals.isPending) && <p role="status">Consultando DIGEMID…</p>}
          {!globalEditing && globals.isError && <ApiErrorState error={globals.error} retry={() => void globals.refetch()} />}
          {!globalEditing && globals.data && !globals.isError && (globals.data.length
            ? <GlobalReferenceCards rows={globals.data} select={item =>
              <Button variant="secondary" size="sm" aria-label={`Usar ${item.name}`} disabled={write.locked} onClick={() => openCreate(item)}>Usar</Button>} />
            : <EmptyState title="Sin coincidencias" description="Prueba con otro término o registra el medicamento manualmente." />)}
        </DataSection> : categories.isPending ? <p>Consultando categorías…</p> : categories.data && !categories.isError && (global
          ? <AdoptProductForm key={`${global.id}/${formEpoch}`} product={global} category={categories.data.find(row => row.id === global.categoryId)?.name} write={write} />
          : <CreateProductForm key={formEpoch} type={mode} categories={categories.data.filter(row => row.isActive)} write={write} />)}
        {categories.isError && <ApiErrorState error={categories.error} retry={() => void categories.refetch()} />}
        {write.notice && write.observed && <Panel className="operation-body">
          <p role="status">Producto guardado · {write.observed.product.internalCode}</p>
          {write.observed.product.isActive && <><h3>Existencias iniciales</h3>
            <p className="form-support">Puedes registrarlas ahora o volver a este producto más tarde.</p></>}
          <div className="operation-actions">
            {selected && <Button variant="secondary" disabled={write.locked} onClick={() => { closeCreate(); edit('units') }}>Configurar presentaciones</Button>}
            {write.observed.product.isActive && write.observed.units.some(unit => unit.isBaseUnit && unit.isActive) &&
              <Button disabled={write.locked} onClick={() => startIntake(write.observed!.product.id)}>Añadir existencias</Button>}
          </div>
        </Panel>}
      </div>
    </Modal>
    <SectionTabs label="Tipos de productos" items={sections} value={section} change={setMode}>
    {section === 'categories' ? <CategoriesPage embedded /> : section === 'lots' ? <InventoryPage embedded initialView="lots" /> :
    orderMode ? <div className="operation-body catalog-purchase-flow">
      <div className="operation-actions"><Button variant="quiet" disabled={receiptLocked} onClick={() => updateDirectory({ pedido: null, purchase: null })}>Volver a medicamentos</Button>
        <Button variant={orderMode === 'manual' ? 'secondary' : 'quiet'} aria-pressed={orderMode === 'manual'} disabled={receiptLocked}
          onClick={() => updateDirectory({ pedido: 'manual', purchase: null })}>Lista manual</Button>
        <Button variant={orderMode === 'xml' ? 'secondary' : 'quiet'} aria-pressed={orderMode === 'xml'} disabled={receiptLocked}
          onClick={() => updateDirectory({ pedido: 'xml', purchase: null })}>Factura XML</Button>
      </div>
      {!w.branch ? <Panel className="operation-body"><ChooseOperationBranch path={`productos?catalogo=medicine&pedido=${orderMode}`} action="Continuar en sucursal" /></Panel>
        : orderMode === 'manual' ? <PurchasesPage embedded />
        : <SupplierUblReceipt openPurchase={id => updateDirectory({ pedido: 'manual', purchase: id })} addMedicine={() => openCreate(null)} />}
    </div> : <DataSection className="catalog-directory"
      toolbar={
        <form className="catalog-filters" aria-label="Filtros de mis productos" onSubmit={event => {
          event.preventDefault()
          if (draftFilterKey !== filterKey) applyFilters(filterInput)
        }}>
          <SmartSearch onClear={() => setFilterInput({ ...filterInput, text: '' })} label="Buscar en mis productos" placeholder="Nombre, código, marca o ingrediente" maxLength={128} value={filterInput.text} onChange={event => setFilterInput({ ...filterInput, text: event.target.value })} />
          <label>Categoría<select value={filterInput.categoryId} onChange={event => setFilterInput({ ...filterInput, categoryId: event.target.value })}><option value="">Todas</option>{!categories.isError && categories.data?.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></label>
          <label className="form-choice"><input type="checkbox" checked={filterInput.status !== 'active'} onChange={event => setFilterInput({ ...filterInput, status: event.target.checked ? 'all' : 'active' })} /> Mostrar inactivos</label>
          {(filters.categoryId || filters.status !== 'active') && <Button variant="quiet" onClick={clearFilters}>Restablecer filtros</Button>}
        </form>
      }
      footer={!searching && <PageControls size={pageSize} offset={offset} change={value => updateDirectory({ catalogPage: value ? String(value) : null })} count={products.isError ? undefined : products.data?.length} busy={products.isFetching} />}>
      {balances.isError && <ApiErrorState error={balances.error} title="No pudimos verificar las existencias de esta página" retry={() => void balances.refetch()} />}
      {(searching || products.isPending) && <p role="status">Consultando productos…</p>}
      {!searching && products.isError && <ApiErrorState error={products.error} title="No pudimos consultar los productos" retry={() => void products.refetch()} />}
      {visibleProducts && !products.isError && <>{!visibleProducts.length ? <EmptyState
        title={offset > 0 ? 'No hay productos en esta página' : filtered ? 'Sin coincidencias en mis productos' : 'Sin productos'}
        description={offset > 0 ? 'Vuelve a la página anterior.' : filtered ? 'Ajusta los filtros para buscar de nuevo.' : 'Añade un producto para comenzar.'} /> : <ul className="catalog-card-grid">{visibleProducts.map(item => <li key={item.id} className="catalog-product-card selectable-surface">
        <div className="catalog-card-heading"><span className="module-icon">{item.productType === 'medicine' ? <Pill size={21} aria-hidden="true" /> : <Package size={21} aria-hidden="true" />}</span><Badge tone={item.isActive ? 'success' : 'neutral'}>{item.isActive ? 'Activo' : 'Inactivo'}</Badge>
          <IconButton className="selectable-surface-control" label={`Editar ${item.name}`} disabled={write.locked}
            onClick={() => { setSelected(item.id); setEditSnapshot(null); setEditEpoch(epoch => epoch + 1); setTask(item.globalProductId ? 'prices' : 'metadata'); setTaskOpen(true) }}><Pencil size={17} aria-hidden="true" /></IconButton>
        </div>
        <small>{categoryName(item.categoryId)}</small><h3><button className="selectable-surface-action" type="button" aria-label={`Ver ${item.name}`}
          disabled={write.busy || (write.pending && task !== null && selected !== item.id)} onClick={() => openDetail(item.id)}>{item.name}</button></h3>
        {item.brandOrLaboratory && <p>{item.brandOrLaboratory}</p>}<p className="data-caption">{item.internalCode}</p>
        <div className="catalog-card-price"><strong>S/ {decimalLabel(item.retailPrice, 2)}</strong>{item.wholesalePrice && <small>Mayorista S/ {decimalLabel(item.wholesalePrice, 2)}</small>}</div>
        <div className="catalog-stock">{stockCell(item.id)}</div>
        {item.isActive && <Button className="selectable-surface-control" size="sm" variant="secondary" disabled={write.locked}
          aria-label={`Añadir stock de ${item.name}`} onClick={() => startIntake(item.id)}>Añadir stock</Button>}
      </li>)}</ul>}</>}
    </DataSection>}
    </SectionTabs>
    <Drawer open={detailOpen} title="Detalle del producto" onClose={() => setDetailOpen(false)}>
      {detail.isPending && <p role="status">Consultando detalle…</p>}
      {detail.isError && <ApiErrorState error={detail.error} title="No pudimos consultar este producto" retry={() => void detail.refetch()} />}
      {detail.data && !detail.isError && <ProductDetailPanel key={detail.data.product.id} detail={detail.data} category={categoryName(detail.data.product.categoryId)} write={write} onEdit={edit} />}
      {detailOpen && detail.data && !detail.isError && <div className="operation-body">
        <h3>Existencias por sucursal</h3>
        {branchBalances.isError ? <ApiErrorState error={branchBalances.error} /> : branchBalances.isPending ? <p role="status">Consultando existencias…</p>
          : branchBalances.data?.[0]?.branches.length ? <DataTable label="Existencias del producto por sucursal">
            <thead><tr><th scope="col">Sucursal</th><th scope="col">Físico (base)</th><th scope="col">Vendible (base)</th></tr></thead>
            <tbody>{branchBalances.data[0].branches.map(branch => <tr key={branch.branchId}><th scope="row">{branch.branchName}</th>
              <td>{decimalLabel(branch.physicalStockBase)}</td><td>{decimalLabel(branch.sellableStockBase)}</td></tr>)}</tbody>
          </DataTable> : <p>Sin existencias consultables.</p>}
        <h3>Último costo neto confirmado</h3>
        {latestCost.isError ? <ApiErrorState error={latestCost.error} /> : latestCost.isPending ? <p role="status">Consultando costo…</p>
          : latestCost.data?.[0] ? <p>S/ {decimalLabel(latestCost.data[0].unitCost, 2)} · {latestCost.data[0].unitName}
            {latestCost.data[0].supplierName && <> · {latestCost.data[0].supplierName}</>}
            {latestCost.data[0].commercialDate && <> · <DateText value={latestCost.data[0].commercialDate} dateOnly /></>}</p>
          : <p>Sin costo comparable registrado.</p>}
        {latestCost.data?.length ? <details onToggle={event => setCostHistoryOpen(event.currentTarget.open)}>
          <summary>Historial de costos</summary>
          {costHistoryOpen && <PurchaseCostHistory key={selected} productId={selected} />}
        </details> : null}
      </div>}
      {detailOpen && detail.data && !detail.isError && <div className="operation-body"><Button variant="quiet" aria-expanded={history} onClick={() => setHistory(!history)}>Historial de movimientos</Button>
        {history && <InventoryMovements key={detail.data.product.id} productId={detail.data.product.id} />}</div>}
    </Drawer>
    <Modal open={taskOpen && task !== null} dockedActions size={task === 'status' ? 'sm' : task === 'prices' ? 'md' : 'lg'} title={task === 'metadata' ? 'Corregir datos locales' : task === 'prices' ? 'Editar precios' : task === 'units' ? 'Configurar presentaciones' : 'Cambiar estado del producto'} onClose={() => { setTaskOpen(false); setTask(null) }} onRecoveryClose={() => setTaskOpen(false)} busy={write.busy} recovery={write.pending}>
      <div className="catalog-body">
        {write.pending && write.error != null && <p role="status" className="form-support">{errorMessage(write.error)}</p>}{recoverySurface === 'task' && recovery}
        {taskOpen && detail.isPending && !taskDetail && <p role="status">Consultando detalle…</p>}
        {taskOpen && detail.isError && !taskDetail && <ApiErrorState error={detail.error} retry={() => void detail.refetch()} />}
        {taskDetail && <>
          {task === 'metadata' && <EditLocalProduct key={editEpoch} detail={taskDetail} categories={categories.data?.filter(row => row.isActive || row.id === taskDetail.product.categoryId) ?? []} write={write} />}
          {task === 'prices' && <EditPrices key={editEpoch} detail={taskDetail} write={write} />}
          {task === 'status' && <EditStatus key={editEpoch} detail={taskDetail} write={write} />}
          {task === 'units' && <UnitEditor key={editEpoch} detail={taskDetail} write={write} />}
          {taskOpen && task === 'units' && write.notice && taskDetail.product.isActive && taskDetail.units.some(unit => unit.isActive) && !write.pending &&
            <Button variant="secondary" onClick={() => startIntake(taskDetail.product.id)}>Registrar existencias opcionales</Button>}
        </>}
      </div>
    </Modal>
    <Modal open={Boolean(intakeId)} title="Existencias opcionales" size="lg" dockedActions cancelLabel="Volver a Productos" onClose={closeIntake} recovery={intakePending}>
      {intake.isPending && intakeId && <p role="status">Consultando producto y presentaciones…</p>}
      {intake.isError && <ApiErrorState error={intake.error} retry={() => void intake.refetch()} />}
      {intakeId && intake.data && !intake.isError && <CatalogIntake key={intakeId} detail={intake.data} origin={intakeOrigin}
        branchId={params.get('sucursalIngreso') ?? ''} change={changeIntake} pending={intakePending} pendingChange={markIntakePending}
        complete={() => { closeIntake(); toast('success', 'Existencias registradas.') }} />}
    </Modal>
  </div>
}
