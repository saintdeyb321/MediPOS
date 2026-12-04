import { useEffect, useRef, useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState } from '../access'
import { uuid, uint } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import type { HttpClient } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog'
import { DateText } from '../../shared/ui/DateText'
import { DataSection } from '../../shared/ui/DataSection'
import { PageControls } from '../../shared/ui/PageControls'
import { MetricGrid } from '../../shared/ui/MetricCard'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Notice } from '../../shared/ui/Notice'
import { officialCatalogApi } from './officialCatalogApi'
import type { OfficialBatchIntent } from './officialCatalogApi'
import { OfficialCatalogReview } from './OfficialCatalogReview'

const unavailable = (error: unknown) => error instanceof ApiError && [401, 403, 404].includes(error.status)
const states: Record<string, string> = { pending_review: 'Pendiente de revisión', needs_correction: 'Requiere corrección',
  approved: 'Aprobado', rejected: 'Rechazado', published: 'Publicado', staged: 'Validado', processing: 'Procesando', failed: 'Fallido' }
type Props = { http: HttpClient; identity: string; disabled: boolean
  categories: readonly { id: string; name: string; isActive: boolean }[] }

export function OfficialCatalogPanel(props: Props) {
  const [open, setOpen] = useState(false)
  return open ? <OfficialCatalogWorkspace {...props} /> :
    <Button variant="secondary" disabled={props.disabled} onClick={() => setOpen(true)}>Actualizar catálogo DIGEMID</Button>
}

type PendingDecision = { id: string; version: number }

function readBulkIntent(key: string): OfficialBatchIntent | null {
  try {
    const raw = JSON.parse(sessionStorage.getItem(key) ?? 'null') as OfficialBatchIntent | null
    if (!raw || !['approve', 'publish'].includes(raw.mode) || !Array.isArray(raw.items) || raw.items.length < 1 || raw.items.length > 25) return null
    return { mode: raw.mode, items: raw.items.map(({ candidateId, version }) => ({ candidateId: uuid(candidateId), version: uint(version) })) }
  } catch { return null }
}

