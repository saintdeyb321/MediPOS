import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { useEffect, useId, useRef, useState } from 'react'
import { FileSpreadsheet } from 'lucide-react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState } from '../access'
import { uuid, uint } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import type { HttpClient } from '../../shared/api/http'
import { globalCatalogPublished } from '../../shared/api/globalCatalogFreshness'
import { Button } from '../../shared/ui/Button'
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog'
import { DateText } from '../../shared/ui/DateText'
import { HelpPopover } from '../../shared/ui/HelpPopover'
import { EditorLayout } from '../../shared/ui/EditorLayout'
import { FormFooter, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { Modal } from '../../shared/ui/Modal'
import { PageControls } from '../../shared/ui/PageControls'
import { MetricGrid } from '../../shared/ui/MetricCard'
import { Steps } from '../../shared/ui/Steps'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Notice } from '../../shared/ui/Notice'
import { officialCatalogApi } from './officialCatalogApi'
import type { OfficialBatchIntent, OfficialRefreshDecision } from './officialCatalogApi'
import { OfficialCatalogReview } from './OfficialCatalogReview'
import { OfficialRefreshControls } from './OfficialRefreshControls'

const unavailable = (error: unknown) => error instanceof ApiError && [401, 403, 404].includes(error.status)
const importSteps = ['Archivo', 'Revisar', 'Publicar'] as const
const states: Record<string, string> = { pending_review: 'Pendiente de revisión', needs_correction: 'Requiere corrección',
  approved: 'Aprobado', rejected: 'Rechazado', published: 'Publicado', staged: 'Validado', processing: 'Procesando', failed: 'Fallido' }
type Props = { http: HttpClient; identity: string; admitted: boolean; disabled: boolean
  categories: readonly { id: string; name: string; isActive: boolean }[] }

export function OfficialCatalogPanel(props: Props) {
  const api = officialCatalogApi(props.http)
  const key = ['official-catalog', props.identity]
  const capability = useQuery({ queryKey: [...key, 'sources'], queryFn: ({ signal }) => api.scopes(signal),
    enabled: props.admitted, retry: false, staleTime: 60_000, refetchOnWindowFocus: true })
  const access = props.admitted && capability.isSuccess ? capability.data : undefined
  const inputs = access?.inputs.filter(input => Boolean(input.originalWorkbookSha256) && !input.source.code.startsWith('dev_simulation_')) ?? []
  const publications = useQuery({ queryKey: [...key, 'publications'], queryFn: ({ signal }) => api.publications(signal),
    enabled: Boolean(access), retry: false, staleTime: 60_000, refetchOnWindowFocus: true })
  const [open, setOpen] = useState(false)
  const [opened, setOpened] = useState(false)
  const [history, setHistory] = useState(false)
  const latest = publications.isSuccess ? publications.data[0] : undefined
  const title = access?.canImport ? 'Importar catálogo' : 'Revisión y publicación'
  if (!props.admitted) return null
  if (!access) {
    if (capability.error instanceof ApiError && capability.error.status === 404)
      return <Notice>La importación oficial está desactivada en el servidor.</Notice>
    if (capability.isError) return <ApiErrorState error={capability.error} title="No pudimos verificar los permisos del catálogo" retry={() => void capability.refetch()} />
    return null
  }
  return <>
    {publications.isError && <ApiErrorState error={publications.error} title="No pudimos consultar las publicaciones" retry={() => void publications.refetch()} />}
    {latest && <Button variant="quiet" onClick={() => setHistory(true)}>Versiones publicadas</Button>}
    {publications.isSuccess && inputs.length === 0 && (access.canImport || access.canReview || access.canPublish) &&
      <Notice>Falta una versión XLSX autorizada para el catálogo oficial.</Notice>}
    {publications.isSuccess && inputs.length > 0 && (access.canImport || access.canReview || access.canPublish) &&
      <Button variant="secondary" disabled={props.disabled} onClick={() => { setOpened(true); setOpen(true) }}>{title}</Button>}
    {opened && <OfficialCatalogWorkspace {...props} access={{ ...access, inputs }} open={open} title={title} close={() => setOpen(false)} />}
    <Modal open={history} title="Versiones publicadas" onClose={() => setHistory(false)}>
      <ul>{publications.data?.map(version => <li key={version.sourceCode + '/' + version.sourceVersion}>
        {version.sourceCode} · {version.sourceVersion} · <DateText value={version.publishedAtUtc} />
      </li>)}</ul>
    </Modal>
  </>
}

