import { SmartSearch } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { useEffect, useId, useRef, useState } from 'react'
import { Truck } from 'lucide-react'
import { useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { ApiErrorState, isUuid, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { Panel } from '../../shared/ui/Panel'
import { isRuc } from '../../shared/ui/identityInput'
import { Button } from '../../shared/ui/Button'
import { PageControls } from '../../shared/ui/PageControls'
import { Modal } from '../../shared/ui/Modal'
import { FormFooter } from '../../shared/ui/FormLayout'
import { purchasingApi } from './api'
import type { Supplier } from './api'
import { useSuppliers } from './useSuppliers'
import { invalidateTenantResources } from '../../shared/api/workspaceFreshness'
import { SupplierFields } from './SupplierFields'
import { OwnerSupplierEditor } from './OwnerSupplierEditor'

export function SuppliersPanel({ selected, select, disabled, onBusyChange, receiptSupplierId, compact = false, wizard = false }: {
  selected: Supplier | null; select: (supplier: Supplier | null) => void; disabled: boolean
  onBusyChange: (busy: boolean) => void; receiptSupplierId?: string | null; compact?: boolean; wizard?: boolean
}) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime(); const [offset, setOffset] = useState(0)
  const client = useQueryClient()
  const [params, setParams] = useSearchParams(); const pending = params.has('supplierPending')
  const [name, setName] = useState(''); const [ruc, setRuc] = useState(''); const [contact, setContact] = useState('')
  const [busy, setBusy] = useState(false); const running = useRef(false); const [error, setError] = useState<unknown>(null)
  const mounted = useRef(true); const controller = useRef<AbortController | null>(null)
  const [created, setCreated] = useState<Supplier | null>(null); const [denied, setDenied] = useState(false)
  const [createOpen, setCreateOpen] = useState(false); const [directoryOpen, setDirectoryOpen] = useState(false)
  const [editing, setEditing] = useState<Supplier>()
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; controller.current?.abort() } }, [])
  const [draftSearch, setDraftSearch] = useState('')
  const [search, setSearch] = useState('')
  useDebouncedCommit(draftSearch.trim(), search, () => { setOffset(0); setSearch(draftSearch.trim()) })
  const rows = useSuppliers(offset, wizard || directoryOpen || pending, search)
  const contextual = w.access.role === 'pharmacist' && w.branchId !== null
  const canCreate = w.access.role === 'owner'
  function mark(value: boolean, requestId = '') { setParams(current => { const next = new URLSearchParams(current); if (value) next.set('supplierPending', requestId); else next.delete('supplierPending'); return next }, { replace: true }) }
  function acceptSupplier(supplier: Supplier) {
    setCreated(supplier); select(supplier); mark(false); setCreateOpen(false)
    setName(''); setRuc(''); setContact('')
    void invalidateTenantResources(client, w.tenantId, ['suppliers'])
  }
  async function create() {
    if (!http || running.current || pending || disabled || denied || !canCreate ||
      !name.trim() || name.trim().length > 256 || (ruc.trim() && !isRuc(ruc))) return
    running.current = true; setBusy(true); onBusyChange(true); setError(null); setCreated(null); const requestId = crypto.randomUUID(); mark(true, requestId); controller.current = new AbortController()
    try {
      const api = purchasingApi(http)
      const input = { name: name.trim(), ruc: ruc.trim() || null, contact: contact.trim() || null }
      const result = contextual
        ? await api.createContextualSupplier({ tenantId: w.tenantId, branchId: w.branchId! }, input, controller.current.signal, { id: requestId, branchId: w.branchId! })
        : await api.createSupplier(w, input, controller.current.signal, { id: requestId, branchId: w.branchId ?? undefined })
      if (!mounted.current) return
      acceptSupplier(result)
    } catch (failure) {
      if (!mounted.current) return
      setError(failure)
      if (failure instanceof ApiError && !failure.outcomeUnknown) { mark(false); if (failure.status === 401 || failure.status === 403) setDenied(true) }
    } finally { running.current = false; if (mounted.current) { setBusy(false); onBusyChange(false) } }
  }
  async function reconcile() {
    const requestId = params.get('supplierPending')
    if (!http || busy || !requestId) return
    setBusy(true); setError(null); const abort = new AbortController(); controller.current = abort
    try {
      const api = purchasingApi(http)
      const original = w.branchId
        ? await (contextual ? api.recoverContextualSupplier : api.recoverSupplier)({ tenantId: w.tenantId, branchId: w.branchId }, requestId, abort.signal)
        : await api.recoverOwnerSupplier(w, requestId, false, abort.signal)
      if (mounted.current) acceptSupplier(original)
    }
    catch (failure) { if (mounted.current) setError(failure) }
    finally { if (mounted.current) setBusy(false) }
  }
  const directory = <>
    {rows.isPending && <p>Consultando proveedores…</p>}
    {rows.isError && <ApiErrorState error={rows.error} title="No pudimos consultar proveedores" retry={() => void rows.refetch()} />}
    {rows.data && !rows.isError && <ul className={wizard ? 'intake-suppliers' : undefined}>{!rows.data.length && <li>{search ? 'Sin proveedores que coincidan.' : 'No hay proveedores en esta página.'}</li>}{rows.data.map(row => <li key={row.id}>
      {wizard ? <><span><strong>{row.name}</strong>{row.ruc && <small>RUC {row.ruc}</small>}</span>
        <Button variant={selected?.id === row.id ? 'secondary' : 'quiet'} size="sm" aria-pressed={selected?.id === row.id}
          disabled={disabled || busy || pending || !row.isActive} onClick={() => select(row)}>Elegir {row.name}</Button></>
        : <>{row.name} · RUC {row.ruc ?? 'No informado'} · {row.contact ?? 'Sin contacto'} · {row.isActive ? 'Activo' : 'Inactivo'}{row.id === receiptSupplierId && <strong> · Proveedor de la recepción consultada</strong>} <Button variant="quiet" disabled={disabled || busy || !row.isActive} onClick={() => select(row)}>Elegir {row.name}</Button></>}
    </li>)}</ul>}
    <PageControls offset={offset} count={rows.isError ? undefined : rows.data?.length} busy={rows.isFetching} change={setOffset} />
  </>
  return <Panel className={wizard ? 'intake-supplier-picker' : undefined}><div className="operation-body"><div className="operation-actions">{compact ? <strong>{selected?.name ?? 'Sin proveedor'}</strong> : <h2>Proveedores</h2>}
    {!wizard && <Button variant="secondary" size={compact ? 'sm' : 'md'} onClick={() => setDirectoryOpen(!directoryOpen)}>{directoryOpen ? 'Ocultar directorio' : 'Elegir proveedor'}</Button>}
    {wizard && canCreate && selected?.revision !== undefined && <Button size="sm" variant="quiet" disabled={disabled || busy || pending}
      onClick={() => setEditing(selected)}>Editar proveedor</Button>}
    {canCreate && <Button size={wizard ? 'sm' : 'md'} variant="secondary" disabled={disabled || busy || pending || denied} onClick={() => setCreateOpen(true)}>Nuevo proveedor</Button>}</div>
    {!compact && <dl className="data-summary"><div><dt>Proveedor seleccionado</dt><dd>{selected?.name ?? 'Sin proveedor'}</dd></div></dl>}
    <div className={wizard ? 'task-form' : undefined} hidden={!wizard && !directoryOpen && !pending}><SmartSearch label="Buscar proveedor" placeholder="Nombre o RUC" value={draftSearch} maxLength={128}
      onChange={event => setDraftSearch(event.target.value)} onClear={() => setDraftSearch('')} />{directory}
      {(!wizard || selected) && <Button variant="quiet" disabled={disabled || busy || wizard && pending} onClick={() => select(null)}>Continuar sin proveedor</Button>}</div>
    {error != null && <ApiErrorState error={error} title="No pudimos crear el proveedor" />}
    {created && <p role="status">Proveedor seleccionado: {created.name}.</p>}
    {pending && <section aria-label="Recuperar alta de proveedor">{!isUuid(params.get('supplierPending') ?? '') && <p role="alert">Solicitud anterior sin intención consultable: requiere conciliación del registro original con soporte, sin otra alta.</p>}<Button disabled={busy || !isUuid(params.get('supplierPending') ?? '')} onClick={() => void reconcile()}>Consultar constancia original del proveedor</Button><p role="alert">Revisa el proveedor original antes de volver a enviar. Busca por nombre y compara RUC, contacto y fecha. Si no aparece en esta página, consulta el resto del directorio.</p>
      {name ? <p>Solicitud original: {name} · RUC {ruc || 'No informado'} · Contacto {contact || 'No informado'}.</p> : <p>Recupera los datos del proveedor original para revisar si se guardó.</p>}
      <Button data-recovery-focus variant="secondary" disabled={busy} onClick={() => { setDirectoryOpen(true); setCreateOpen(true) }}>Revisar alta pendiente sin reenviar</Button>
    </section>}
    <Modal open={createOpen} icon={Truck} dockedActions title="Nuevo proveedor" busy={busy} recovery={pending} onRecoveryClose={() => setCreateOpen(false)} onClose={() => { setCreateOpen(false); setName(''); setRuc(''); setContact('') }}>
      {error != null && <ApiErrorState error={error} title="No pudimos crear el proveedor" />}
      {pending && <><p role="alert">El alta sigue pendiente. No repitas el envío; compara los datos con el directorio antes de conciliar con soporte.</p>{directory}</>}
    {canCreate && <form id={form} className="task-form" aria-label="Crear proveedor" onSubmit={event => { event.preventDefault(); void create() }}><fieldset className="task-fieldset" disabled={disabled || busy || pending || denied || !http}>
      <SupplierFields phone={wizard} value={{ name, ruc, contact }} change={draft => { setName(draft.name); setRuc(draft.ruc); setContact(draft.contact) }} />
    </fieldset>
      <FormFooter docked><Button form={form} type="submit" disabled={disabled || pending || denied || !http || !name.trim() || Boolean(ruc.trim() && !isRuc(ruc))} pending={busy}>Crear proveedor una vez</Button></FormFooter>
    </form>}
    </Modal>
    {wizard && canCreate && <OwnerSupplierEditor key={editing?.id ?? 'closed'} editing={editing} close={() => setEditing(undefined)}
      onSaved={latest => { if (latest.id === selected?.id) select(latest.isActive ? latest : null) }} />}
  </div></Panel>
}
