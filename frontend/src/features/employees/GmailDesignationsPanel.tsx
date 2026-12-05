import { useEffect, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, isUuid, roleLabels, useRuntime, useWorkspace } from '../access'
import type { Branch } from '../access'
import { ApiError } from '../../shared/api/http'
import { scopedKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { PageControls } from '../../shared/ui/PageControls'
import { FormFooter } from '../../shared/ui/FormLayout'
import { DateText } from '../../shared/ui/DateText'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Modal } from '../../shared/ui/Modal'
import { gmailApi } from './gmail.api'
import type { Designation, DesignationTarget } from './gmail.api'
import { dayLabels, days, timeInput, validSchedule, windowLabel } from './schedule'
import type { Weekday, WorkWindow } from './schedule'

export function GmailDesignationsPanel({ branches, open, onClose, filter }: { branches: Branch[]; open: boolean; onClose: () => void; filter: string }) {
  const w = useWorkspace(); const { http } = useRuntime(); const client = useQueryClient()
  const storageKey = `medipos.gmail-designation/${w.session.userId}/${w.tenantId}/${w.access.membershipId}`
  const [target, setTarget] = useState<DesignationTarget | null | false>(() => readPending(storageKey))
  const [offset, setOffset] = useState(0)
  const [givenNames, setGivenNames] = useState(''); const [familyNames, setFamilyNames] = useState('')
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<Designation['role']>('cashier')
  const [selected, setSelected] = useState<string[]>([w.branchId])
  const [windows, setWindows] = useState<WorkWindow[]>([])
  const [selectedDays, setSelectedDays] = useState<Weekday[]>([])
  const [from, setFrom] = useState(''); const [to, setTo] = useState(''); const [nextDay, setNextDay] = useState(false)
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
  const start = timeInput(from); const end = timeInput(to)
  const draft = start && end ? selectedDays.map(dayOfWeek => ({ dayOfWeek, startTime: start, endTime: end, endsNextDay: nextDay })) : []
  const canSave = Boolean(givenNames.trim() && familyNames.trim()) && /^[^\s@]+@gmail\.com$/i.test(email.trim()) && selected.length > 0 &&
    selected.every(item => branches.some(branch => branch.id === item)) && windows.length > 0 && !from && !to && !nextDay
  function remember(value: DesignationTarget | null) {
    if (value) sessionStorage.setItem(storageKey, JSON.stringify(value))
    else sessionStorage.removeItem(storageKey)
    setTarget(value)
  }

  async function run(command: DesignationTarget, write: boolean) {
    if (!api || controller.current || target === false) return
    const abort = new AbortController()
    controller.current = abort; setBusy(true); setError(null); setMessage('')
    try {
      if (write) remember(command)
      const result = write ? command.kind === 'issue'
        ? await api.issue({ intentionId: command.id, email, role, branches: selected, windows, givenNames: givenNames.trim(), familyNames: familyNames.trim() }, abort.signal)
        : await api.revoke(command.id, abort.signal)
        : (await api.list(abort.signal, command))[0]
      if (!mounted.current) return
      if (!result || command.kind === 'revoke' && result.status !== 'revoked' && result.status !== 'claimed') {
        setMessage('La consulta todavía no confirma el resultado. Vuelve a consultar la misma operación.')
        return
      }
      remember(null)
      if (command.kind === 'issue') {
        setEmail(''); setGivenNames(''); setFamilyNames(''); setSelected([w.branchId]); setWindows([]); setSelectedDays([])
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
      <Button variant="secondary" pending={busy} onClick={() => void run(target, false)}>Consultar operación original</Button></Notice>}
  </>
  return <section className="operation-body" aria-label="Pendientes de primer ingreso">
    {!open && feedback}
    <Modal open={open} title="Añadir empleado" onClose={onClose} onRecoveryClose={onClose} busy={busy} recovery={Boolean(target)} wide>
    {open && feedback}
    <p>La persona podrá entrar con su cuenta Google cuando su licencia, sede y turno permitan operar.</p>
    {!branches.length && <Notice tone="warning">Se necesita una lista completa de sucursales para autorizar un acceso nuevo. Puedes consultar las designaciones existentes.</Notice>}
    <form onSubmit={event => { event.preventDefault(); if (canSave && !target) void run({ kind: 'issue', id: crypto.randomUUID() }, true) }}>
      <fieldset disabled={busy || target !== null || !api}>
        <legend>Datos del empleado</legend>
        <TextField label="Nombres" required maxLength={100} value={givenNames} onChange={event => setGivenNames(event.target.value)} />
        <TextField label="Apellidos" required maxLength={100} value={familyNames} onChange={event => setFamilyNames(event.target.value)} />
        <TextField label="Gmail del integrante" type="email" required value={email} onChange={event => setEmail(event.target.value)} />
        <SelectField label="Rol" value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
          <option value="cashier">{roleLabels.cashier}</option><option value="pharmacist">{roleLabels.pharmacist}</option>
        </SelectField>
        <fieldset><legend>Sucursales</legend>
          {branches.map(branch => <label key={branch.id}><input type="checkbox" checked={selected.includes(branch.id)}
            onChange={event => setSelected(current => event.target.checked ? [...current, branch.id] : current.filter(value => value !== branch.id))} /> {branch.name}</label>)}
        </fieldset>
        <fieldset><legend>Turnos · Lima</legend>
          <fieldset><legend>Días del turno</legend>{days.map(day => <label key={day}><input type="checkbox" checked={selectedDays.includes(day)}
            onChange={event => setSelectedDays(current => event.target.checked ? [...current, day] : current.filter(value => value !== day))} /> {dayLabels[day]}</label>)}</fieldset>
          <TextField label="Hora de inicio" value={from} onChange={event => setFrom(event.target.value)} placeholder="09:00" />
          <TextField label="Hora de fin" value={to} onChange={event => setTo(event.target.value)} placeholder="18:00" />
          <label><input type="checkbox" checked={nextDay} onChange={event => setNextDay(event.target.checked)} /> Termina al día siguiente</label>
          <Button variant="secondary" disabled={!draft.length || !validSchedule([...windows, ...draft])} onClick={() => {
            if (draft.length && validSchedule([...windows, ...draft])) { setWindows(current => [...current, ...draft]); setFrom(''); setTo(''); setNextDay(false) }
          }}>Aplicar horario a los días seleccionados</Button>
          <ul>{windows.map((window, index) => <li key={windowLabel(window)}>{windowLabel(window)}
            <Button variant="quiet" onClick={() => setWindows(current => current.filter((_, i) => i !== index))}>Quitar {windowLabel(window)}</Button></li>)}</ul>
        </fieldset>
        <FormFooter><Button type="submit" disabled={!canSave} pending={busy}>Añadir empleado</Button></FormFooter>
      </fieldset>
    </form>
    </Modal>
    {list.isLoading && <p role="status">Consultando pendientes…</p>}
    {list.isError && <ApiErrorState error={list.error} title="No pudimos consultar designaciones" retry={() => void list.refetch()} />}
    {pending.length > 0 && <><h2>Pendientes de primer ingreso</h2><ul>{pending.map(row => <li key={row.id}>
      <strong>{[row.givenNames, row.familyNames].filter(Boolean).join(' ') || row.email}</strong>{row.givenNames && <> · {row.email}</>} · {roleLabels[row.role]} · {row.status === 'expired' ? 'Vencida' : 'Pendiente de primer ingreso'}
      {row.expiresAt && <> · Vence <DateText value={row.expiresAt} /></>}
      <p>{row.branches.map(id => branches.find(branch => branch.id === id)?.name ?? 'Sucursal no disponible').join(' · ')} · {row.windows.length} ventanas · Lima</p>
      {(row.status === 'pending' || row.status === 'expired') &&
        <Button variant="secondary" disabled={busy || target !== null} onClick={() => void run({ kind: 'revoke', id: row.id }, true)}>Revocar designación de {row.email}</Button>}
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
