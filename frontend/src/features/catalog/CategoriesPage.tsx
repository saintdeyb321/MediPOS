import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ArrowLeft, LayoutGrid, List, Pencil, Plus, Tags } from 'lucide-react'
import { ApiErrorState, errorMessage, useRuntime, useTenantWorkspace } from '../access'
import { PageHeader } from '../../shared/ui/PageHeader'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { EmptyState } from '../../shared/ui/States'
import { Panel } from '../../shared/ui/Panel'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { Modal } from '../../shared/ui/Modal'
import { PageControls } from '../../shared/ui/PageControls'
import { SelectField, SmartSearch, TextField } from '../../shared/ui/TextField'
import { FormSection } from '../../shared/ui/FormLayout'
import { ApiError } from '../../shared/api/http'
import { categoryDirectoryKey } from './useCategories'
import { catalogApi } from './api'
import type { CatalogStatus, Category } from './api'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { useToast } from '../../shared/ui/toastContext'
import './catalog.css'

export function CategoriesPage({ onBack }: { onBack?: () => void }) {
  const w = useTenantWorkspace()
  if (w.access.role !== 'owner') return <Panel role="alert">Categorías requiere acceso de propietario.</Panel>
  return <CategoryDirectory key={`${w.tenantId}/${w.access.membershipId}`} onBack={onBack} />
}

