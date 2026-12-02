import { useEffect, useId, useRef, useState } from 'react'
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
import { TextField } from '../../shared/ui/TextField'
import { gmailApi } from './gmail.api'
import type { Designation, DesignationTarget } from './gmail.api'
import { dayLabels, days, timeInput, validSchedule, weekday, windowLabel } from './schedule'
import type { Weekday, WorkWindow } from './schedule'

export function GmailDesignationsPanel({ branches, active, onOpen }: { branches: Branch[]; active: boolean; onOpen: () => void }) {
  const w = useWorkspace(); const { http } = useRuntime(); const client = useQueryClient()
  const storageKey = `medipos.gmail-designation/${w.session.userId}/${w.tenantId}/${w.access.membershipId}`
  const [target, setTarget] = useState<DesignationTarget | null | false>(() => readPending(storageKey))
  const [offset, setOffset] = useState(0)
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<Designation['role']>('cashier')
  const [selected, setSelected] = useState<string[]>([])
  const [windows, setWindows] = useState<WorkWindow[]>([])
  const [day, setDay] = useState<Weekday>('monday')
  const [from, setFrom] = useState(''); const [to, setTo] = useState(''); const [nextDay, setNextDay] = useState(false)
  const [message, setMessage] = useState(''); const [error, setError] = useState<unknown>(null)
  const [busy, setBusy] = useState(false)
  const controller = useRef<AbortController | null>(null)
  const mounted = useRef(true)
  const id = useId()
  useEffect(() => {
    mounted.current = true
    return () => { mounted.current = false; controller.current?.abort() }
  }, [])
  const api = http ? gmailApi(http, w) : null
  const key = scopedKey(w, 'gmail-designations', w.session.userId, w.access.membershipId)
  const list = useQuery({ queryKey: [...key, offset], queryFn: ({ signal }) => api!.list(signal, undefined, offset), enabled: active && Boolean(api), retry: false, refetchOnWindowFocus: false })
  const start = timeInput(from); const end = timeInput(to)
  const draft = start && end ? { dayOfWeek: day, startTime: start, endTime: end, endsNextDay: nextDay } : null
  const canSave = email.trim().toLowerCase().endsWith('@gmail.com') && selected.length > 0 &&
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
        ? await api.issue({ intentionId: command.id, email, role, branches: selected, windows }, abort.signal)
        : await api.revoke(command.id, abort.signal)
        : (await api.list(abort.signal, command))[0]
      if (!mounted.current) return
      if (!result || command.kind === 'revoke' && result.status !== 'revoked' && result.status !== 'claimed') {
        setMessage('La consulta todavía no confirma el resultado. Vuelve a consultar la misma operación.')
        return
      }
      remember(null)
      if (command.kind === 'issue') { setEmail(''); setSelected([]); setWindows([]) }
      setMessage({
        pending: 'Designación encontrada. La persona puede ingresar con su Gmail verificado mientras esté vigente.',
        expired: 'La designación original venció. Revócala antes de emitir una nueva.',
        claimed: 'La cuenta ya ingresó. Para retirar acceso, gestiona su membresía en Integrantes.',
        revoked: 'Designación revocada.',
      }[result.status])
      void client.invalidateQueries({ queryKey: key })
    } catch (failure) {
      if (!mounted.current) return
      setError(failure)
      if (write && failure instanceof ApiError && !failure.outcomeUnknown) remember(null)
    } finally {
      controller.current = null
      if (mounted.current) setBusy(false)
    }
  }
  return <>
    {!active && target !== null && <Notice tone="warning">Hay una designación Gmail pendiente de revisar.
      <Button variant="secondary" onClick={onOpen}>Revisar designación Gmail pendiente</Button></Notice>}
    <section hidden={!active} className="operation-body" aria-label="Designaciones Gmail">
    <h2>Acceso por Gmail verificado</h2>
    <p>Asigna rol, sucursales y horario. La persona completa el ingreso con ese Gmail, sin una segunda aprobación.</p>
    {error != null && <ApiErrorState error={error} title="No pudimos completar la operación" />}
    {message && <p role="status">{message}</p>}
    {target === false && <Notice tone="warning">No se pudo leer el registro local de la operación. La lista sigue disponible para verificar designaciones.</Notice>}
    {target && <Notice tone="warning"><p>Hay una operación pendiente de verificar.</p>
      <Button variant="secondary" pending={busy} onClick={() => void run(target, false)}>Consultar operación original</Button></Notice>}
    {!branches.length && <Notice tone="warning">Se necesita una lista completa de sucursales para autorizar un acceso nuevo. Puedes consultar las designaciones existentes.</Notice>}
    <form onSubmit={event => { event.preventDefault(); if (canSave && !target) void run({ kind: 'issue', id: crypto.randomUUID() }, true) }}>
      <fieldset disabled={busy || target !== null || !api}>
        <legend>Nueva designación</legend>
        <TextField label="Gmail del integrante" type="email" required value={email} onChange={event => setEmail(event.target.value)} />
        <label htmlFor={id + '-role'}>Rol</label>
        <select id={id + '-role'} value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
          <option value="cashier">{roleLabels.cashier}</option><option value="pharmacist">{roleLabels.pharmacist}</option>
        </select>
        <fieldset><legend>Sucursales</legend>
          {branches.map(branch => <label key={branch.id}><input type="checkbox" checked={selected.includes(branch.id)}
            onChange={event => setSelected(current => event.target.checked ? [...current, branch.id] : current.filter(value => value !== branch.id))} /> {branch.name}</label>)}
        </fieldset>
        <fieldset><legend>Turnos · Lima</legend>
          <label htmlFor={id + '-day'}>Día de inicio</label>
          <select id={id + '-day'} value={day} onChange={event => setDay(weekday(event.target.value))}>{days.map(value => <option key={value} value={value}>{dayLabels[value]}</option>)}</select>
          <TextField label="Hora de inicio" value={from} onChange={event => setFrom(event.target.value)} placeholder="09:00" />
          <TextField label="Hora de fin" value={to} onChange={event => setTo(event.target.value)} placeholder="18:00" />
          <label><input type="checkbox" checked={nextDay} onChange={event => setNextDay(event.target.checked)} /> Termina al día siguiente</label>
          <Button variant="secondary" disabled={!draft || !validSchedule([...windows, draft])} onClick={() => {
            if (draft && validSchedule([...windows, draft])) { setWindows(current => [...current, draft]); setFrom(''); setTo(''); setNextDay(false) }
          }}>Agregar ventana</Button>
          <ul>{windows.map((window, index) => <li key={windowLabel(window)}>{windowLabel(window)}
            <Button variant="quiet" onClick={() => setWindows(current => current.filter((_, i) => i !== index))}>Quitar {windowLabel(window)}</Button></li>)}</ul>
        </fieldset>
        <FormFooter><Button type="submit" disabled={!canSave} pending={busy}>Autorizar acceso por Gmail</Button></FormFooter>
      </fieldset>
    </form>
    {list.isLoading && <p role="status">Consultando designaciones…</p>}
    {list.isError && <ApiErrorState error={list.error} title="No pudimos consultar designaciones" retry={() => void list.refetch()} />}
    {list.isSuccess && !list.data.length && <p>No hay designaciones en esta página.</p>}
    {list.isSuccess && <ul>{list.data.map(row => <li key={row.id}>{row.email} · {roleLabels[row.role]} · {
      { pending: 'Pendiente', expired: 'Vencida', claimed: 'Reclamada', revoked: 'Revocada' }[row.status]} · Vence <DateText value={row.expiresAt} />
      {(row.status === 'pending' || row.status === 'expired') &&
        <Button variant="secondary" disabled={busy || target !== null} onClick={() => void run({ kind: 'revoke', id: row.id }, true)}>Revocar designación de {row.email}</Button>}
    </li>)}</ul>}
    <PageControls offset={offset} count={list.data?.length} busy={list.isFetching} change={setOffset} />
    </section>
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