function OfficialCatalogWorkspace({ http, identity, categories, disabled }: Props) {
  const api = officialCatalogApi(http)
  const client = useQueryClient()
  const key = ['official-catalog', identity]
  const capability = useQuery({ queryKey: [...key, 'sources'], queryFn: ({ signal }) => api.scopes(signal), retry: false })
  const access = capability.isSuccess && !disabled ? capability.data : undefined
  const [choice, setChoice] = useState(0)
  const [file, setFile] = useState<File | null>(null)
  const [baseline, setBaseline] = useState('')
  const [stagePending, setStagePending] = useState(false)
  const [batchId, setBatchId] = useState('')
  const [rowOffset, setRowOffset] = useState(0)
  const [queueOffset, setQueueOffset] = useState(0)
  const [selectedId, setSelectedId] = useState('')
  const bulkKey = 'medipos:official-bulk:' + identity
  const [bulkIntent, setBulkIntent] = useState(() => readBulkIntent(bulkKey))
  const [verifiedBulk, setVerifiedBulk] = useState<{ confirmed: number; unchanged: number } | null>(null)
  const [bulkDialog, setBulkDialog] = useState<OfficialBatchIntent | null>(null)
  const [bulkReason, setBulkReason] = useState('')
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [pending, setPending] = useState<PendingDecision | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  const controller = useRef<AbortController | null>(null)
  useEffect(() => () => controller.current?.abort(), [])

  const rows = useQuery({ queryKey: [...key, 'batch', batchId, rowOffset],
    queryFn: ({ signal }) => api.rows(batchId, rowOffset, signal), enabled: Boolean(batchId && access), retry: false })
  const queue = useQuery({ queryKey: [...key, 'candidates', queueOffset],
    queryFn: ({ signal }) => api.candidates(queueOffset, signal), enabled: Boolean(access && (access.canReview || access.canPublish)), retry: false })
  const detail = useQuery({ queryKey: [...key, 'candidate', selectedId],
    queryFn: ({ signal }) => api.candidate(selectedId, signal), enabled: Boolean(selectedId && access && (access.canReview || access.canPublish)), retry: false })
  const readDenied = [error, queue.error, rows.error, capability.error, detail.error].some(unavailable)
  const observedBatch = rows.isSuccess ? rows.data : undefined
  const selected = detail.isSuccess ? detail.data.curation : undefined
  const selectedInput = access?.inputs[choice]
  const canCompare = Boolean(selectedInput && observedBatch?.batch.status === 'staged' &&
    observedBatch.batch.sourceCode === selectedInput.source.code && observedBatch.batch.sourceVersion === selectedInput.version)
  const comparison = useQuery({ queryKey: [...key, 'compare', selectedInput?.source.code, selectedInput?.version, baseline],
    enabled: canCompare && !readDenied, queryFn: ({ signal }) => api.compare(selectedInput!, baseline, signal), retry: false, refetchOnWindowFocus: false })
  const denied = readDenied || comparison.error instanceof ApiError && [401, 403].includes(comparison.error.status)
  const locked = busy || disabled || denied || !access || Boolean(pending || bulkIntent)

  async function run(action: (signal: AbortSignal) => Promise<string | void>, original?: PendingDecision, kind?: 'stage' | 'bulk') {
    if (locked || controller.current) return
    const abort = new AbortController()
    controller.current = abort
    setBusy(true)
    setError(null)
    setNotice('')
    try {
      const message = await action(abort.signal)
      if (abort.signal.aborted) return
      await client.invalidateQueries({ queryKey: [...key, 'candidates'] })
      if (original) await client.invalidateQueries({ queryKey: [...key, 'candidate', original.id] })
      setNotice(message ?? 'El servidor confirmó la operación.')
    } catch (failure) {
      if (!abort.signal.aborted) {
        setError(failure)
        if (failure instanceof ApiError && failure.outcomeUnknown) {
          if (kind === 'stage') setStagePending(true)
          setPending(original ?? null)
          setNotice(original ? 'Consulta el candidato original antes de registrar otra decisión.'
            : kind === 'stage' ? 'Consulta el estado de esta versión para recuperar la carga original.' : kind === 'bulk' ? 'Consulta la selección original antes de continuar.' : 'Consulta de nuevo la fila original.')
        }
        if (failure instanceof ApiError && failure.status === 409 && original)
          await client.invalidateQueries({ queryKey: [...key, 'candidate', original.id] })
      }
    } finally {
      controller.current = null
      if (!abort.signal.aborted) setBusy(false)
    }
  }

  async function consultStage() {
    if (!selectedInput || locked || controller.current) return
    const abort = new AbortController()
    controller.current = abort
    setBusy(true); setError(null); setNotice('')
    try {
      const result = await api.importBySource(selectedInput, abort.signal)
      if (abort.signal.aborted) return
      setBatchId(result.id); setRowOffset(0)
      await client.invalidateQueries({ queryKey: [...key, 'batch', result.id] })
      setStagePending(result.status === 'processing')
      setNotice(result.status === 'processing' ? 'La versión sigue en proceso. Puedes volver a consultar su estado.'
        : result.status === 'failed' ? 'La carga se interrumpió. Selecciona el mismo archivo aprobado para reanudarla.' : '')
    } catch (failure) {
      if (!abort.signal.aborted) {
        if (failure instanceof ApiError && failure.status === 404 && failure.code === 'official_catalog.batch_not_found')
          setNotice('La versión todavía no tiene una constancia visible.')
        else setError(failure)
      }
    } finally {
      controller.current = null
      if (!abort.signal.aborted) setBusy(false)
    }
  }

  const visible = queue.isSuccess && !queue.isFetching ? queue.data.candidates : []
  const readyToApprove = visible.filter(item => item.status === 'pending_review' && item.errors.length === 0 &&
    item.duplicateEvidence.length === 0 && item.proposal.identityVerified &&
    (item.proposal.productType !== 'medicine' || item.proposal.clinicalDataVerified))
  const readyToPublish = visible.filter(item => item.status === 'approved' && item.approvedVersion !== null)

  function showBatch(mode: OfficialBatchIntent['mode']) {
    const candidates = mode === 'approve' ? readyToApprove : readyToPublish
    setBulkReason('')
    setBulkDialog({ mode, items: candidates.map(item => ({ candidateId: item.id, version: mode === 'approve' ? item.version : item.approvedVersion! })) })
  }

  function clearBulk() {
    sessionStorage.removeItem(bulkKey)
    setBulkIntent(null)
    setVerifiedBulk(null)
  }

  async function sendBatch(intent: OfficialBatchIntent) {
    if (locked || controller.current) return
    try { sessionStorage.setItem(bulkKey, JSON.stringify(intent)) }
    catch { setNotice('El navegador no pudo conservar la selección. No se envió la operación.'); return }
    setBulkDialog(null)
    setVerifiedBulk(null)
    setBulkIntent(intent)
    await run(async signal => {
      const results = await api.decideBatch(intent, bulkReason.trim(), signal)
      signal.throwIfAborted()
      if (results.length !== intent.items.length || results.some((row, index) => row.candidateId !== intent.items[index]?.candidateId ||
        row.code === 'official_catalog.curation_persistence_failed' || row.code === 'official_catalog.curation_failure_audit_unavailable'))
        return 'Parte de la selección requiere conciliación. Consulta las mismas revisiones.'
      clearBulk()
      const confirmed = results.filter(row => row.confirmed).length
      return `Revisiones confirmadas: ${confirmed} de ${intent.items.length}. Las restantes requieren revisión individual.`
    }, undefined, 'bulk')
  }

  async function consultBulk() {
    if (!bulkIntent || controller.current || denied || disabled || !access) return
    const abort = new AbortController()
    controller.current = abort
    setBusy(true); setError(null); setVerifiedBulk(null)
    try {
      const observed = await api.observeBatch(bulkIntent, abort.signal)
      if (abort.signal.aborted) return
      const reconciled = bulkIntent.items.filter(item => observed.some(row => row.candidateId === item.candidateId &&
        (bulkIntent.mode === 'approve' ? row.approvedVersion === item.version + 1 || row.publishedVersion === item.version + 1
          : row.publishedVersion === item.version))).length
      const unchanged = bulkIntent.items.filter(item => observed.some(row => row.candidateId === item.candidateId && row.version === item.version &&
        (bulkIntent.mode === 'approve' ? row.status === 'pending_review' : row.status === 'approved'))).length
      if (reconciled === bulkIntent.items.length) clearBulk()
      else if (observed.length === bulkIntent.items.length && bulkIntent.items.every(item => observed.filter(row => row.candidateId === item.candidateId).length === 1))
        setVerifiedBulk({ confirmed: reconciled, unchanged })
      await client.invalidateQueries({ queryKey: [...key, 'candidates'] })
      setNotice(`Revisiones verificadas: ${reconciled} de ${bulkIntent.items.length}.`)
    } catch (failure) {
      if (!abort.signal.aborted) setError(failure)
    } finally {
      controller.current = null
      if (!abort.signal.aborted) setBusy(false)
    }
  }

  return <DataSection tabs={<h2>Actualización del catálogo oficial</h2>}>
    {capability.isPending && <p role="status">Verificando fuentes y permisos…</p>}
    {denied && <Notice tone="warning">El catálogo oficial requiere activación y autorización específica de plataforma.</Notice>}
    {capability.isError && !denied && <ApiErrorState error={capability.error} retry={() => void capability.refetch()} />}
    {error != null && !denied && <ApiErrorState error={error} />}
    {notice && <p role="status">{notice}</p>}
    {access && !denied && <>
      {!access.inputs.length && <Notice tone="warning">Aún no hay una fuente y versión aprobadas para cargar.</Notice>}
      {access.inputs.length > 0 && <form className="operation-body" onSubmit={event => {
        event.preventDefault()
        if (!selectedInput || !file || stagePending) return
        void run(async signal => { const result = await api.stage(selectedInput, file, signal); signal.throwIfAborted(); setBatchId(result.id); setRowOffset(0); setStagePending(result.status === 'processing') }, undefined, 'stage')
      }}>
        <label>Fuente y versión aprobadas<select value={choice} disabled={locked || stagePending} onChange={event => { setChoice(Number(event.target.value)); setFile(null); setBatchId(''); setBaseline('') }}>
          {access.inputs.map((input, index) => <option key={input.source.code + '/' + input.version} value={index}>{input.source.institution} · {input.version}</option>)}
        </select></label>
        {selectedInput && <dl className="data-summary"><div><dt>Referencia oficial</dt><dd>{selectedInput.source.officialReference}</dd></div>
          <div><dt>Permiso de reutilización</dt><dd>{selectedInput.source.reuseAuthorization}</dd></div>
          <div><dt>Cobertura</dt><dd>{selectedInput.source.coverage}</dd></div></dl>}
        {access.canImport && selectedInput && <label>{selectedInput.originalWorkbookSha256 ? 'Archivo XLSX original aprobado' : 'Archivo CSV aprobado'}
          <input key={selectedInput.version + selectedInput.source.code} type="file" accept={selectedInput.originalWorkbookSha256 ? '.xlsx' : '.csv,text/csv'}
            disabled={locked} onChange={e => setFile(e.target.files?.[0] ?? null)} required />
        </label>}
        {access.canImport && <Button type="submit" pending={busy} disabled={locked || stagePending || !file || !selectedInput}>Validar archivo</Button>}
        <Button variant="quiet" disabled={locked || !selectedInput} onClick={() => void consultStage()}>Consultar estado de esta versión</Button>
      </form>}
      {rows.isError && <ApiErrorState error={rows.error} retry={() => void rows.refetch()} />}
      {observedBatch && <section className="operation-body" aria-label="Resultado de validación">
        <h3>{observedBatch.batch.sourceCode} · {observedBatch.batch.sourceVersion}</h3>
        <p>{states[observedBatch.batch.status] ?? observedBatch.batch.status} · {observedBatch.batch.validRows} válidos · {observedBatch.batch.invalidRows} inválidos · {observedBatch.batch.duplicateRows} con coincidencias</p>
        {canCompare && <>
          <SelectField label="Comparar con otra versión validada" value={baseline} onChange={event => setBaseline(event.target.value)}>
            <option value="">Carga inicial</option>
            {access.inputs.filter(input => input.source.code === selectedInput?.source.code && input.version !== selectedInput.version)
              .map(input => <option key={input.version} value={input.version}>{input.version}</option>)}
          </SelectField>
          {comparison.isFetching && <p role="status">Comparando versiones…</p>}
          {comparison.isError && <ApiErrorState error={comparison.error} title="No pudimos comparar las versiones" />}
          {comparison.isSuccess && <MetricGrid compact metrics={([
            ['Altas propuestas', comparison.data.added], ['Filas con cambios', comparison.data.changed],
            ['Filas iguales', comparison.data.unchanged], ['Excepciones de validación', comparison.data.exceptions],
          ] as const).map(([label, value]) => [label, String(value)])} />}
        </>}
        <DataTable label="Filas oficiales"><thead><tr>
          <th scope="col">Fila original</th><th scope="col">Validación</th><th scope="col">Curación</th>
        </tr></thead><tbody>{observedBatch.rows.map(row => <tr key={row.id}>
          <td>{row.rawFields ?? row.rowNumber} · {row.originalName} {row.originalRegistration}</td>
          <td>{[row.validationStatus, ...row.validationErrorCodes, ...row.duplicateSignals].join(' · ')}</td>
          <td>{access.canReview && observedBatch.batch.status === 'staged' && <Button variant="secondary" disabled={locked}
            onClick={() => void run(async signal => { const saved = await api.prepare(row.id, signal); signal.throwIfAborted(); setQueueOffset(0); setSelectedId(saved.id) })}>Preparar revisión</Button>}</td>
        </tr>)}</tbody></DataTable>
        <PageControls size={25} offset={rowOffset} count={observedBatch.hasMore ? 25 : 0} busy={locked || rows.isFetching} change={setRowOffset} />
      </section>}
      {(access.canReview || access.canPublish) && <section className="operation-body" aria-label="Candidatos oficiales">
        <h3>Candidatos oficiales</h3>
        {bulkIntent && <Notice tone="warning">Hay una selección pendiente de conciliar.
          <Button variant="secondary" disabled={busy} onClick={() => void consultBulk()}>Consultar las revisiones originales</Button>
          {verifiedBulk && <>
            <p>{verifiedBulk.confirmed} confirmadas, {verifiedBulk.unchanged} conservan la revisión anterior y {bulkIntent.items.length - verifiedBulk.confirmed - verifiedBulk.unchanged} cambiaron y requieren revisión.</p>
            <Button variant="secondary" disabled={busy} onClick={clearBulk}>Cerrar conciliación con los estados consultados</Button>
          </>}
        </Notice>}
        <div className="operation-actions">
          {access.canReview && readyToApprove.length > 0 && <Button variant="secondary" disabled={locked} onClick={() => showBatch('approve')}>Aprobar {readyToApprove.length} revisiones verificadas</Button>}
          {access.canPublish && readyToPublish.length > 0 && <Button variant="secondary" disabled={locked} onClick={() => showBatch('publish')}>Publicar {readyToPublish.length} revisiones aprobadas</Button>}
        </div>
        <ConfirmDialog open={bulkDialog !== null} title={bulkDialog?.mode === 'approve' ? 'Aprobar revisiones verificadas' : 'Publicar revisiones aprobadas'}
          confirmLabel={bulkDialog?.mode === 'approve' ? 'Aprobar selección' : 'Publicar selección'} disabled={locked || bulkDialog?.mode === 'approve' && !bulkReason.trim()}
          onClose={() => setBulkDialog(null)} onConfirm={() => { if (bulkDialog) void sendBatch(bulkDialog) }}>
          <p>{bulkDialog?.items.length} revisiones de la página actual.</p>
          {bulkDialog?.mode === 'approve' && <TextField label="Motivo de aprobación" value={bulkReason} maxLength={512} onChange={event => setBulkReason(event.target.value)} />}
        </ConfirmDialog>
        {queue.isFetching && <p role="status">Consultando candidatos…</p>}
        {queue.isError && <ApiErrorState error={queue.error} retry={() => void queue.refetch()} />}
        {pending && <Button variant="secondary" disabled={busy || detail.isFetching} onClick={() => void detail.refetch().then(result => {
          if (!result.isSuccess || result.data.curation.id !== pending.id) return
          if (result.data.curation.version <= pending.version) {
            setNotice('El candidato conserva la versión anterior. La decisión sigue pendiente de verificar.')
            return
          }
          setPending(null)
          setError(null)
          setNotice('Consulta el historial de la versión actual antes de continuar.')
        })}>Consultar candidato original</Button>}
        {queue.isSuccess && queue.data.candidates.length === 0 && <p>No hay candidatos en esta página.</p>}
        {queue.isSuccess && queue.data.candidates.map(item => <Button key={item.id} variant="quiet" aria-pressed={item.id === selectedId}
          disabled={busy || Boolean(pending)} onClick={() => { setSelectedId(item.id); setConfirming(false) }}>{item.proposal.name} · {states[item.status] ?? item.status}</Button>)}
        <PageControls size={25} offset={queueOffset} count={queue.data?.hasMore ? 25 : 0} busy={busy || queue.isFetching || Boolean(pending)}
          change={value => { setQueueOffset(value); setSelectedId(''); setConfirming(false) }} />
        {detail.isFetching && <p role="status">Consultando el registro seleccionado…</p>}
        {detail.isError && <ApiErrorState error={detail.error} retry={() => void detail.refetch()} />}
        {detail.isSuccess && selected && <div className="operation-body">
          <h4>{selected.proposal.name}</h4>
          <p>{selected.proposal.laboratory} · {selected.proposal.registration ?? 'Registro no documentado'} · {selected.proposal.presentation}</p>
          {selected.errors.length > 0 && <Notice tone="warning">{selected.errors.join(' · ')}</Notice>}
          {selected.duplicateEvidence.length > 0 && <ul>{selected.duplicateEvidence.map((item, index) => <li key={item.globalProductId + '/' + index}>{item.name} · {item.kind}</li>)}</ul>}
          <details><summary>Fuente e historial de decisiones</summary>
            <p>{detail.data.batch.sourceCode} · versión {detail.data.batch.sourceVersion}</p>
            {detail.data.publication && <p>Versión publicada {detail.data.publication.approvedVersion} · <DateText value={detail.data.publication.publishedAtUtc} /></p>}
            {detail.data.decisions.length > 0 && <ul>{detail.data.decisions.map(decision => <li key={decision.id}>
              Versión {decision.version} · {decision.action} · <DateText value={decision.atUtc} /> · {decision.reason}
            </li>)}</ul>}
            {detail.data.hasMoreDecisions && <p>Se muestra un resumen del historial.</p>}
          </details>
          {access.canReview && selected.status !== 'published' && selected.status !== 'rejected' &&
            <OfficialCatalogReview key={selected.id + '/' + selected.version} candidate={selected} categories={categories} busy={locked || detail.isFetching}
              review={review => void run(async signal => { await api.review(selected.id, review, signal) }, selected)} />}
          {access.canPublish && selected.status === 'approved' && selected.approvedVersion !== null && <>
            <Button disabled={locked || detail.isFetching} onClick={() => setConfirming(true)}>Publicar versión aprobada</Button>
            <ConfirmDialog open={confirming} title="Publicar registro oficial" confirmLabel="Publicar versión aprobada"
              disabled={locked || detail.isFetching} onClose={() => setConfirming(false)} onConfirm={() => {
                setConfirming(false)
                if (selected.approvedVersion !== null) void run(async signal => { await api.publish(selected.id, selected.approvedVersion!, signal) }, selected)
              }}><p>{selected.proposal.name} · revisión {selected.approvedVersion}</p></ConfirmDialog>
          </>}
        </div>}
      </section>}
    </>}
  </DataSection>
}
