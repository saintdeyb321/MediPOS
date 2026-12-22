import { useEffect, useId, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Truck } from 'lucide-react'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { invalidateTenantResources } from '../../shared/api/workspaceFreshness'
import { Button } from '../../shared/ui/Button'
import { FormFooter } from '../../shared/ui/FormLayout'
import { isRuc } from '../../shared/ui/identityInput'
import { Modal } from '../../shared/ui/Modal'
import { purchasingApi } from './api'
import type { Supplier } from './api'
import { SupplierFields } from './SupplierFields'

export function OwnerSupplierEditor({ editing, close, onSaved }: { editing: Supplier | null | undefined; close: () => void; onSaved?: (supplier: Supplier) => void }) {
  const form = useId()
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const api = http && purchasingApi(http)
  const client = useQueryClient()
  const [value, setValue] = useState({ name: editing?.name ?? '', ruc: editing?.ruc ?? '', contact: editing?.contact ?? '' })
  const [active, setActive] = useState(editing?.isActive ?? true)
  const updated = useRef<Supplier>(undefined)
  async function remember(result: Promise<Supplier>) {
    const supplier = await result
    updated.current = supplier
    return supplier
  }
  const scope = `medipos-supplier/${w.session.userId}/${w.access.membershipId}/${w.tenantId}`
  const creation = usePostedDocument(`${scope}/new`, (id, signal) => remember(api!.recoverOwnerSupplier(w, id, false, signal)), Boolean(api))
  const maintenance = usePostedDocument(`${scope}/maintenance`, (id, signal) => remember(api!.recoverOwnerSupplier(w, id, true, signal)), Boolean(api))
  const pending = creation.pending ? creation : maintenance.pending ? maintenance : undefined
  const operation = editing ? maintenance : creation
  const busy = creation.busy || maintenance.busy
  const validRuc = !value.ruc.trim() || isRuc(value.ruc) || value.ruc.trim() === editing?.ruc
  const canSubmit = Boolean(api && !pending && !busy && value.name.trim() && validRuc && (!editing || editing.revision !== undefined))

  function submit() {
    if (!canSubmit || !api) return
    const body = { name: value.name.trim(), ruc: value.ruc.trim() || null, contact: value.contact.trim() || null }
    void operation.submit((id, signal) => remember(editing
      ? api.maintainSupplier(w, editing, { ...body, isActive: active }, id, signal)
      : api.createSupplier(w, body, signal, { id })))
  }
  useEffect(() => {
    if (!pending?.verified || busy) return
    void pending.open(id => {
      if (updated.current?.id === id) onSaved?.(updated.current)
      void invalidateTenantResources(client, w.tenantId, ['suppliers'])
      close()
    })
  }, [busy, client, close, onSaved, pending, w.tenantId])

  return <>
    {editing === undefined && pending && <div className="operation-actions" aria-label="Conciliación del proveedor">
      {pending.error != null && <ApiErrorState error={pending.error} />}
      <Button disabled={busy || Boolean(pending.verified)} onClick={() => void pending.recover()}>
        {pending.verified ? 'Actualizando proveedores…' : 'Consultar constancia del proveedor'}
      </Button>
    </div>}
    <Modal open={editing !== undefined} icon={Truck} dockedActions title={editing ? 'Editar proveedor' : 'Nuevo proveedor'} busy={busy}
      recovery={Boolean(pending)} onClose={close} onRecoveryClose={close}>
      {(pending?.error ?? operation.error) != null && <ApiErrorState error={pending?.error ?? operation.error} title="No pudimos guardar el proveedor" />}
      {pending ? <FormFooter docked><Button disabled={busy || Boolean(pending.verified)} onClick={() => void pending.recover()}>
        {pending.verified ? 'Actualizando proveedores…' : 'Consultar constancia del proveedor'}
      </Button></FormFooter> : <form id={form} className="task-form" onSubmit={event => { event.preventDefault(); submit() }}>
        <fieldset className="task-fieldset" disabled={busy}>
          <SupplierFields value={value} change={setValue} />
          {editing && <label><input type="checkbox" checked={active} onChange={event => setActive(event.target.checked)} /> Proveedor activo</label>}
        </fieldset>
        <FormFooter docked><Button form={form} type="submit" disabled={!canSubmit} pending={busy}>
          {editing ? 'Guardar cambios' : 'Crear proveedor'}
        </Button></FormFooter>
      </form>}
    </Modal>
  </>
}
