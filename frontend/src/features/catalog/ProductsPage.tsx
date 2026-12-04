import { EditLocalProduct } from './EditLocalProduct'
import { DataTable } from '../../shared/ui/DataTable'
import { useState } from 'react'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { PageControls } from '../../shared/ui/PageControls'
import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { Package, Pill, LayoutGrid, List, Plus } from 'lucide-react'
import { ApiErrorState, isUuid, useRuntime, useWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { scopedKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { Button } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { Notice } from '../../shared/ui/Notice'
import { PageHeader } from '../../shared/ui/PageHeader'
import { SmartSearch, TextField } from '../../shared/ui/TextField'
import { Drawer, Modal } from '../../shared/ui/Modal'
import '../../shared/styles/operations.css'
import { ActionMenu } from '../../shared/ui/ActionMenu'
import { DataSection } from '../../shared/ui/DataSection'
import { PageToolbar } from '../../shared/ui/PageToolbar'
import { Badge } from '../../shared/ui/Badge'
import { EmptyState } from '../../shared/ui/States'
import { GlobalReferenceTable } from './GlobalReferenceTable'
import { catalogApi } from './api'
import { useCategories } from './useCategories'
import type { CatalogProductFilters, GlobalProduct, ProductDetail } from './api'
import { useCatalogWrite } from './useCatalogWrite'
import { CreateProductForm } from './CreateProductForm'
import { MedicineView } from './ProductFields'
import { EditPrices, EditStatus, ProductDetailPanel, UnitEditor } from './ProductDetailPanel'
import type { ProductTask } from './ProductDetailPanel'
import './catalog.css'

const pageSize = 50

function directoryOffset(value: string | null, maximum = 10_000) {
  const offset = Number(value)
  return value && /^\d{1,6}$/.test(value) && offset <= maximum && offset % pageSize === 0 ? offset : 0
}

export function ProductsPage() {
  const w = useWorkspace()
  if (w.access.role !== 'owner') return <Panel role="alert"><h1>Productos requiere acceso de propietario</h1><p>El servidor conserva la autorización de cada operación.</p></Panel>
  return <CatalogWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}
function CatalogWorkspace() {
  const w = useWorkspace(); const { http } = useRuntime()
  const [createOpen, setCreateOpen] = useState(false); const [detailOpen, setDetailOpen] = useState(false)
  const [task, setTask] = useState<ProductTask | null>(null)
  const [taskOpen, setTaskOpen] = useState(false)
  const [dirty, setDirty] = useState(false); const [formEpoch, setFormEpoch] = useState(0)
  const [editSnapshot, setEditSnapshot] = useState<ProductDetail | null>(null); const [editEpoch, setEditEpoch] = useState(0)
  const [params, setParams] = useSearchParams()
  const mode = params.get('catalogo') === 'global' ? 'global' : 'products'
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
    status: status === 'active' || status === 'inactive' ? status : 'all',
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
  function setMode(next: 'products' | 'global') {
    if (next !== mode) updateDirectory({ catalogo: next === 'global' ? 'global' : null })
  }
  function applyFilters(value: CatalogProductFilters) {
    setDraft(undefined)
    updateDirectory({ q: value.text.trim(), categoria: value.categoryId, estado: value.status === 'all' ? null : value.status, catalogPage: null }, true)
  }
  const directorySearch = new URLSearchParams()
  for (const key of ['q', 'categoria', 'estado', 'catalogPage']) {
    const value = params.get(key)
    if (value) directorySearch.set(key, value)
  }
  const importLocation = { pathname: w.base + '/importacion', search: directorySearch.toString() }
  const [viewMode, setViewMode] = useState<'grid' | 'list'>('list')
  const [selected, setSelected] = useState(''); const [global, setGlobal] = useState<GlobalProduct | null>(null)
  const [reviewed, setReviewed] = useState(false)
  const [recoveryCode, setRecoveryCode] = useState('')
  const write = useCatalogWrite(id => { setSelected(id) }, verified => { setEditSnapshot(verified); setDirty(false); setEditEpoch(value => value + 1) })
  const key = (resource: string, ...values: unknown[]) => scopedKey(w, resource, w.session.userId, w.access.membershipId, ...values)
  const api = () => { if (!http) throw new ApiError(0, 'client.https_required'); return catalogApi(http) }
  const products = useQuery({ queryKey: key('catalog-products', offset, filters), queryFn: ({ signal }) => api().list(w, offset, pageSize, signal, filters), enabled: Boolean(http && mode === 'products'), retry: false, staleTime: 0 })
  const categories = useCategories()
  const globals = useQuery({ queryKey: key('catalog-global', globalOffset, globalSearch), queryFn: ({ signal }) => api().global(w, globalOffset, pageSize, signal, globalSearch), enabled: Boolean(http && mode === 'global'), retry: false, staleTime: 0 })
  const detail = useQuery({ queryKey: key('catalog-detail', selected), queryFn: ({ signal }) => api().detail(w, selected, signal), enabled: Boolean(http && selected && detailOpen), retry: false, staleTime: 0 })
  const categoryName = (id: string) => categories.data?.find(row => row.id === id)?.name ?? 'No disponible en las categorías consultables'
  const filtered = Boolean(filters.text || filters.categoryId || filters.status !== 'all')
  const draftFilterKey = JSON.stringify({ ...filterInput, text: filterInput.text.trim() })
  const searching = draftFilterKey !== filterKey
  const visibleProducts = searching ? undefined : products.data
  useDebouncedCommit(draftFilterKey, filterKey, () => applyFilters(filterInput), Boolean(http) && mode === 'products' && !write.pending)
  useDebouncedCommit(globalText.trim(), globalSearch, () => {
    setGlobalDraft(undefined)
    updateDirectory({ globalQ: globalText.trim(), globalPage: null }, true)
  }, Boolean(http) && mode === 'global' && !write.pending)
  function clearFilters() { applyFilters({ text: '', categoryId: '', status: 'all' }) }
  function openDetail(id: string) { setReviewed(false); setSelected(id); setDetailOpen(true) }
  function closeCreate() { setCreateOpen(false); setDirty(false); setGlobal(null); setFormEpoch(value => value + 1) }
  function openCreate(reference: GlobalProduct | null) { setTask(null); setTaskOpen(false); setGlobal(reference); setDirty(false); setFormEpoch(value => value + 1); setCreateOpen(true) }
  function edit(value: ProductTask) { setDetailOpen(false); setDirty(false); setEditSnapshot(detail.data ?? null); setEditEpoch(epoch => epoch + 1); setTask(value); setTaskOpen(true) }
  const taskDetail = editSnapshot ?? detail.data
  const recoverySurface = createOpen ? 'create' : taskOpen && task !== null ? 'task' : 'page'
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
    <PageHeader icon={Package} eyebrow="" title="Productos" />
    {!http && <Notice tone="warning">Esta pantalla requiere conexión HTTPS real con MediPOS.</Notice>}
    {write.error != null && <ApiErrorState error={write.error} title="No pudimos completar la operación de catálogo" />}
    {write.notice && <p role="status">{write.notice}</p>}
    {recoverySurface === 'page' && recovery}
    {write.pending && recoverySurface === 'page' && <Button data-recovery-focus variant="secondary" disabled={write.busy} onClick={() => { if (task) setTaskOpen(true); else setCreateOpen(true) }}>Revisar solicitud pendiente sin reenviar</Button>}
    {categories.isError && <ApiErrorState error={categories.error} title="No pudimos consultar las categorías" retry={() => void categories.refetch()} />}
    <Modal open={createOpen} wide title={global ? 'Añadir referencia a mi botica' : 'Nuevo producto'} description="Registra sus datos, revisa los precios y configura las presentaciones después de guardar." onClose={closeCreate} onRecoveryClose={() => setCreateOpen(false)} dirty={dirty} busy={write.busy} recovery={write.pending}>
      <div className="catalog-body">{write.error != null && <ApiErrorState error={write.error} />}{recoverySurface === 'create' && recovery}
        {categories.isPending ? <p>Consultando categorías…</p> : categories.data && !categories.isError && <CreateProductForm key={`${global?.id ?? 'local'}/${formEpoch}`} categories={categories.data} global={global} write={write} onDirty={setDirty} />}
        {categories.isError && <ApiErrorState error={categories.error} retry={() => void categories.refetch()} />}
        {write.notice && selected && <Button disabled={write.locked} onClick={() => { closeCreate(); edit('units') }}>Configurar presentaciones del producto guardado</Button>}
      </div>
    </Modal>
    <DataSection className="catalog-directory"
      tabs={<div className="data-view-heading catalog-view-heading">
        <nav aria-label="Catálogo" className="task-tabs">
          <Button variant="quiet" aria-pressed={mode === 'products'} onClick={() => setMode('products')}>Mis productos</Button>
          <Button variant="quiet" aria-pressed={mode === 'global'} onClick={() => setMode('global')}>Catálogo global</Button>
        </nav>
        {mode === 'products' && <div className="operation-actions">
          <div className="segmented-control" role="group" aria-label="Vista del catálogo">
            <Button variant="quiet" aria-label="Lista" aria-pressed={viewMode === 'list'} onClick={() => setViewMode('list')}><List size={18} aria-hidden="true" /></Button>
            <Button variant="quiet" aria-label="Tarjetas" aria-pressed={viewMode === 'grid'} onClick={() => setViewMode('grid')}><LayoutGrid size={18} aria-hidden="true" /></Button>
          </div>
          <Link className="button secondary catalog-import-direct" to={importLocation}>Importar Excel</Link>
          <div className="catalog-import-menu"><ActionMenu label="Más"><Link className="button quiet" to={importLocation}>Importar Excel</Link></ActionMenu></div>
          <Button disabled={write.locked} onClick={() => openCreate(null)}><Plus size={18} aria-hidden="true" />Nuevo producto</Button>
        </div>}
      </div>}
      toolbar={mode === 'global' ? <SmartSearch label="Buscar referencias globales" placeholder="Nombre, ingrediente, concentración o registro"
        maxLength={128} disabled={!http || write.pending} value={globalText}
        onChange={event => setGlobalDraft({ previous: globalSearch, value: event.target.value })}
        onClear={() => setGlobalDraft({ previous: globalSearch, value: '' })} /> : <PageToolbar>
        <form className="catalog-filters" aria-label="Filtros de mis productos" onSubmit={event => {
          event.preventDefault()
          if (draftFilterKey !== filterKey) applyFilters(filterInput)
        }}>
          <SmartSearch onClear={() => setFilterInput({ ...filterInput, text: '' })} label="Buscar en mis productos" placeholder="Nombre, código, marca o ingrediente" maxLength={128} value={filterInput.text} onChange={event => setFilterInput({ ...filterInput, text: event.target.value })} />
          <label>Categoría<select value={filterInput.categoryId} onChange={event => setFilterInput({ ...filterInput, categoryId: event.target.value })}><option value="">Todas</option>{!categories.isError && categories.data?.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</select></label>
          <label>Estado<select value={filterInput.status} onChange={event => setFilterInput({ ...filterInput, status: event.target.value as CatalogProductFilters['status'] })}><option value="all">Todos</option><option value="active">Activos</option><option value="inactive">Inactivos</option></select></label>
          {filtered && <Button variant="quiet" onClick={clearFilters}>Limpiar filtros</Button>}
        </form>
      </PageToolbar>}
      footer={mode === 'global'
        ? !globalEditing && <PageControls size={pageSize} offset={globalOffset} maxOffset={100_000} change={value => updateDirectory({ globalPage: value ? String(value) : null })} count={globals.isError ? undefined : globals.data?.length} busy={globals.isFetching} />
        : mode === 'products' && !searching && <PageControls size={pageSize} offset={offset} change={value => updateDirectory({ catalogPage: value ? String(value) : null })} count={products.isError ? undefined : products.data?.length} busy={products.isFetching} />}>
    {mode === 'global' && <>
      {(globalEditing || globals.isPending) && <p role="status">Consultando catálogo global…</p>}
      {!globalEditing && globals.isError && <ApiErrorState error={globals.error} title="No pudimos consultar el catálogo global" retry={() => void globals.refetch()} />}
      {!globalEditing && globals.data && !globals.isError && (globals.data.length
        ? <GlobalReferenceTable rows={globals.data} category={categoryName} action={item =>
          <Button variant="quiet" disabled={write.locked} onClick={() => openCreate(item)}>Añadir {item.name} a mi botica</Button>} />
        : globalSearch ? <EmptyState title="Sin coincidencias" description="Prueba con otro término." />
          : <p>No hay productos globales en esta página.</p>)}
    </>}
    {mode === 'products' && <>
      {(searching || products.isPending) && <p role="status">Consultando productos…</p>}
      {!searching && products.isError && <ApiErrorState error={products.error} title="No pudimos consultar los productos" retry={() => void products.refetch()} />}
      {visibleProducts && !products.isError && <>{!visibleProducts.length ? <EmptyState
        title={offset > 0 ? 'No hay productos en esta página' : filtered ? 'Sin coincidencias en mis productos' : 'Sin productos'}
        description={offset > 0 ? 'Vuelve a la página anterior.' : filtered ? 'Ajusta los filtros para buscar de nuevo.' : 'Crea un producto o añade una referencia del catálogo global.'}
        action={!filtered && offset === 0 && <Button variant="secondary" onClick={() => setMode('global')}>Explorar catálogo global</Button>} /> : viewMode === 'grid' ? <ul className="catalog-card-grid">{visibleProducts.map(item => <li key={item.id} className="catalog-product-card">
        <div className="catalog-card-heading"><span className="module-icon">{item.productType === 'medicine' ? <Pill size={26} aria-hidden="true" /> : <Package size={26} aria-hidden="true" />}</span><Badge tone={item.isActive ? 'success' : 'neutral'}>{item.isActive ? 'Activo' : 'Inactivo'}</Badge></div>
        <small>{categoryName(item.categoryId)}</small><h3>{item.name}</h3><p>{item.brandOrLaboratory}</p><p className="data-caption">Código {item.internalCode} · {item.productType === 'medicine' ? 'Medicamento' : 'Venta general'}</p>
        {item.medicine && <details className="catalog-composition"><summary>Composición documentada</summary><p>{item.medicine.components.map(row => row.ingredient + ' ' + row.strengthNormalized).join(' · ')}</p></details>}
        <div className="catalog-card-price"><small>Minorista · unidad base</small><strong>S/ {decimalLabel(item.retailPrice, 2)}</strong><small>Mayorista: {item.wholesalePrice ? `S/ ${decimalLabel(item.wholesalePrice, 2)}` : 'Sin configurar'}</small></div>
        <Button variant="secondary" disabled={write.busy || (write.pending && task !== null && selected !== item.id)} onClick={() => openDetail(item.id)}>Ver detalle y presentaciones</Button>
      </li>)}</ul> : <DataTable label="Lista de productos" density="compact" tableClassName="business-product-table"><thead><tr><th scope="col">Producto / código</th><th scope="col" className="catalog-extra">Categoría</th><th scope="col" className="catalog-extra">Marca / lab.</th><th scope="col" className="catalog-price" aria-label="Precio por unidad base">Precio base</th><th scope="col">Estado</th><th scope="col">Detalle</th></tr></thead><tbody>{visibleProducts.map(item => <tr key={item.id}>
        <td>{item.name}<small>{item.internalCode} · {item.productType === 'medicine' ? 'Medicamento' : 'Venta general'}</small>{item.barcode && <small>Barras: {item.barcode}</small>}</td><td className="catalog-extra">{categoryName(item.categoryId)}</td><td className="catalog-extra">{item.brandOrLaboratory}</td>
        <td className="catalog-price"><span>S/ {decimalLabel(item.retailPrice, 2)}</span>{item.wholesalePrice && <small>Mayorista S/ {decimalLabel(item.wholesalePrice, 2)}</small>}</td><td><Badge tone={item.isActive ? 'success' : 'neutral'}>{item.isActive ? 'Activo' : 'Inactivo'}</Badge></td>
        <td><Button variant="quiet" disabled={write.busy || (write.pending && task !== null && selected !== item.id)} aria-label={`Ver ${item.name}`} onClick={() => openDetail(item.id)}>Ver</Button></td>
      </tr>)}</tbody></DataTable>}</>}
    </>}
    </DataSection>
    <Drawer open={detailOpen} title="Detalle del producto" onClose={() => setDetailOpen(false)}>
      {detail.isPending && <p role="status">Consultando detalle…</p>}
      {detail.isError && <ApiErrorState error={detail.error} title="No pudimos consultar este producto" retry={() => void detail.refetch()} />}
      {detail.data && !detail.isError && <ProductDetailPanel key={detail.data.product.id} detail={detail.data} category={categoryName(detail.data.product.categoryId)} write={write} onEdit={edit} />}
    </Drawer>
    <Modal open={taskOpen && task !== null} wide={task === 'units'} title={task === 'metadata' ? 'Corregir datos locales' : task === 'prices' ? 'Editar precios' : task === 'units' ? 'Configurar presentaciones' : 'Cambiar estado del producto'} onClose={() => { setTaskOpen(false); setTask(null); setDirty(false) }} onRecoveryClose={() => setTaskOpen(false)} dirty={dirty} busy={write.busy} recovery={write.pending}>
      <div className="catalog-body">
        {write.error != null && <ApiErrorState error={write.error} />}{recoverySurface === 'task' && recovery}{write.notice && <p role="status">{write.notice}</p>}
        {taskDetail && <>
          {task === 'metadata' && <EditLocalProduct key={editEpoch} detail={taskDetail} categories={categories.data ?? []} write={write} onDirty={setDirty} />}
          {task === 'prices' && <EditPrices key={editEpoch} detail={taskDetail} write={write} onDirty={setDirty} />}
          {task === 'status' && <EditStatus key={editEpoch} detail={taskDetail} write={write} />}
          {task === 'units' && <UnitEditor key={editEpoch} detail={taskDetail} write={write} onDirty={setDirty} />}
        </>}
      </div>
    </Modal>
  </div>
}
