import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { ReadOnlyFields } from '../../shared/ui/FormLayout'
import { useCallback, useEffect, useRef, useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { Link } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { Button } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { HardDriveDownload } from 'lucide-react'
import { DataSection } from '../../shared/ui/DataSection'
import { HelpPopover } from '../../shared/ui/HelpPopover'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { TextField } from '../../shared/ui/TextField'
import { Notice } from '../../shared/ui/Notice'
import { Badge } from '../../shared/ui/Badge'
import { DateText } from '../../shared/ui/DateText'
import { ApiError } from '../../shared/api/http'
import { scopedKey, uuid } from '../../shared/api/contracts'
import { offlineApi } from './api'
import type { SyncConflict } from './api'
import { leaseValid, offlineStorage, subscribeToOutbox } from './storage'
import type { OfflineLease, OutboxRow } from './storage'
import { prepareOffline, synchronizeOutbox } from './workflow'
import { useOnlineStatus } from './useOnlineStatus'

export function OfflinePage() {
  const w = useWorkspace()
  return <OfflineWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}
function OfflineWorkspace() {
  const w = useWorkspace(); const { service, http } = useRuntime()
  const scope = { userId: w.session.userId, membershipId: w.access.membershipId, tenantId: w.tenantId, branchId: w.branchId }
  const [lease, setLease] = useState<OfflineLease | null>(null); const [rows, setRows] = useState<OutboxRow[]>([])
  const online = useOnlineStatus()
  const [localState, setLocalState] = useState<'reading' | 'ready' | 'error'>('reading')
  const [checkedAt, setCheckedAt] = useState(Date.now)
  const [revocation, setRevocation] = useState<string | null>(null)
  const [busy, setBusy] = useState(false); const running = useRef(false); const mounted = useRef(true); const controller = useRef<AbortController | null>(null)
  const [error, setError] = useState<unknown>(null); const [notice, setNotice] = useState('')
  const refresh = useCallback(async () => {
    const current = await offlineStorage.lease(); const pending = await offlineStorage.outbox(scope, true); const revoking = await offlineStorage.revocation(scope)
    if (mounted.current) { setLocalState('ready'); setCheckedAt(Date.now()); setRevocation(revoking); setLease(current?.userId === scope.userId && current.tenantId === scope.tenantId && current.branchId === scope.branchId && current.membershipId === scope.membershipId ? current : null); setRows(pending) }
  // Scope is immutable for this mounted workspace.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [scope.userId, scope.tenantId, scope.branchId, scope.membershipId])
  const load = useCallback(async () => {
    try { await refresh() }
    catch { if (mounted.current) setLocalState('error') }
  }, [refresh])
  useEffect(() => {
    mounted.current = true
    void load()
    const unsubscribe = subscribeToOutbox(() => void load())
    return () => { mounted.current = false; controller.current?.abort(); unsubscribe() }
  }, [load])
  const expiresAt = lease?.expiresAt
  useEffect(() => {
    if (expiresAt === undefined) return
    const timer = window.setTimeout(() => setCheckedAt(Date.now()), Math.max(0, expiresAt - Date.now() + 1))
    return () => window.clearTimeout(timer)
  }, [expiresAt])
  const prepared = lease && leaseValid(lease, checkedAt) && !revocation && localState === 'ready'
  const actionsDisabled = busy || !http || !online || localState !== 'ready'
  async function run(kind: 'prepare' | 'sync' | 'revoke', manual = true) {
    if (!http || !online || localState !== 'ready' || running.current) return
    running.current = true; setBusy(true); setError(null); controller.current = new AbortController()
    try {
      if (kind === 'prepare') { await prepareOffline(w, service, http, controller.current.signal); if (mounted.current) setNotice('Catálogo, sesión, acceso y caja verificados. La contingencia vence como máximo con esta sesión, sin renovación offline.') }
      else if (kind === 'sync') { const sent = await synchronizeOutbox(scope, service, http, controller.current.signal, manual); if (mounted.current && (sent || manual)) setNotice(sent ? 'Lote conciliado por sus UUID originales. Solo «Aceptada» acredita confirmación del servidor.' : 'No se enviaron eventos: no hay pendientes elegibles o esta cola ya está siendo conciliada en otra pestaña.') }
      else if (revocation || lease) {
        const id = revocation ?? lease!.device.deviceId
        await offlineStorage.markRevocation(scope, id); await offlineStorage.lock(); if (mounted.current) { setLease(null); setRevocation(id) }
        // Revoke is server-idempotent for this exact device, including its audit. Never register a replacement.
        await offlineApi(http).revoke(w, id, controller.current.signal); await offlineStorage.markRevocation(scope, null)
        if (mounted.current) setNotice('Dispositivo revocado. Los pendientes se conservan aislados para revisión; no se enviarán como otro dispositivo.')
      }
      await load()
    } catch (failure) { if (mounted.current) setError(failure) }
    finally { running.current = false; if (mounted.current) setBusy(false) }
  }
  return <div className="operations"><PageHeader title="Contingencia y sincronización" icon={HardDriveDownload} eyebrow="" />
    <p role="status"><Badge tone={online ? 'info' : 'warning'}>{online ? 'Red detectada' : 'Sin conexión de red'}</Badge> · Consulta la cola para verificar cada resultado.</p>
    <Notice tone="warning">Operación local pendiente ≠ venta confirmada. Conserva los datos del navegador hasta conciliar cada evento con su identidad original.</Notice>
    <DataSection tabs={<div className="section-heading"><h2>Contingencia en este navegador</h2>
      <HelpPopover label="Qué se comprueba al sincronizar"><p>El servidor verifica permisos, horario, precio, caja y existencias. La contingencia cubre ventas.</p></HelpPopover>
    </div>}>
      <div className="offline-task"><p>Para preparar el catálogo, necesitas conexión y tu propia caja abierta. El stock descargado es orientativo.</p>
      <Button disabled={actionsDisabled || Boolean(revocation)} onClick={() => void run('prepare')}>Preparar / actualizar contingencia</Button>
      {lease && localState === 'ready' && <><p>{prepared ? 'Preparada para' : 'Preparación sin vigencia para'} {lease.branchName} · límite <DateText value={new Date(lease.expiresAt).toISOString()} />.</p>{prepared && <Link className="button secondary" to="/contingencia">Abrir POS de contingencia</Link>}<Button variant="quiet" disabled={actionsDisabled || Boolean(revocation)} onClick={() => void run('revoke')}>Revocar este dispositivo</Button></>}
      {localState === 'ready' && !lease && !revocation && <p>Contingencia sin preparar en esta cuenta y sucursal.</p>}
      {revocation && <><p>Revocación original pendiente. La contingencia local está bloqueada; no se permite otra preparación ni reemplazar el dispositivo para ocultarla.</p><Button variant="secondary" disabled={actionsDisabled} onClick={() => void run('revoke')}>Conciliar revocación del mismo dispositivo</Button></>}
      {notice && <p role="status">{notice}</p>}{error != null && <ApiErrorState error={error} title="No pudimos completar la sincronización" />}
    </div></DataSection>
    <DataSection tabs={<div className="section-heading"><h2>Cola de esta cuenta y sucursal</h2>
      <Button disabled={actionsDisabled} onClick={() => void run('sync')}>Conciliar pendientes originales</Button>
    </div>}>{localState === 'ready' ? <OutboxTable rows={rows} base={w.base} />
      : localState === 'reading' ? <p role="status">Leyendo la cola local…</p> : <div role="alert"><p>No pudimos consultar la cola de este navegador.</p><Button variant="quiet" onClick={() => void load()}>Reintentar lectura local</Button></div>}</DataSection>
    {http && <Conflicts key={scope.membershipId + (w.session.expiresAtUtc ?? '')} />}
  </div>
}
export function OutboxTable({ rows, base }: { rows: OutboxRow[]; base?: string }) {
  const labels = { pending: 'Pendiente: sin confirmar', accepted: 'Aceptada por el servidor', conflict: 'Conflicto: no se registró venta', rejected: 'Rechazada: requiere revisión' }
  if (!rows.length) return <p>No hay eventos en esta cuenta y sucursal.</p>
  return <DataTable label="Tabla de sincronización">
      <caption>Eventos locales y respuestas del servidor</caption>
      <thead><tr>{['Fecha declarada · Lima', 'Estado', 'Resultado', 'Intentos'].map(label => <th scope="col" key={label}>{label}</th>)}</tr></thead>
      <tbody>{rows.map(row => <tr key={row.id}>
        <td><DateText value={row.envelope.clientOccurredAtUtc} /></td>
        <td><Badge tone={row.status === 'accepted' ? 'success' : row.status === 'pending' ? 'warning' : 'neutral'}>{labels[row.status]}</Badge></td>
        <td>
          {row.status === 'pending' && 'Por conciliar'}
          {row.status === 'conflict' && 'Revisar en conflictos del servidor'}
          {row.status === 'rejected' && 'Consulta el motivo con soporte'}
          {base && row.status === 'accepted' && row.result?.resultReferenceId &&
            <Link to={base + '/ventas?sale=' + row.result.resultReferenceId}>Consultar venta y ticket con conexión</Link>}
          <InfoAccordion heading="Referencia de soporte" description="Identificador del evento y resultado del servidor.">
            <ReadOnlyFields columns={1} entries={[
              ['Evento original', row.id], ['Resultado del servidor', row.result?.resultCode ?? 'Sin respuesta definitiva'],
            ]} />
          </InfoAccordion>
        </td>
        <td>{row.attempts}</td>
      </tr>)}</tbody>
    </DataTable>
}

function conflictReference(key: string): string | null | 'unavailable' {
  try {
    const stored = sessionStorage.getItem(key)
    return stored === null ? null : uuid(stored)
  } catch { return 'unavailable' }
}

function Conflicts() {
  const w = useWorkspace(); const { http } = useRuntime()
  const online = useOnlineStatus()
  const key = 'medipos-conflict-v1/' + [w.session.userId, w.access.membershipId, w.tenantId, w.branchId].join('/')
  const [original, setOriginal] = useState(() => conflictReference(key))
  const [offset, setOffset] = useState(0)
  const [status, setStatus] = useState<'open' | 'resolved'>(original && original !== 'unavailable' ? 'resolved' : 'open')
  const [error, setError] = useState<unknown>(null); const [writing, setWriting] = useState(false)
  const [notice, setNotice] = useState(''); const controller = useRef<AbortController | null>(null)
  const owner = w.access.membershipIsActive && w.access.role === 'owner'
  const query = useQuery({
    queryKey: scopedKey(w, 'offline-conflicts', w.session.userId, w.access.membershipId, w.session.expiresAtUtc, offset, status),
    queryFn: ({ signal }) => offlineApi(http!).conflicts(w, offset, status, signal),
    enabled: Boolean(http && online), retry: false, refetchOnWindowFocus: false,
  })
  const denied = [error, query.error].some(value => value instanceof ApiError && [401, 403].includes(value.status))
  const busy = writing || query.isFetching
  const items = online && !denied && query.isSuccess && query.isFetchedAfterMount && !query.isFetching ? query.data.items : undefined
  const originalResolved = original && original !== 'unavailable' && items?.some(item => item.id === original && item.status === 'resolved')
  useEffect(() => () => controller.current?.abort(), [])

  function clearOriginal(id: string) {
    try {
      if (conflictReference(key) !== id) throw new Error('Conflict reference changed')
      sessionStorage.removeItem(key)
      setOriginal(null)
    } catch { setOriginal('unavailable') }
  }

  async function resolve(value: SyncConflict, code: 'cancelled' | 'reviewed_no_posting', note: string) {
    if (!http || !online || busy || controller.current || original || denied || !owner) return
    const existing = conflictReference(key)
    if (existing !== null) { setOriginal(existing); return }
    try { sessionStorage.setItem(key, uuid(value.id)) }
    catch { setOriginal('unavailable'); return }
    setOriginal(value.id)
    const abort = new AbortController()
    controller.current = abort
    setWriting(true); setError(null); setNotice('')
    try {
      await offlineApi(http).resolve(w, value.id, code, note, abort.signal)
      if (abort.signal.aborted) return
      clearOriginal(value.id)
      setNotice('Conflicto resuelto sin crear ventas, pagos ni movimientos.')
      await query.refetch()
    } catch (failure) {
      if (abort.signal.aborted) return
      setError(failure)
      if (failure instanceof ApiError && !failure.outcomeUnknown && [400, 413, 415, 429].includes(failure.status))
        clearOriginal(value.id)
    } finally {
      controller.current = null
      if (!abort.signal.aborted) setWriting(false)
    }
  }

  return <Panel><div className="operation-body"><h2>Conflictos del servidor</h2>
    <label>Estado<select value={status} disabled={busy} onChange={event => { setStatus(event.target.value as 'open' | 'resolved'); setOffset(0) }}><option value="open">Abiertos</option><option value="resolved">Resueltos</option></select></label>
    {busy && <p role="status">Consultando…</p>}
    {!online && <Notice tone="warning">Conéctate para consultar los conflictos y verificar la resolución original.</Notice>}
    {error != null && <ApiErrorState error={error} title="No pudimos completar la revisión de conflictos" />}{notice && <p role="status">{notice}</p>}
    {query.isError && <ApiErrorState error={query.error} title="No pudimos consultar conflictos" retry={online ? () => void query.refetch() : undefined} />}
    {original === 'unavailable' ? <Notice tone="error">No se puede verificar la referencia local de resolución. El envío queda bloqueado.</Notice>
      : original && !writing && <Notice tone="warning">Consulta el conflicto original en Resueltos. Si no está en esta página, revisa las otras páginas. No se enviará otra resolución automáticamente.</Notice>}
    <Button variant="quiet" disabled={busy || !online || !http} onClick={() => {
      if (original && original !== 'unavailable' && status !== 'resolved') {
        setStatus('resolved')
        setOffset(0)
      } else void query.refetch()
    }}>Consultar conflictos originales</Button>
    {owner && originalResolved && <Button variant="secondary" disabled={busy} onClick={() => {
      clearOriginal(original); setError(null); setNotice('Se verificó el conflicto original en Resueltos.')
    }}>Conciliar el conflicto original</Button>}
    {!busy && items && !items.length && <p>No hay conflictos en esta página.</p>}
    {items?.map(value => <ConflictRow key={value.id + '/' + value.status} value={value} allow={owner && !busy && !original && !denied} resolve={resolve} />)}
    <PageControls offset={offset} count={items && query.data?.hasMore ? 20 : 0} busy={busy} change={setOffset} />
  </div></Panel>
}
function ConflictRow({ value, allow, resolve }: { value: SyncConflict; allow: boolean; resolve: (v: SyncConflict, code: 'cancelled' | 'reviewed_no_posting', note: string) => Promise<void> }) {
  const [note, setNote] = useState(''); const [code, setCode] = useState<'cancelled' | 'reviewed_no_posting'>('reviewed_no_posting'); const [reviewed, setReviewed] = useState(false)
  return <section><h3>{value.conflictCode} · {value.status === 'open' ? 'Abierto' : 'Resuelto'}</h3><p>Ocurrencia declarada: {value.clientOccurredAtUtc}; recibido: {value.receivedAtUtc}. {value.lines.length} líneas. La resolución no fuerza stock ni confirma la venta.</p>{value.status === 'resolved' ? <p>{value.resolutionCode} · {value.resolutionNote}</p> : <><label>Resolución<select value={code} disabled={!allow} onChange={event => setCode(event.target.value as typeof code)}><option value="reviewed_no_posting">Revisado, sin contabilizar</option><option value="cancelled">Cancelado</option></select></label><TextField label="Nota de revisión del conflicto" value={note} disabled={!allow} maxLength={512} onChange={event => setNote(event.target.value)} /><label><input type="checkbox" disabled={!allow} checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Revisé el conflicto; esta resolución no crea otra venta.</label><Button disabled={!allow || !reviewed || !note.trim()} onClick={() => void resolve(value, code, note)}>Resolver conflicto</Button></>}</section>
}
