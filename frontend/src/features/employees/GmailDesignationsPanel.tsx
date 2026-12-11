import { useEffect, useId, useRef, useState } from 'react'
import { UserRoundPlus } from 'lucide-react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, isUuid, roleLabels, useRuntime, useWorkspace } from '../access'
import type { Branch } from '../access'
import { ApiError } from '../../shared/api/http'
import { scopedKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { PageControls } from '../../shared/ui/PageControls'
import { DateText } from '../../shared/ui/DateText'
import { Modal } from '../../shared/ui/Modal'
import { gmailApi } from './gmail.api'
import type { DesignationTarget } from './gmail.api'
import { EmployeeOnboardingForm } from './EmployeeOnboardingForm'
import type { EmployeeOnboardingInput } from './EmployeeOnboardingForm'

export function GmailDesignationsPanel({ branches, open, onClose, filter }: { branches: Branch[]; open: boolean; onClose: () => void; filter: string }) {
  const w = useWorkspace(); const { http } = useRuntime(); const client = useQueryClient()
  const storageKey = `medipos.gmail-designation/${w.session.userId}/${w.tenantId}/${w.access.membershipId}`
  const [target, setTarget] = useState<DesignationTarget | null | false>(() => readPending(storageKey))
  const [offset, setOffset] = useState(0)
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
  const key = scopedKey(w, 'gmail-designations', w.session.userId, w.access.membershipId)
  const list = useQuery({ queryKey: [...key, offset], queryFn: ({ signal }) => api!.list(signal, undefined, offset), enabled: Boolean(api), retry: false, refetchInterval: 30_000 })
  const unavailable = busy || target !== null || !api || !branches.length
  function remember(value: DesignationTarget | null) {
    if (value) sessionStorage.setItem(storageKey, JSON.stringify(value))
    else sessionStorage.removeItem(storageKey)
    setTarget(value)
  }

  async function run(command: DesignationTarget, write?: EmployeeOnboardingInput | 'revoke') {
    if (!api || controller.current || target === false) return
    const abort = new AbortController()
    controller.current = abort; setBusy(true); setError(null); setMessage('')
    try {
      if (write) remember(command)
      const result = write === 'revoke' ? await api.revoke(command.id, abort.signal)
        : write ? await api.issue({ intentionId: command.id, ...write }, abort.signal)
          : (await api.list(abort.signal, command))[0]
      if (!mounted.current) return
      if (!result || command.kind === 'revoke' && result.status !== 'revoked' && result.status !== 'claimed') {
        setMessage('La consulta todavía no confirma el resultado. Vuelve a consultar la misma operación.')
        return
      }
      remember(null)
      if (command.kind === 'issue') {
        setDraftVersion(current => current + 1)
        setOffset(0); onClose()
      }
      setMessage({
        pending: 'Empleado añadido. Pendiente de primer ingreso con Google.',
        expired: 'La designación original venció. Revócala antes de emitir una nueva.',
        claimed: 'La cuenta ya ingresó. Para retirar acceso, abre su ficha en Personal.',
        revoked: 'Designación revocada.',
      }[result.status])
      void client.invalidateQueries({ queryKey: key })
      void client.invalidateQueries({ queryKey: scopedKey(w, 'employees', w.session.userId, w.access.membershipId) })
    } catch (failure) {
      if (!mounted.current) return
      setError(failure)
      if (write && failure instanceof ApiError && !failure.outcomeUnknown) remember(null)
    } finally {
      controller.current = null
      if (mounted.current) setBusy(false)
    }
  }
  const pending = list.isError ? [] : list.data?.filter(row => (row.status === 'pending' || row.status === 'expired') &&
    `${row.givenNames ?? ''} ${row.familyNames ?? ''} ${row.email}`.toLocaleLowerCase('es-PE').includes(filter.trim().toLocaleLowerCase('es-PE'))) ?? []
  const feedback = <>
    {error != null && <ApiErrorState error={error} title="No pudimos completar la operación" />}
    {message && <p role="status">{message}</p>}
    {target === false && <Notice tone="warning">No se pudo leer el registro local de la operación. La lista sigue disponible para verificar designaciones.</Notice>}
    {target && <Notice tone="warning"><p>Hay una operación pendiente de verificar.</p>
      <Button variant="secondary" pending={busy} onClick={() => void run(target)}>Consultar operación original</Button></Notice>}
  </>
  return <section className="operation-body" aria-label="Pendientes de primer ingreso">
    {!open && feedback}
    <Modal open={open} icon={UserRoundPlus} title="Añadir empleado" description="El empleado ingresará con el Gmail que registres aquí."
      onClose={onClose} onRecoveryClose={onClose} busy={busy} recovery={Boolean(target)} wide
      cancelLabel="Cancelar"
      footer={<Button type="submit" form={formId} disabled={unavailable} pending={busy}>Añadir empleado</Button>}>
      {open && feedback}
      {!branches.length && <Notice tone="warning">No hay sucursales disponibles para esta alta. Vuelve a Personal para consultar su estado.</Notice>}
      <EmployeeOnboardingForm key={draftVersion} id={formId} branches={branches} branchId={w.branchId} disabled={unavailable}
        onSubmit={input => void run({ kind: 'issue', id: crypto.randomUUID() }, input)} />
    </Modal>
    {list.isLoading && <p role="status">Consultando pendientes…</p>}
    {list.isError && <ApiErrorState error={list.error} title="No pudimos consultar designaciones" retry={() => void list.refetch()} />}
    {pending.length > 0 && <><h2>Pendientes de primer ingreso</h2><ul>{pending.map(row => <li key={row.id}>
      <strong>{[row.givenNames, row.familyNames].filter(Boolean).join(' ') || row.email}</strong>{row.givenNames && <> · {row.email}</>} · {roleLabels[row.role]} · {row.status === 'expired' ? 'Vencida' : 'Pendiente de primer ingreso'}
      {row.expiresAt && <> · Vence <DateText value={row.expiresAt} /></>}
      <p>{row.branches.map(id => branches.find(branch => branch.id === id)?.name ?? 'Sucursal no disponible').join(' · ')} · {row.windows.length} ventanas · Lima</p>
      {(row.status === 'pending' || row.status === 'expired') &&
        <Button variant="secondary" disabled={busy || target !== null} onClick={() => void run({ kind: 'revoke', id: row.id }, 'revoke')}>Revocar designación de {row.email}</Button>}
    </li>)}</ul></>}
    {(offset > 0 || (list.data?.length ?? 0) >= 20) && <PageControls offset={offset} count={list.data?.length} busy={list.isFetching} change={setOffset} />}
    </section>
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
