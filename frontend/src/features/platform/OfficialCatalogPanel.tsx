import { useEffect, useRef, useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState } from '../access'
import { ApiError } from '../../shared/api/http'
import type { HttpClient } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog'
import { DateText } from '../../shared/ui/DateText'
import { DataSection } from '../../shared/ui/DataSection'
import { PageControls } from '../../shared/ui/PageControls'
import { Notice } from '../../shared/ui/Notice'
import { officialCatalogApi } from './officialCatalogApi'
import { OfficialCatalogReview } from './OfficialCatalogReview'

const unavailable = (error: unknown) => error instanceof ApiError && [401, 403, 404].includes(error.status)
const states: Record<string, string> = { pending_review: 'Pendiente de revisión', needs_correction: 'Requiere corrección',
  approved: 'Aprobado', rejected: 'Rechazado', published: 'Publicado', staged: 'Validado', processing: 'Procesando', failed: 'Fallido' }
type Props = { http: HttpClient; identity: string; disabled: boolean
  categories: readonly { id: string; name: string; isActive: boolean }[] }

export function OfficialCatalogPanel(props: Props) {
  const [open, setOpen] = useState(false)
  return open ? <OfficialCatalogWorkspace {...props} /> :
    <Button variant="secondary" disabled={props.disabled} onClick={() => setOpen(true)}>Consultar catálogo oficial</Button>
}

type PendingDecision = { id: string; version: number }

function OfficialCatalogWorkspace({ http, identity, categories, disabled }: Props) {
  const api = officialCatalogApi(http)
  const client = useQueryClient()
  const key = ['official-catalog', identity]
  const capability = useQuery({ queryKey: [...key, 'sources'], queryFn: ({ signal }) => api.scopes(signal), retry: false })
  const access = capability.isSuccess && !disabled ? capability.data : undefined
  const [choice, setChoice] = useState(0)
  const [file, setFile] = useState<File | null>(null)
  const [batchId, setBatchId] = useState('')
  const [rowOffset, setRowOffset] = useState(0)
  const [queueOffset, setQueueOffset] = useState(0)
  const [selectedId, setSelectedId] = useState('')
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
  const denied = [error, queue.error, rows.error, capability.error, detail.error].some(unavailable)
  const observedBatch = rows.isSuccess ? rows.data : undefined
  const selected = detail.isSuccess ? detail.data.curation : undefined
  const selectedInput = access?.inputs[choice]
  const locked = busy || disabled || denied || !access || Boolean(pending)

  async function run(action: (signal: AbortSignal) => Promise<void>, original?: PendingDecision) {
    if (locked || controller.current) return
    const abort = new AbortController()
    controller.current = abort
    setBusy(true)
    setError(null)
    setNotice('')
    try {
      await action(abort.signal)
      if (abort.signal.aborted) return
      await client.invalidateQueries({ queryKey: [...key, 'candidates'] })
      if (original) await client.invalidateQueries({ queryKey: [...key, 'candidate', original.id] })
      setNotice('El servidor confirmó la operación.')
    } catch (failure) {
      if (!abort.signal.aborted) {
        setError(failure)
        if (failure instanceof ApiError && failure.outcomeUnknown) {
          setPending(original ?? null)
          setNotice(original ? 'Consulta el candidato original antes de registrar otra decisión.'
            : 'Presenta la misma fuente y versión aprobadas o la misma fila para recuperar su resultado.')
        }
        if (failure instanceof ApiError && failure.status === 409 && original)
          await client.invalidateQueries({ queryKey: [...key, 'candidate', original.id] })
      }
    } finally {
      controller.current = null
      if (!abort.signal.aborted) setBusy(false)
    }
  }

  return <DataSection tabs={<h2>Catálogo oficial</h2>}>
    {capability.isPending && <p role="status">Verificando fuentes y permisos…</p>}
    {denied && <Notice tone="warning">El catálogo oficial requiere activación y autorización específica de plataforma.</Notice>}
    {capability.isError && !denied && <ApiErrorState error={capability.error} retry={() => void capability.refetch()} />}
    {error != null && !denied && <ApiErrorState error={error} />}
    {notice && <p role="status">{notice}</p>}
    {access && !denied && <>
      {access.canImport && !access.inputs.length && <Notice tone="warning">Aún no hay una fuente y versión aprobadas para cargar.</Notice>}
      {access.canImport && access.inputs.length > 0 && <form className="operation-body" onSubmit={event => {
        event.preventDefault()
        if (!selectedInput || !file) return
        void run(async signal => { const result = await api.stage(selectedInput, file, signal); signal.throwIfAborted(); setBatchId(result.id); setRowOffset(0) })
      }}>
        <label>Fuente y versión aprobadas<select value={choice} disabled={locked} onChange={event => setChoice(Number(event.target.value))}>
          {access.inputs.map((input, index) => <option key={input.source.code + '/' + input.version} value={index}>{input.source.institution} · {input.version}</option>)}
        </select></label>
        {selectedInput && <dl className="data-summary"><div><dt>Referencia oficial</dt><dd>{selectedInput.source.officialReference}</dd></div>
          <div><dt>Permiso de reutilización</dt><dd>{selectedInput.source.reuseAuthorization}</dd></div>
          <div><dt>Cobertura</dt><dd>{selectedInput.source.coverage}</dd></div></dl>}
        <label>Archivo CSV aprobado<input type="file" accept=".csv,text/csv" disabled={locked} onChange={e => setFile(e.target.files?.[0] ?? null)} required /></label>
        <Button type="submit" pending={busy} disabled={locked || !file || !selectedInput}>Validar archivo</Button>
      </form>}
      {rows.isError && <ApiErrorState error={rows.error} retry={() => void rows.refetch()} />}
      {observedBatch && <section className="operation-body" aria-label="Resultado de validación">
        <h3>{observedBatch.batch.sourceCode} · {observedBatch.batch.sourceVersion}</h3>
        <p>{states[observedBatch.batch.status] ?? observedBatch.batch.status} · {observedBatch.batch.validRows} válidos · {observedBatch.batch.invalidRows} inválidos · {observedBatch.batch.duplicateRows} con coincidencias</p>
        <DataTable label="Filas oficiales"><thead><tr>
          <th scope="col">Fila original</th><th scope="col">Validación</th><th scope="col">Curación</th>
        </tr></thead><tbody>{observedBatch.rows.map(row => <tr key={row.id}>
          <td>{row.rowNumber} · {row.originalName} {row.originalRegistration}</td>
          <td>{[row.validationStatus, ...row.validationErrorCodes, ...row.duplicateSignals].join(' · ')}</td>
          <td>{access.canReview && observedBatch.batch.status === 'staged' && <Button variant="secondary" disabled={locked}
            onClick={() => void run(async signal => { const saved = await api.prepare(row.id, signal); signal.throwIfAborted(); setQueueOffset(0); setSelectedId(saved.id) })}>Preparar revisión</Button>}</td>
        </tr>)}</tbody></DataTable>
        <PageControls size={25} offset={rowOffset} count={observedBatch.hasMore ? 25 : 0} busy={locked || rows.isFetching} change={setRowOffset} />
      </section>}
      {(access.canReview || access.canPublish) && <section className="operation-body" aria-label="Candidatos oficiales">
        <h3>Candidatos oficiales</h3>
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
