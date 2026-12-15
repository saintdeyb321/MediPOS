import { useEffect, useId, useRef, useState } from 'react'
import { UserRoundPlus } from 'lucide-react'
import { useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, isUuid, useRuntime, useTenantWorkspace } from '../access'
import type { Branch } from '../access'
import { ApiError } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { Modal } from '../../shared/ui/Modal'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { gmailApi } from './gmail.api'
import type { Designation, DesignationTarget } from './gmail.api'
import { personnelKey } from './api'
import { EmployeeOnboardingForm } from './EmployeeOnboardingForm'
import type { EmployeeOnboardingInput } from './EmployeeOnboardingForm'

export type DesignationAction = { kind: 'add' } | { kind: 'edit' | 'revoke'; row: Designation }

export function GmailDesignationsPanel({ branches, action, onClose }: { branches: Branch[]; action: DesignationAction | null; onClose: () => void }) {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const client = useQueryClient()
  const storageKey = `medipos.gmail-designation/${w.session.userId}/${w.tenantId}/${w.access.membershipId}`
  const [target, setTarget] = useState<DesignationTarget | null | false>(() => readPending(storageKey))
  const formId = useId()
  const [draftVersion, setDraftVersion] = useState(0)
  const [message, setMessage] = useState(''); const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const controller = useRef<AbortController | null>(null)
  const mounted = useRef(true)
  useEffect(() => {
    mounted.current = true
    return () => { mounted.current = false; controller.current?.abort() }
  }, [])
  const api = http ? gmailApi(http, w) : null
  const locked = busy || target !== null || !api
  const revoke = action?.kind === 'revoke' ? action.row : null
  const edit = action?.kind === 'edit' ? action.row : undefined
  const unavailable = locked || !branches.length
  useNavigationProtection({ busy, pending: Boolean(target) })
  function remember(value: DesignationTarget | null) {
    if (value) sessionStorage.setItem(storageKey, JSON.stringify(value))
    else sessionStorage.removeItem(storageKey)
    setTarget(value)
  }

  async function run(command: DesignationTarget, write?: EmployeeOnboardingInput | 'revoke', replaces?: string) {
    if (!api || controller.current || target === false) return
    const abort = new AbortController()
    controller.current = abort; setBusy(true); setError(null); setMessage('')
    try {
      if (write) remember(command)
      const result = write === 'revoke' ? await api.revoke(command.id, abort.signal)
        : write ? await api.issue({ intentionId: command.id, ...write }, abort.signal, replaces)
          : (await api.list(abort.signal, command))[0]
      if (!mounted.current) return
      if (!result || command.kind === 'revoke' && result.status !== 'revoked' && result.status !== 'claimed') {
        setMessage('La consulta todavía no confirma el resultado. Vuelve a consultar la misma operación.')
        return
      }
      remember(null)
      if (command.kind === 'issue') setDraftVersion(current => current + 1)
      onClose()
      setMessage({
        pending: result.replacesId ? 'Invitación corregida. Pendiente de primer ingreso con Google.' : 'Empleado añadido. Pendiente de primer ingreso con Google.',
        expired: 'La designación original venció. Revócala antes de emitir una nueva.',
        claimed: 'La cuenta ya ingresó. Para retirar acceso, abre su ficha en Personal.',
        revoked: 'Designación revocada.',
      }[result.status])
      void client.invalidateQueries({ queryKey: personnelKey(w.tenantId, w.session.userId, w.access.membershipId) })
    } catch (failure) {
      if (!mounted.current) return
      setError(failure)
      if (write && failure instanceof ApiError && !failure.outcomeUnknown) {
        remember(null)
        void client.invalidateQueries({ queryKey: personnelKey(w.tenantId, w.session.userId, w.access.membershipId) })
      }
    } finally {
      controller.current = null
      if (mounted.current) setBusy(false)
    }
  }
  const feedback = <>
    {error != null && <ApiErrorState error={error} title="No pudimos completar la operación" />}
    {message && <p role="status">{message}</p>}
    {target === false && <Notice tone="warning">No se pudo leer el registro local de la operación. La lista sigue disponible para verificar designaciones.</Notice>}
    {target && <Notice tone="warning"><p>Hay una operación pendiente de verificar.</p>
      <Button variant="secondary" pending={busy} onClick={() => void run(target)}>Consultar operación original</Button></Notice>}
  </>
  return <>
    {!action && feedback}
    <Modal open={Boolean(action)} icon={UserRoundPlus}
      title={revoke ? 'Cancelar invitación' : edit ? 'Editar invitación' : 'Añadir empleado'}
      description={revoke ? 'Se retirará la autorización de primer ingreso para este Gmail.' : undefined}
      onClose={onClose} onRecoveryClose={onClose} busy={busy} recovery={Boolean(target)} wide
      cancelLabel="Cancelar"
      footer={revoke ? <Button variant="danger" disabled={locked} pending={busy}
        onClick={() => void run({ kind: 'revoke', id: revoke.id }, 'revoke')}>Confirmar cancelación</Button>
        : <Button type="submit" form={formId} disabled={unavailable} pending={busy}>{edit ? 'Guardar invitación' : 'Añadir empleado'}</Button>}>
      {action && feedback}
      {revoke && <p>{revoke.email}</p>}
      {!revoke && !branches.length && <Notice tone="warning">No hay sucursales disponibles para asignar.</Notice>}
      <div hidden={Boolean(edit || revoke)}>
        <EmployeeOnboardingForm key={draftVersion} id={action?.kind === 'add' ? formId : formId + '-draft'} branches={branches} branchId={w.branchId}
          disabled={unavailable || action?.kind !== 'add'} onSubmit={input => void run({ kind: 'issue', id: crypto.randomUUID() }, input)} />
      </div>
      {edit && <EmployeeOnboardingForm key={edit.id} id={formId} branches={branches} branchId={w.branchId}
        disabled={unavailable} initial={edit} onSubmit={input => void run({ kind: 'issue', id: crypto.randomUUID() }, input, edit.id)} />}
    </Modal>
  </>
}

function readPending(key: string): DesignationTarget | null | false {
  try {
    const raw = sessionStorage.getItem(key)
    if (!raw) return null
    const value: unknown = JSON.parse(raw)
    if (value && typeof value === 'object' && 'kind' in value && 'id' in value &&
      (value.kind === 'issue' || value.kind === 'revoke') && isUuid(value.id)) return { kind: value.kind, id: value.id }
  } catch {
    return false
  }
  return false
}
