import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { Pencil, Plus, Tags } from 'lucide-react'
import { ApiErrorState, errorMessage, useRuntime, useTenantWorkspace } from '../access'
import { PageHeader } from '../../shared/ui/PageHeader'
import { DataSection } from '../../shared/ui/DataSection'
import { EmptyState } from '../../shared/ui/States'
import { Panel } from '../../shared/ui/Panel'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { Modal } from '../../shared/ui/Modal'
import { PageControls } from '../../shared/ui/PageControls'
import { SmartSearch, TextField } from '../../shared/ui/TextField'
import { FormSection } from '../../shared/ui/FormLayout'
import { ApiError } from '../../shared/api/http'
import { categoryDirectoryKey } from './useCategories'
import { catalogApi } from './api'
import type { Category } from './api'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { useToast } from '../../shared/ui/toastContext'
import './catalog.css'

export function CategoriesPage({ embedded = false }: { embedded?: boolean }) {
  const w = useTenantWorkspace()
  if (w.access.role !== 'owner') return <Panel role="alert">Categorías requiere acceso de propietario.</Panel>
  return <CategoryDirectory embedded={embedded} />
}

function CategoryDirectory({ embedded }: { embedded: boolean }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const client = useQueryClient()
  const toast = useToast()
  const [includeInactive, setIncludeInactive] = useState(false)
  const [draft, setDraft] = useState(''); const [search, setSearch] = useState(''); const [offset, setOffset] = useState(0)
  const [editor, setEditor] = useState<{ observed?: Category; name: string; active: boolean } | null>(null)
  const [error, setError] = useState<unknown>(); const [busy, setBusy] = useState(false); const [uncertain, setUncertain] = useState(false)
  useNavigationProtection({ busy, pending: uncertain })
  const key = categoryDirectoryKey(w)
  const api = http ? catalogApi(http) : null
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) }, Boolean(api))
  const categories = useQuery({ queryKey: [...key, search, offset, includeInactive],
    queryFn: ({ signal }) => api!.categories(w, offset, 20, signal, { search, includeInactive }), enabled: Boolean(api) })
  function edit(observed?: Category) { setError(undefined); setEditor({ observed, name: observed?.name ?? '', active: observed?.isActive ?? true }) }
  async function save() {
    if (!api || !editor?.name.trim() || busy || uncertain) return
    setBusy(true); setError(undefined)
    try {
      await api.saveCategory(w, editor.name.trim(), editor.active, editor.observed)
      await refreshCategories(); setEditor(null)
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
  return <section className="catalog-page">{embedded ? <div className="operation-actions">{create}</div>
    : <PageHeader icon={Tags} eyebrow="" title="Categorías" action={create} />}
    <DataSection toolbar={<div className="directory-filters"><SmartSearch label="Buscar categorías" placeholder="Nombre de categoría" value={draft} maxLength={128}
      onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />
      <label className="form-choice"><input type="checkbox" checked={includeInactive} onChange={event => { setIncludeInactive(event.target.checked); setOffset(0) }} /> Mostrar inactivas</label></div>}
      footer={<PageControls offset={offset} count={categories.data?.length} busy={categories.isFetching} change={setOffset} />}>
      {!http ? <p>Se requiere una conexión HTTPS con MediPOS.</p>
      : categories.isError ? <ApiErrorState error={categories.error} retry={() => void categories.refetch()} />
      : categories.isPending ? <p role="status">Consultando categorías…</p>
      : categories.data.length === 0 ? <EmptyState title={search ? 'Sin coincidencias' : 'No hay categorías disponibles'}
        description={search ? 'Prueba otro nombre.' : 'Puedes registrar una categoría para tus productos locales.'} />
      : <ul className="catalog-card-grid">{categories.data.map(category => <li key={category.id}><Panel className="catalog-card selectable-surface">
        <Tags size={20} aria-hidden="true" />
        <h2><Link className="selectable-surface-action" to={w.base + '/productos?categoria=' + category.id}>{category.name}</Link></h2>
        <Badge tone={category.isActive ? 'success' : 'neutral'}>{category.isActive ? 'Activa' : 'Inactiva'}</Badge>
        {category.productCount != null && <p>{category.productCount} {category.productCount === 1 ? 'producto' : 'productos'}</p>}
        {category.tenantId === w.tenantId && <IconButton className="selectable-surface-control" onClick={() => edit(category)}
          label={`Editar ${category.name}`}><Pencil size={17} aria-hidden="true" /></IconButton>}
      </Panel></li>)}</ul>}</DataSection>
    {editor && <Modal open title={editor.observed ? 'Editar categoría' : 'Nueva categoría'} icon={Tags} onClose={() => setEditor(null)} busy={busy} recovery={uncertain}
      cancelLabel="Cancelar" footer={uncertain ? <Button onClick={() => void verify()}>Consultar resultado</Button> :
        <Button type="submit" form="category-maintenance" disabled={!editor.name.trim()}>Guardar categoría</Button>}>
      <form id="category-maintenance" onSubmit={event => { event.preventDefault(); void save() }}>
        <FormSection title="Datos de la categoría">
          <TextField label="Nombre" required maxLength={128} value={editor.name} disabled={busy || uncertain}
            onChange={event => setEditor({ ...editor, name: event.target.value })} />
          {editor.observed && <label><select aria-label="Estado" value={editor.active ? 'active' : 'inactive'} disabled={busy || uncertain}
            onChange={event => setEditor({ ...editor, active: event.target.value === 'active' })}>
            <option value="active">Activa</option><option value="inactive">Inactiva</option>
          </select></label>}
        </FormSection>
        {error != null && <ApiErrorState error={error} />}
      </form>
    </Modal>}
  </section>
}