type PendingDecision = { id: string; version: number; surface?: "refresh" }
function readPendingDecision(key: string): PendingDecision | null {
  try {
    const raw = JSON.parse(sessionStorage.getItem(key) ?? 'null') as PendingDecision | null
    return raw ? { id: uuid(raw.id), version: uint(raw.version), ...(raw.surface === 'refresh' ? { surface: 'refresh' } : {}) } : null
  } catch { return null }
}

function readBulkIntent(key: string): OfficialBatchIntent | null {
  try {
    const raw = JSON.parse(sessionStorage.getItem(key) ?? 'null') as OfficialBatchIntent | null
    if (!raw || !['approve', 'publish'].includes(raw.mode) || !Array.isArray(raw.items) || raw.items.length < 1 || raw.items.length > 25) return null
    return { mode: raw.mode, items: raw.items.map(({ candidateId, version }) => ({ candidateId: uuid(candidateId), version: uint(version) })) }
  } catch { return null }
}

function OfficialCatalogWorkspace({ http, identity, categories, disabled, access, open, title, close }: Props & {
  access: Awaited<ReturnType<ReturnType<typeof officialCatalogApi>['scopes']>>
  open: boolean; title: string; close: () => void
}) {
  const uploadForm = useId()
  const api = officialCatalogApi(http)
  const client = useQueryClient()
  const key = ['official-catalog', identity]
  const [pane, setPane] = useState<'review' | 'rows' | 'exceptions'>('review')
  const [choice, setChoice] = useState(0)
  const [file, setFile] = useState<File | null>(null)
  const [baseline, setBaseline] = useState('')
  const [stagePending, setStagePending] = useState(false)
  const [readBatchId, setBatchId] = useState('')
  const [rowOffset, setRowOffset] = useState(0)
  const [queueOffset, setQueueOffset] = useState(0)
  const [queueMode, setQueueMode] = useState<'ready' | 'approved' | ''>(access.canReview ? 'ready' : 'approved')
  const decisionKey = 'medipos:official-decision:' + identity
  const [pending, setPending] = useState(() => readPendingDecision(decisionKey))
  const [selectedId, setSelectedId] = useState(pending?.id ?? '')
  const bulkKey = 'medipos:official-bulk:' + identity
  const [bulkIntent, setBulkIntent] = useState(() => readBulkIntent(bulkKey))
  const [verifiedBulk, setVerifiedBulk] = useState<{ confirmed: number; unchanged: number } | null>(null)
  const [bulkDialog, setBulkDialog] = useState<OfficialBatchIntent | null>(null)
  const [bulkReason, setBulkReason] = useState('')
  const [confirming, setConfirming] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  const [publishedNames, setPublishedNames] = useState<string[]>([])
  const [confirmReference, setConfirmReference] = useState(false)
  const [referenceProgress, setReferenceProgress] = useState('')
  const [referenceComplete, setReferenceComplete] = useState(false)
  const controller = useRef<AbortController | null>(null)
  useEffect(() => () => controller.current?.abort(), [])

  const selectedInput = access.inputs[choice]
  const receiptKey = [...key, 'stage-receipt', selectedInput?.source.code, selectedInput?.version]
  const missingReceipt = (failure: unknown) => failure instanceof ApiError && failure.status === 404 && failure.code === 'official_catalog.batch_not_found'
  const receipt = useQuery({ queryKey: receiptKey, queryFn: ({ signal }) => api.importBySource(selectedInput!, signal),
    enabled: Boolean(open && selectedInput?.devReferenceOnly), retry: false, refetchOnWindowFocus: false,
    refetchInterval: ({ state }) => !open ? false :
      state.data?.status === 'processing' || stagePending && missingReceipt(state.error) && state.errorUpdateCount < 4 ? 5_000 : false })
  const devStage = selectedInput?.devReferenceOnly ? receipt.data : undefined
  const recoveringStage = selectedInput?.devReferenceOnly
    ? devStage?.status === 'processing' || stagePending && !devStage && (!missingReceipt(receipt.error) || receipt.errorUpdateCount < 4)
    : stagePending
  const batchId = selectedInput?.devReferenceOnly ? devStage?.status === 'staged' ? devStage.id : '' : readBatchId
  const rows = useQuery({ queryKey: [...key, 'batch', batchId, rowOffset, pane === 'exceptions'],
    queryFn: ({ signal }) => api.rows(batchId, rowOffset, pane === 'exceptions', signal), enabled: Boolean(open && batchId), retry: false })
  const queue = useQuery({ queryKey: [...key, 'candidates', batchId, queueMode, queueOffset],
    queryFn: ({ signal }) => api.candidates(batchId, queueOffset, queueMode, signal), enabled: Boolean(open && batchId && (access.canReview || access.canPublish)), retry: false })
  const detail = useQuery({ queryKey: [...key, 'candidate', selectedId],
    queryFn: ({ signal }) => api.candidate(selectedId, signal), enabled: Boolean(open && selectedId && (access.canReview || access.canPublish)), retry: false })
  const readDenied = [error, queue.error, rows.error, detail.error].some(unavailable)
  const observedBatch = rows.isSuccess ? rows.data : undefined
  const selected = detail.isSuccess ? detail.data.curation : undefined
  const canHaveRefresh = selected?.duplicateEvidence.some(item => item.kind === 'official_identity') || pending?.surface === 'refresh'
  const refresh = useQuery({ queryKey: [...key, 'refresh', selectedId], queryFn: ({ signal }) => api.refreshTarget(selectedId, signal),
    enabled: Boolean(open && selectedId && canHaveRefresh && (access.canReview || access.canPublish)), retry: false, refetchOnWindowFocus: false })
  const target = refresh.isSuccess ? refresh.data.target : null
  const canCompare = Boolean(selectedInput && observedBatch?.batch.status === 'staged' &&
    observedBatch.batch.sourceCode === selectedInput.source.code && observedBatch.batch.sourceVersion === selectedInput.version)
  const comparison = useQuery({ queryKey: [...key, 'compare', selectedInput?.source.code, selectedInput?.version, baseline],
    enabled: open && canCompare && !readDenied, queryFn: ({ signal }) => api.compare(selectedInput!, baseline, signal), retry: false, refetchOnWindowFocus: false })
  const denied = readDenied || comparison.error instanceof ApiError && [401, 403].includes(comparison.error.status)
  const locked = busy || disabled || denied || !access || Boolean(pending || bulkIntent)

  function clearDecision() {
    sessionStorage.removeItem(decisionKey)
    setPending(null)
  }

  function publishedReferences(names: string[]) {
    setPublishedNames(names)
    void globalCatalogPublished(client)
  }

  async function run(action: (signal: AbortSignal) => Promise<string | void>, original?: PendingDecision, kind?: 'stage' | 'bulk') {
    if (locked || controller.current) return
    if (original) {
      try { sessionStorage.setItem(decisionKey, JSON.stringify({ id: original.id, version: original.version, surface: original.surface })) }
      catch { setNotice('El navegador no pudo conservar la revisión. No se envió la decisión.'); return }
    }
    const abort = new AbortController()
    controller.current = abort
    setBusy(true)
    setError(null)
    setNotice('')
    try {
      const message = await action(abort.signal)
      if (abort.signal.aborted) return
      if (original) clearDecision()
      await client.invalidateQueries({ queryKey: [...key, 'candidates'] })
      if (original) await client.invalidateQueries({ queryKey: [...key, original.surface ?? 'candidate', original.id] })
      setNotice(message ?? 'El servidor confirmó la operación.')
    } catch (failure) {
      if (!abort.signal.aborted) {
        setError(kind === 'stage' && selectedInput?.devReferenceOnly && failure instanceof ApiError && failure.outcomeUnknown ? null : failure)
        if (failure instanceof ApiError && failure.outcomeUnknown) {
          if (kind === 'stage') {
            setStagePending(true)
            if (selectedInput?.devReferenceOnly) void client.resetQueries({ queryKey: receiptKey, exact: true })
          }
          if (original) setPending({ id: original.id, version: original.version, surface: original.surface })
          setNotice(original ? 'Consulta el candidato original antes de registrar otra decisión.'
            : kind === 'stage' ? selectedInput?.devReferenceOnly ? '' : 'Consulta el estado de esta versión para recuperar la carga original.' : kind === 'bulk' ? 'Consulta la selección original antes de continuar.' : 'Consulta de nuevo la fila original.')
        } else if (original && failure instanceof ApiError) {
          clearDecision()
        } else if (original) {
          setPending({ id: original.id, version: original.version, surface: original.surface })
        }
        if (failure instanceof ApiError && failure.status === 409 && original)
          await client.invalidateQueries({ queryKey: [...key, original.surface ?? 'candidate', original.id] })
      }
    } finally {
      controller.current = null
      if (!abort.signal.aborted) setBusy(false)
    }
  }

  async function consultDecision() {
    if (!pending || busy || detail.isFetching || refresh.isFetching) return
    const original = pending
    const observation = original.surface === 'refresh'
      ? await refresh.refetch().then(result => result.isSuccess ? result.data.target?.refresh : undefined)
      : await detail.refetch().then(result => result.isSuccess && result.data.curation.id === original.id ? result.data.curation : undefined)
    if (!observation || observation.version <= original.version) {
      setNotice('Todavía no hay una revisión posterior verificable. La decisión sigue pendiente.')
      return
    }
    clearDecision()
    if (observation.status === 'published' || observation.status === 'applied') publishedReferences(selected ? [selected.proposal.name] : [])
    setError(null)
    setNotice('Se verificó una revisión posterior. Consulta su estado antes de continuar.')
  }

  function refreshDecision(decision: 'prepare' | 'apply' | OfficialRefreshDecision) {
    if (!selected || !target || target.blockCode || refresh.isFetching || detail.isFetching) return
    const current = target.refresh
    const marker = { id: selected.id, version: current?.version ?? 0, surface: 'refresh' } as const
    if (decision === 'prepare' && !current && access.canReview) {
      void run(async signal => { await api.prepareRefresh(selected.id, target, signal) }, marker)
    } else if (decision === 'apply' && current?.approvedVersion != null && access.canPublish) {
      void run(async signal => {
        await api.applyRefresh(current.id, current.approvedVersion!, signal)
        signal.throwIfAborted()
        publishedReferences([selected.proposal.name])
      }, marker)
    } else if (typeof decision === 'object' && current && access.canReview) {
      void run(async signal => { await api.reviewRefresh(current.id, current.version, decision, signal) }, marker)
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
      setBatchId(result.id); setRowOffset(0); setQueueOffset(0)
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
  const readyToPrepare = pane !== 'exceptions' && !rows.isFetching && observedBatch?.batch.status === 'staged'
    ? observedBatch.rows.filter(row => row.validationStatus === 'valid' && row.duplicateSignals.length === 0)
    : []
  const readyToPublish = visible.filter(item => item.status === 'approved' && item.approvedVersion !== null)
  const staged = observedBatch?.batch.status === 'staged'
  const devReference = staged && selectedInput?.devReferenceOnly && access.canImport && access.canReview && access.canPublish
  const stage = confirmReference || selected?.status === 'approved' || selected?.status === 'published' || staged && queueMode === 'approved' || bulkIntent?.mode === 'publish'
    ? 2 : staged || selected || pending || bulkIntent ? 1 : 0

  async function publishReference(signal: AbortSignal) {
    if (!devReference || !observedBatch) return
    const batch = observedBatch.batch
    const cursorKey = `medipos:official-dev-reference:${identity}/${batch.id}`
    const saved = sessionStorage.getItem(cursorKey)
    let offset: number | null = saved === null ? 0 : Number(saved)
    if (!Number.isInteger(offset) || offset < 0 || offset > batch.totalRows) throw new Error('Cursor de publicación inválido')
    let available = 0; let exceptions = 0
    while (offset !== null) {
      sessionStorage.setItem(cursorKey, String(offset))
      try {
        const page = await api.processDevReferencePage(batch.id, offset, signal)
        signal.throwIfAborted()
        available += page.published + page.previouslyPublished
        exceptions += page.exceptions
        offset = page.nextOffset
        setReferenceProgress(`${offset ?? batch.totalRows} de ${batch.totalRows} filas recorridas. ${available} publicadas y ${exceptions} excepciones en esta ejecución.`)
      } catch (error) {
        if (!(error instanceof ApiError) || error.code !== 'platform.rate_limited' || !error.retryAfterSeconds || error.retryAfterSeconds > 60) throw error
        setReferenceProgress('Límite de plataforma alcanzado. Continuará cuando se libere el cupo.')
        await new Promise<void>((resolve, reject) => {
          const timer = window.setTimeout(() => { signal.removeEventListener('abort', stop); resolve() }, error.retryAfterSeconds! * 1000)
          function stop() { window.clearTimeout(timer); reject(signal.reason) }
          signal.addEventListener('abort', stop, { once: true })
          if (signal.aborted) stop()
        })
      }
    }
    sessionStorage.removeItem(cursorKey)
    setReferenceComplete(true)
    return 'Recorrido referencial DEV completado. Las excepciones permanecen en revisión.'
  }

  function resetFileSelection() {
    setFile(null); setBatchId(''); setBaseline(''); setSelectedId(''); setQueueOffset(0); setRowOffset(0)
    setStagePending(false)
    setPane('review'); setQueueMode(access.canReview ? 'ready' : 'approved'); setConfirming(false); setNotice(''); setError(null); setPublishedNames([])
    setConfirmReference(false); setReferenceProgress(''); setReferenceComplete(false)
  }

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
      if (results.length !== intent.items.length || results.some((row, index) => row.candidateId !== intent.items[index]?.candidateId))
        return 'Parte de la selección requiere conciliación. Consulta las mismas revisiones.'
      const confirmed = results.filter(row => row.confirmed).length
      if (intent.mode === 'publish' && confirmed > 0) publishedReferences(readyToPublish
        .filter(candidate => results.some(row => row.candidateId === candidate.id && row.confirmed)).map(candidate => candidate.proposal.name))
      if (results.some(row => row.code === 'official_catalog.curation_persistence_failed' || row.code === 'official_catalog.curation_failure_audit_unavailable'))
        return 'Parte de la selección requiere conciliación. Consulta las mismas revisiones.'
      clearBulk()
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
      if (bulkIntent.mode === 'publish' && reconciled > 0) void globalCatalogPublished(client)
      await client.invalidateQueries({ queryKey: [...key, 'candidates'] })
      setNotice(`Revisiones verificadas: ${reconciled} de ${bulkIntent.items.length}.`)
    } catch (failure) {
      if (!abort.signal.aborted) setError(failure)
    } finally {
      controller.current = null
      if (!abort.signal.aborted) setBusy(false)
    }
  }

  return <Modal open={open} title={title} onClose={close} onRecoveryClose={close} size="editor" icon={FileSpreadsheet} dockedActions cancelLabel="Volver al catálogo" busy={busy}
    recovery={Boolean(pending || bulkIntent || recoveringStage)}>
    {denied && <Notice tone="warning">La consulta requiere autorización específica para el catálogo oficial.</Notice>}
    {error != null && !denied && <ApiErrorState error={error} />}
    {notice && <p role="status">{notice}</p>}
    {referenceProgress && <p role="status">{referenceProgress}</p>}
    {publishedNames.length > 0 && <section aria-label="Referencias confirmadas" className="operation-body">
      <h3>Referencias confirmadas</h3><ul>{publishedNames.map((name, index) => <li key={index}>{name}</li>)}</ul>
    </section>}
    {access && !denied && <>
      <Steps labels={importSteps} current={stage} label="Progreso del catálogo" focusOnChange />
      {!access.inputs.length && <Notice tone="warning">Aún no hay una fuente y versión aprobadas para cargar.</Notice>}
      {stage === 0 && access.inputs.length > 0 && <EditorLayout summary={selectedInput && <FormSection title="Fuente aprobada">
        <ReadOnlyFields columns={1} entries={[[ 'Institución', selectedInput.source.institution ], [ 'Versión', selectedInput.version ]]} />
        {selectedInput.devReferenceOnly && <Notice>Referencia para simulación privada en DEV.</Notice>}
        <HelpPopover label="Permiso y cobertura" variant="label">
          {selectedInput.sourcePublishedAtUtc && <p>Publicación oficial <DateText value={selectedInput.sourcePublishedAtUtc} /></p>}
          <dl className="data-summary"><div><dt>Referencia</dt><dd>{selectedInput.source.officialReference}</dd></div>
          <div><dt>Permiso de reutilización</dt><dd>{selectedInput.source.reuseAuthorization}</dd></div>
          <div><dt>Cobertura</dt><dd>{selectedInput.source.coverage}</dd></div></dl>
        </HelpPopover>
      </FormSection>}><form id={uploadForm} className="operation-body" onSubmit={event => {
        event.preventDefault()
        if (!selectedInput || !file || recoveringStage || selectedInput.devReferenceOnly && receipt.isFetching) return
        void run(async signal => {
          const result = await api.stage(selectedInput, file, signal)
          signal.throwIfAborted(); setBatchId(result.id); setRowOffset(0); setQueueOffset(0); setStagePending(result.status === 'processing')
          if (selectedInput.devReferenceOnly) client.setQueryData(receiptKey, result)
          return result.status === 'failed' ? 'La validación se interrumpió.' : ''
        }, undefined, 'stage')
      }}>
        <FormSection title="Archivo de la fuente">
        {access.inputs.length > 1 && <SelectField label="Fuente y versión aprobadas" value={choice} disabled={locked || stagePending} onChange={event => { setChoice(Number(event.target.value)); resetFileSelection() }}>
          {access.inputs.map((input, index) => <option key={input.source.code + '/' + input.version} value={index}>{input.source.institution} · {input.version}</option>)}
        </SelectField>}
        {selectedInput?.devReferenceOnly && (recoveringStage || receipt.isFetching) && <p role="status">
          {devStage?.status === 'processing' ? `${devStage.totalRows} filas almacenadas. Validación en curso.` : 'Verificando la constancia de esta versión…'}</p>}
        {selectedInput?.devReferenceOnly && stagePending && !recoveringStage && !devStage && <Notice tone="warning">Todavía no hay una constancia visible. Puedes reenviar el mismo Excel aprobado. Su versión y huella evitan crear otro lote.</Notice>}
        {selectedInput?.devReferenceOnly && devStage?.status === 'failed' && <Notice tone="warning">La carga se interrumpió. Validar el mismo Excel reanuda las filas ya almacenadas si queda un intento disponible.</Notice>}
        {selectedInput?.devReferenceOnly && receipt.isError && !missingReceipt(receipt.error) && <ApiErrorState error={receipt.error} retry={() => void receipt.refetch()} />}
        {access.canImport && selectedInput && <TextField key={selectedInput.version + selectedInput.source.code}
          label="Archivo XLSX original aprobado" type="file" accept=".xlsx"
          disabled={locked || recoveringStage} onChange={e => setFile(e.target.files?.[0] ?? null)} required />}
        {access.canImport && <FormFooter docked><Button form={uploadForm} type="submit" pending={busy} disabled={locked || recoveringStage || !file || !selectedInput || selectedInput.devReferenceOnly && (receipt.isFetching || receipt.isError && !missingReceipt(receipt.error))}>Validar archivo</Button></FormFooter>}
        {!selectedInput?.devReferenceOnly && <div><Button variant="quiet" disabled={locked || !selectedInput} onClick={() => void consultStage()}>Recuperar carga de esta versión</Button></div>}
        </FormSection>
      </form></EditorLayout>}
      {rows.isError && <ApiErrorState error={rows.error} retry={() => void rows.refetch()} />}
      {stage === 1 && observedBatch && <section className="operation-body" aria-label="Resultado de validación">
        <h3>{observedBatch.batch.sourceCode} · {observedBatch.batch.sourceVersion}</h3>
        <p>{states[observedBatch.batch.status] ?? observedBatch.batch.status} · {observedBatch.batch.validRows} válidos · {observedBatch.batch.invalidRows} inválidos · {observedBatch.batch.duplicateRows} con coincidencias</p>
        {devReference && <Button variant="secondary" disabled={locked} onClick={() => setConfirmReference(true)}>Revisar publicación referencial DEV</Button>}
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
        <div className="operation-actions">
          {pane !== 'rows' && <Button variant="quiet" disabled={locked} onClick={() => { setRowOffset(0); setPane('rows') }}>Ver filas</Button>}
          {pane !== 'exceptions' && <Button variant="quiet" disabled={locked} onClick={() => { setRowOffset(0); setPane('exceptions') }}>Revisar excepciones</Button>}
          {pane !== 'review' && <Button variant="quiet" disabled={locked} onClick={() => { setRowOffset(0); setPane('review') }}>Volver al resumen</Button>}
        </div>
        {access.canReview && readyToPrepare.length > 0 && <Button variant="secondary" disabled={locked} onClick={() => {
          const rowIds = readyToPrepare.map(row => row.id)
          void run(async signal => {
            const results = await api.prepareRows(rowIds, signal)
            signal.throwIfAborted()
            if (results.length !== rowIds.length || results.some((result, index) => result.candidateId !== rowIds[index] ||
              result.code === 'official_catalog.curation_persistence_failed' || result.code === 'official_catalog.curation_failure_audit_unavailable'))
              return 'Preparación incompleta. Consulta candidatos o vuelve a preparar estas mismas filas.'
            const confirmed = results.filter(result => result.confirmed).length
            if (confirmed) { setQueueMode(''); setQueueOffset(0) }
            return 'Filas preparadas: ' + confirmed + ' de ' + rowIds.length + '.'
          })
        }}>Preparar {readyToPrepare.length} filas válidas</Button>}
        {pane !== 'review' && <><DataTable label={pane === 'exceptions' ? 'Excepciones de validación' : 'Filas oficiales'}><thead><tr>
          <th scope="col">Fila original</th><th scope="col">Validación</th><th scope="col">Curación</th>
        </tr></thead><tbody>{observedBatch.rows.map(row => <tr key={row.id}>
          <td>{row.rowNumber} · {row.originalName} {row.originalRegistration}
            {row.rawFields && <InfoAccordion heading="Fila original" description="Campos conservados de la fuente."><p>{row.rawFields}</p></InfoAccordion>}</td>
          <td>{[row.validationStatus, ...row.validationErrorCodes, ...row.duplicateSignals].join(' · ')}</td>
          <td>{access.canReview && observedBatch.batch.status === 'staged' && <Button variant="secondary" disabled={locked}
            onClick={() => void run(async signal => { const saved = await api.prepare(row.id, signal); signal.throwIfAborted(); setQueueOffset(0); setSelectedId(saved.id) })}>Preparar revisión</Button>}</td>
        </tr>)}</tbody></DataTable>
        <PageControls size={25} offset={rowOffset} count={observedBatch.hasMore ? 25 : 0} busy={locked || rows.isFetching} change={setRowOffset} /></>}
      </section>}
      {confirmReference && devReference && <section className="operation-body" aria-label="Publicación referencial DEV">
        <Notice tone="warning">Uso interno DEV. Se publican los registros factuales elegibles. Las combinaciones, coincidencias conflictivas y filas incompletas requieren revisión.</Notice>
        {!referenceComplete && <Button disabled={locked} onClick={() => void run(async signal => {
          try { return await publishReference(signal) }
          finally { if (!signal.aborted) void globalCatalogPublished(client) }
        })}>{referenceProgress || error ? 'Conciliar y continuar publicación DEV' : 'Publicar elegibles DEV'}</Button>}
        <Button variant="secondary" disabled={locked} onClick={() => setConfirmReference(false)}>Volver al resumen</Button>
      </section>}
      {stage > 0 && !confirmReference && (access.canReview || access.canPublish) && <section className="operation-body" aria-label={stage === 2 ? 'Publicación' : 'Candidatos oficiales'}>
        <h3>{stage === 2 ? 'Publicar revisiones aprobadas' : 'Candidatos oficiales'}</h3>
        {observedBatch?.batch.status === 'staged' && <SelectField label="Cola de revisión" value={queueMode} disabled={locked}
          onChange={event => { setQueueMode(event.target.value as typeof queueMode); setQueueOffset(0); setSelectedId(''); setConfirming(false) }}>
          {access.canReview && <option value="ready">Listos para aprobar</option>}
          <option value="approved">Aprobados para publicar</option>
          <option value="">Todas las revisiones</option>
        </SelectField>}
        {bulkIntent && <Notice tone="warning">Hay una selección pendiente de conciliar.
          <Button variant="secondary" disabled={busy} onClick={() => void consultBulk()}>Consultar las revisiones originales</Button>
          {verifiedBulk && <>
            <p>{verifiedBulk.confirmed} confirmadas, {verifiedBulk.unchanged} conservan la revisión anterior y {bulkIntent.items.length - verifiedBulk.confirmed - verifiedBulk.unchanged} cambiaron y requieren revisión.</p>
            <Button variant="secondary" disabled={busy} onClick={clearBulk}>Cerrar conciliación con los estados consultados</Button>
          </>}
        </Notice>}
        <div className="operation-actions">
          {stage === 1 && access.canReview && readyToApprove.length > 0 && <Button variant="secondary" disabled={locked} onClick={() => showBatch('approve')}>Aprobar {readyToApprove.length} revisiones verificadas</Button>}
          {stage === 2 && access.canPublish && readyToPublish.length > 0 && <Button disabled={locked} onClick={() => showBatch('publish')}>Publicar {readyToPublish.length} revisiones aprobadas</Button>}
        </div>
        <ConfirmDialog open={bulkDialog !== null} title={bulkDialog?.mode === 'approve' ? 'Aprobar revisiones verificadas' : 'Publicar revisiones aprobadas'}
          confirmLabel={bulkDialog?.mode === 'approve' ? 'Aprobar selección' : 'Publicar selección'} disabled={locked || bulkDialog?.mode === 'approve' && !bulkReason.trim()}
          onClose={() => setBulkDialog(null)} onConfirm={() => { if (bulkDialog) void sendBatch(bulkDialog) }}>
          <p>{bulkDialog?.items.length} revisiones de la página actual.</p>
          {bulkDialog?.mode === 'approve' && <TextField label="Motivo de aprobación" value={bulkReason} maxLength={512} onChange={event => setBulkReason(event.target.value)} />}
        </ConfirmDialog>
        {queue.isFetching && <p role="status">Consultando candidatos…</p>}
        {queue.isError && <ApiErrorState error={queue.error} retry={() => void queue.refetch()} />}
        {pending && <Button variant="secondary" disabled={busy || detail.isFetching || refresh.isFetching} onClick={() => void consultDecision()}>
          {pending.surface === 'refresh' ? 'Consultar actualización original' : 'Consultar candidato original'}
        </Button>}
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
          <InfoAccordion heading="Fuente e historial de decisiones" description="Versión de origen y revisiones del registro.">
            <p>{detail.data.batch.sourceCode} · versión {detail.data.batch.sourceVersion}</p>
            {detail.data.publication && <p>Versión publicada {detail.data.publication.approvedVersion} · <DateText value={detail.data.publication.publishedAtUtc} /></p>}
            {detail.data.decisions.length > 0 && <ul>{detail.data.decisions.map(decision => <li key={decision.id}>
              Versión {decision.version} · {decision.action} · <DateText value={decision.atUtc} /> · {decision.reason}
            </li>)}</ul>}
            {detail.data.hasMoreDecisions && <p>Se muestra un resumen del historial.</p>}
          </InfoAccordion>
          {canHaveRefresh && refresh.isFetching && <p role="status">Consultando la referencia publicada…</p>}
          {canHaveRefresh && refresh.isError && <ApiErrorState error={refresh.error} retry={() => void refresh.refetch()} />}
          {target && <OfficialRefreshControls key={selected.id + '/' + (target.refresh?.version ?? 0)}
            target={target} candidate={selected} categories={categories} canReview={access.canReview} canPublish={access.canPublish}
            busy={locked || detail.isFetching || refresh.isFetching} decide={refreshDecision} />}
          {stage === 1 && access.canReview && selected.status !== 'published' && selected.status !== 'rejected' &&
            <OfficialCatalogReview key={selected.id + '/' + selected.version} candidate={selected} categories={categories} busy={locked || detail.isFetching}
              review={review => void run(async signal => { await api.review(selected.id, review, signal) }, selected)} />}
          {access.canPublish && selected.status === 'approved' && selected.approvedVersion !== null && <>
            <Button disabled={locked || detail.isFetching} onClick={() => setConfirming(true)}>Publicar versión aprobada</Button>
            <ConfirmDialog open={confirming} title="Publicar registro oficial" confirmLabel="Publicar versión aprobada"
              disabled={locked || detail.isFetching} onClose={() => setConfirming(false)} onConfirm={() => {
                setConfirming(false)
                if (selected.approvedVersion !== null) void run(async signal => {
                  await api.publish(selected.id, selected.approvedVersion!, signal)
                  signal.throwIfAborted()
                  publishedReferences([selected.proposal.name])
                }, selected)
              }}><p>{selected.proposal.name} · revisión {selected.approvedVersion}</p></ConfirmDialog>
          </>}
        </div>}
      </section>}
      {stage === 1 && staged && <Button variant="quiet" disabled={locked || stagePending} onClick={resetFileSelection}>Cambiar archivo</Button>}
    </>}
  </Modal>
}