function CategoryDirectory({ onBack }: { onBack?: () => void }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const client = useQueryClient()
  const toast = useToast()
  const [status, setStatus] = useState<CatalogStatus>('active')
  const [draft, setDraft] = useState(''); const [search, setSearch] = useState(''); const [offset, setOffset] = useState(0)
  const viewKey = `medipos-categories-view/${w.tenantId}/${w.access.membershipId}`
  const [view, setView] = useState<'cards' | 'table'>(() => {
    try { return localStorage.getItem(viewKey) === 'table' ? 'table' : 'cards' }
    catch { return 'cards' }
  })
  function changeView(next: typeof view) {
    setView(next)
    try { localStorage.setItem(viewKey, next) } catch { /* Keep the current view if storage is unavailable. */ }
  }
  const [editor, setEditor] = useState<{ observed?: Category; name: string; active: boolean } | null>(null)
  const [error, setError] = useState<unknown>(); const [busy, setBusy] = useState(false); const [uncertain, setUncertain] = useState(false)
  useNavigationProtection({ busy, pending: uncertain })
  const key = categoryDirectoryKey(w)
  const api = http ? catalogApi(http) : null
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) }, Boolean(api))
  const categories = useQuery({ queryKey: [...key, search, offset, status],
    queryFn: ({ signal }) => api!.categories(w, offset, 20, signal, { search, status }), enabled: Boolean(api) })
  function edit(observed?: Category) { setError(undefined); setEditor({ observed, name: observed?.name ?? '', active: observed?.isActive ?? true }) }
  async function save() {
    if (!api || !editor?.name.trim() || busy || uncertain) return
    setBusy(true); setError(undefined)
    try {
      await api.saveCategory(w, editor.name.trim(), editor.active, editor.observed)
      setEditor(null)
      void refreshCategories()
      toast('success', 'Categoría guardada.')
    } catch (failure) {
      if (failure instanceof ApiError && failure.outcomeUnknown) { setError(failure); setUncertain(true) }
      else toast('error', errorMessage(failure) ?? 'No pudimos guardar la categoría.')
    } finally { setBusy(false) }
  }
  async function refreshCategories() {
    await Promise.all([
      client.invalidateQueries({ queryKey: key }),
      client.invalidateQueries({ predicate: query => query.queryKey[0] === 'tenant' && query.queryKey[1] === w.tenantId && query.queryKey[3] === 'pos-categories' }),
    ])
  }
  async function verify() {
    if (!api || !editor || busy) return
    setBusy(true)
    try {
      const rows = await api.categories(w, 0, 100, undefined, { search: editor.name.trim(), includeInactive: true })
      const found = rows.find(row => row.tenantId === w.tenantId && row.name === editor.name.trim() && row.isActive === editor.active &&
        (!editor.observed || row.id === editor.observed.id))
      if (found) { await refreshCategories(); setUncertain(false); setEditor(null); setError(undefined) }
    } catch (failure) { setError(failure) } finally { setBusy(false) }
  }
  const create = <Button disabled={!api || uncertain} onClick={() => edit()}><Plus size={17} aria-hidden="true" />Nueva categoría</Button>
  const backLabel = <><ArrowLeft size={17} aria-hidden="true" />Volver a productos</>
  const categoryLink = (category: Category) => <Link to={w.base + '/productos?categoria=' + category.id}>{category.name}</Link>
  const badge = (category: Category) => <Badge tone={category.isActive ? 'success' : 'neutral'}>{category.isActive ? 'Activa' : 'Inactiva'}</Badge>
  const editAction = (category: Category) => category.tenantId === w.tenantId &&
    <IconButton disabled={uncertain} onClick={() => edit(category)} label={`Editar ${category.name}`}><Pencil size={17} aria-hidden="true" /></IconButton>
  const searching = draft.trim() !== search
  return <section className="catalog-page">
    <PageHeader icon={Tags} eyebrow="" title="Categorías" action={<div className="operation-actions">
      {create}
      {onBack ? <Button variant="secondary" onClick={onBack}>{backLabel}</Button>
        : <Link className="button secondary" to={w.base + '/productos'}>{backLabel}</Link>}
    </div>} />
    <DataSection className="catalog-directory" toolbar={<div className="catalog-filters"><SmartSearch label="Buscar categorías" placeholder="Nombre de categoría" value={draft} maxLength={128}
      onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />
      <SelectField className="catalog-filter-select" label="Estado" value={status} onChange={event => { setStatus(event.target.value as CatalogStatus); setOffset(0) }}>
        <option value="active">Activas</option><option value="inactive">Inactivas</option><option value="all">Todas</option>
      </SelectField>
      <Button variant="quiet" onClick={() => { setDraft(''); setSearch(''); setStatus('active'); setOffset(0) }}>Restablecer</Button>
      <div className="catalog-view-toggle" role="group" aria-label="Vista de categorías">
        <Button size="sm" variant={view === 'cards' ? 'secondary' : 'quiet'} aria-pressed={view === 'cards'} onClick={() => changeView('cards')}><LayoutGrid size={16} aria-hidden="true" />Tarjetas</Button>
        <Button size="sm" variant={view === 'table' ? 'secondary' : 'quiet'} aria-pressed={view === 'table'} onClick={() => changeView('table')}><List size={16} aria-hidden="true" />Tabla</Button>
      </div></div>}
      footer={!searching && <PageControls offset={offset} count={categories.isError ? undefined : categories.data?.length} busy={categories.isFetching} change={setOffset} />}>
      {!http ? <p>Se requiere una conexión HTTPS con MediPOS.</p>
      : searching || categories.isPending ? <p role="status">Consultando categorías…</p>
      : categories.isError ? <ApiErrorState error={categories.error} retry={() => void categories.refetch()} />
      : categories.data.length === 0 ? <EmptyState title={offset ? 'No hay categorías en esta página' : search ? 'Sin coincidencias' : 'No hay categorías disponibles'}
        description={offset ? 'Vuelve a la página anterior.' : search ? 'Prueba otro nombre.' : 'Puedes registrar una categoría para tus productos locales.'} />
      : view === 'table' ? <DataTable label="Directorio de categorías" density="compact">
        <thead><tr><th scope="col">Categoría</th><th scope="col">Estado</th><th scope="col" className="table-number">Productos</th><th scope="col" className="table-action">Acciones</th></tr></thead>
        <tbody>{categories.data.map(category => <tr key={category.id}><th scope="row">{categoryLink(category)}</th>
          <td>{badge(category)}</td><td className="table-number">{category.productCount ?? '—'}</td>
          <td className="table-action">{editAction(category)}</td></tr>)}</tbody>
      </DataTable> : <ul className="catalog-card-grid">{categories.data.map(category => <li key={category.id} className="catalog-product-card category-card">
        <div className="catalog-card-heading"><span className="module-icon"><Tags size={19} aria-hidden="true" /></span>{badge(category)}</div>
        <h2>{categoryLink(category)}</h2>
        <div className="catalog-card-heading category-card-footer">
          <small>{category.productCount == null ? 'Cantidad no disponible' : `${category.productCount} ${category.productCount === 1 ? 'producto' : 'productos'}`}</small>
          {editAction(category)}
        </div>
      </li>)}</ul>}</DataSection>
    {editor && <Modal open title={editor.observed ? 'Editar categoría' : 'Nueva categoría'} icon={Tags} onClose={() => setEditor(null)} busy={busy} recovery={uncertain}
      cancelLabel="Cancelar" footer={uncertain ? <Button onClick={() => void verify()}>Consultar resultado</Button> :
        <Button type="submit" form="category-maintenance" disabled={!editor.name.trim()}>Guardar categoría</Button>}>
      <form id="category-maintenance" onSubmit={event => { event.preventDefault(); void save() }}>
        <FormSection title="Datos de la categoría">
          <TextField label="Nombre" required maxLength={128} value={editor.name} disabled={busy || uncertain}
            onChange={event => setEditor({ ...editor, name: event.target.value })} />
          {editor.observed && <SelectField label="Estado" value={editor.active ? 'active' : 'inactive'} disabled={busy || uncertain}
            onChange={event => setEditor({ ...editor, active: event.target.value === 'active' })}>
            <option value="active">Activa</option><option value="inactive">Inactiva</option>
          </SelectField>}
        </FormSection>
        {error != null && <ApiErrorState error={error} />}
      </form>
    </Modal>}
  </section>
}
