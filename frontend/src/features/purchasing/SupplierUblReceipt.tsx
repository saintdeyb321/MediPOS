import { useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { ApiErrorState, errorMessage, isUuid, useRuntime, useWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { scopedKey } from '../../shared/api/contracts'
import { add, compare, decimalLabel, zero } from '../../shared/api/decimal'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { DateText } from '../../shared/ui/DateText'
import { DataSection } from '../../shared/ui/DataSection'
import { PageControls } from '../../shared/ui/PageControls'
import { Panel } from '../../shared/ui/Panel'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { useToast } from '../../shared/ui/toastContext'
import { ReceiptEditor } from './ReceiptEditor'
import { PurchaseLineGrid } from './PurchaseLineGrid'
import { SuppliersPanel } from './SuppliersPanel'
import { supplierUblApi } from './ublApi'
import type { UblDocument, UblLine } from './ublApi'
import type { PurchaseLineInput, Supplier } from './api'

export function SupplierUblReceipt({ openPurchase, addMedicine, continuous = false }: { openPurchase: (id: string) => void; addMedicine?: () => void; continuous?: boolean }) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const client = useQueryClient()
  const toast = useToast()
  const [params, setParams] = useSearchParams()
  const documentId = params.get('ubl') ?? ''
  const [offset, setOffset] = useState(0)
  const [file, setFile] = useState<File | null>(null)
  const [busy, setBusy] = useState(false)
  const [uncertain, setUncertain] = useState(false)
  const running = useRef(false)
  useNavigationProtection({ busy, pending: uncertain })
  const api = http && supplierUblApi(http, w)
  const key = scopedKey(w, 'supplier-ubl', w.session.userId, w.access.membershipId)
  const documents = useQuery({ queryKey: [...key, 'list', offset], queryFn: ({ signal }) => api && api.list(offset, signal),
    enabled: Boolean(api && !documentId) })
  const selected = useQuery({ queryKey: [...key, documentId], queryFn: ({ signal }) => api && api.read(documentId, signal),
    enabled: Boolean(api && isUuid(documentId)) })
  function select(id: string) {
    setOffset(0)
    setParams(current => { const next = new URLSearchParams(current); if (id) next.set('ubl', id); else next.delete('ubl'); return next })
  }
  async function run(write: () => Promise<UblDocument>, message: string) {
    if (running.current) return
    running.current = true; setBusy(true)
    try {
      const row = await write()
      client.setQueryData([...key, row.id], row)
      void client.invalidateQueries({ queryKey: key })
      select(row.id); setUncertain(false); toast('success', message)
    } catch (error) {
      if (error instanceof ApiError && error.outcomeUnknown && documentId) setUncertain(true)
      if (error instanceof ApiError && error.code === 'ubl.stale_review') void client.invalidateQueries({ queryKey: key })
      toast('error', errorMessage(error) ?? 'No pudimos verificar la operación de la factura.')
    } finally { running.current = false; setBusy(false) }
  }
  return <section className="operation-body" aria-label="Factura XML de proveedor">
    {!documentId && <Panel className="operation-body"><form className="operation-body" onSubmit={event => {
      event.preventDefault(); if (api && file && file.size > 0 && file.size <= 5 * 1024 * 1024) void run(() => api.upload(file), 'Factura registrada para revisión.')
    }}>
      <label>Factura XML del proveedor<input type="file" accept=".xml,application/xml,text/xml" required disabled={busy}
        onChange={event => setFile(event.target.files?.[0] ?? null)} /></label>
      {file && (file.size < 1 || file.size > 5 * 1024 * 1024) && <p className="field-error" role="alert">Selecciona un XML de hasta 5 MB.</p>}
      <p className="form-support">Revisa la factura y confirma la recepción física. La carga local no consulta a SUNAT.</p>
      <div><Button type="submit" pending={busy} disabled={!api || !file || file.size < 1 || file.size > 5 * 1024 * 1024}>Cargar y revisar</Button></div>
    </form></Panel>}
    {!documentId && documents.isError && <ApiErrorState error={documents.error} retry={() => void documents.refetch()} />}
    {!documentId && documents.data && documents.data.imports.length > 0 && <DataSection
      footer={<PageControls offset={offset} count={documents.data.hasMore ? 20 : 0} busy={documents.isFetching} change={setOffset} />}>
      <h2>Facturas registradas</h2>
      <ul>{documents.data.imports.map(row => <li key={row.id}><Button variant="quiet" onClick={() => select(row.id)}>{row.originalDocumentId} · {row.supplierRuc}</Button></li>)}</ul>
    </DataSection>}
    {documentId && <>
      <div><Button variant="quiet" disabled={busy || uncertain || params.has('supplierPending')} onClick={() => select('')}>Volver a facturas</Button></div>
      {selected.isError && <ApiErrorState error={selected.error} retry={() => void selected.refetch()} />}
      {selected.isPending && <p role="status">Consultando factura…</p>}
      {uncertain && <Panel className="operation-body"><p role="status">Consulta la versión guardada antes de volver a enviar.</p>
        <Button disabled={busy || selected.isFetching} onClick={() => void selected.refetch().then(result => { if (result.isSuccess) setUncertain(false) })}>Consultar resultado</Button></Panel>}
      {selected.data && api && <UblReview key={selected.data.id} document={selected.data} busy={busy || uncertain}
        openPurchase={openPurchase} addMedicine={addMedicine} continuous={continuous} run={run} api={api} />}
    </>}
  </section>
}

function UblReview({ document, busy, openPurchase, addMedicine, continuous, run, api }: {
  document: UblDocument; busy: boolean; openPurchase: (id: string) => void; addMedicine?: () => void; continuous: boolean;
  run: (write: () => Promise<UblDocument>, message: string) => Promise<void>; api: ReturnType<typeof supplierUblApi>
}) {
  const w = useWorkspace()
  const toast = useToast()
  const [params] = useSearchParams()
  const [supplier, setSupplier] = useState<Supplier | null>(null)
  const [supplierBusy, setSupplierBusy] = useState(false)
  const supplierId = supplier ? supplier.ruc === document.supplierRuc && supplier.isActive ? supplier.id : null : document.supplierId
  const [offset, setOffset] = useState(0)
  const [editing, setEditing] = useState<UblLine | null>(null)
  const [suggestion, setSuggestion] = useState('')
  const [lineNote, setLineNote] = useState('')
  const [confirmedPresentation, setConfirmedPresentation] = useState(false)
  const locked = busy || supplierBusy || params.has('supplierPending')
  const editable = document.status === 'imported' || document.status === 'requires_review'
  const lines = useQuery({ queryKey: [...scopedKey(w, 'supplier-ubl', w.session.userId, w.access.membershipId), document.id, 'lines', offset],
    queryFn: ({ signal }) => api.lines(document.id, offset, signal) })
  async function saveLine(rows: PurchaseLineInput[]) {
    const first = rows[0]
    if (!first || !editing || !supplierId || locked) return
    if (!confirmedPresentation || rows.some(row => row.businessProductId !== first.businessProductId || row.productUnitId !== first.productUnitId || compare(row.unitCost, first.unitCost))) {
      toast('warning', 'Confirma la presentación y usa el mismo producto, presentación y costo en todos los lotes de esta línea.')
      return
    }
    const reviewed = editing
    await run(async () => {
      const result = await api.review(document, supplierId, 'save_review', [{ lineId: reviewed.id, ready: true,
        businessProductId: first.businessProductId, productUnitId: first.productUnitId, unitCost: first.unitCost,
        receivedQuantity: rows.reduce((sum, row) => add(sum, row.quantity), zero), presentationConfirmed: true,
        notes: lineNote.trim() || 'Operador verificó presentación y recepción física.',
        receipts: rows.map(row => ({ quantity: row.quantity, batchNumber: row.batchNumber, expirationDate: row.expirationDate })) }])
      setEditing(null)
      return result
    }, 'Línea revisada y guardada.')
  }
  return <div className="operation-body">
    <Panel className="operation-body"><h2>{document.originalDocumentId}</h2>
      <p><DateText value={document.issueDate} /> · RUC proveedor {document.supplierRuc} · RUC receptor {document.buyerRuc} · {document.currencyCode} {decimalLabel(document.declaredTotal, 2)}</p>
      {document.relatedPurchaseId && <div><Button disabled={locked} onClick={() => openPurchase(document.relatedPurchaseId!)}>Abrir recepción de la factura</Button></div>}
      {document.status === 'reviewed' && <div><Button disabled={locked} onClick={() => void run(() => api.convert(document), 'Borrador generado. Confirma la recepción para ingresar stock.')}>Preparar recepción</Button></div>}
      {editable && <>
        <SuppliersPanel selected={supplier} select={setSupplier} disabled={busy} onBusyChange={setSupplierBusy} receiptSupplierId={document.supplierId} />
        {!supplierId && <p role="status">Selecciona el proveedor activo con RUC {document.supplierRuc}.</p>}
      </>}
    </Panel>
    <DataSection footer={<PageControls offset={offset} count={lines.data?.hasMore ? 20 : 0} busy={locked || lines.isFetching}
      change={value => { setOffset(value); setEditing(null) }} />}>
      <h2>Líneas de la factura</h2>
      {lines.isError && <ApiErrorState error={lines.error} retry={() => void lines.refetch()} />}
      {lines.isPending && <p role="status">Consultando líneas…</p>}
      <p className="form-support">Asocia cada línea al producto correspondiente. Si la factura incluye venta general, revisa también esas líneas para conservar el documento completo.</p>
      {lines.data?.lines.map(row => <Panel className="operation-body" key={row.id}>
        <div className="operation-actions"><strong>{row.lineNumber}. {row.description}</strong><Badge tone={row.reviewStatus === 'ready' ? 'success' : 'warning'}>{row.reviewStatus === 'ready' ? 'Revisada' : 'Por revisar'}</Badge></div>
        <p>{decimalLabel(row.documentaryQuantity)} {row.documentaryUnit} · precio XML {decimalLabel(row.unitPrice)} · impuesto {decimalLabel(row.tax)}
          {(row.supplierProductCode ?? row.buyerProductCode ?? row.standardProductCode) && ` · Código ${row.supplierProductCode ?? row.buyerProductCode ?? row.standardProductCode}`}</p>
        {editable && editing?.id !== row.id && <div><Button size="sm" variant="secondary" disabled={locked || !supplierId}
          onClick={() => { setEditing(row); setSuggestion(''); setLineNote(''); setConfirmedPresentation(false) }}>Revisar línea {row.lineNumber}</Button></div>}
        {editable && editing?.id === row.id && <>
          {row.suggestedBusinessProductId && <div><Button size="sm" variant="secondary" disabled={locked || Boolean(suggestion)}
            onClick={() => setSuggestion(row.suggestedBusinessProductId ?? '')}>Consultar coincidencia por código</Button></div>}
          {addMedicine && <div><Button size="sm" variant="quiet" disabled={locked} onClick={addMedicine}>Registrar medicamento en catálogo</Button></div>}
          <label className="form-choice"><input type="checkbox" disabled={locked} checked={confirmedPresentation}
            onChange={event => setConfirmedPresentation(event.target.checked)} /> Verifiqué la presentación y su factor de conversión</label>
          <label>Observación (opcional)<input value={lineNote} maxLength={2048} disabled={locked} onChange={event => setLineNote(event.target.value)} /></label>
          {continuous ? <PurchaseLineGrid key={`${row.id}/${suggestion}`} initialProductId={suggestion || undefined} disabled={locked}
            postingDisabled={!confirmedPresentation} invoiceLine post={rows => void saveLine(rows.map(line => line.input))} />
            : <ReceiptEditor key={`${row.id}/${suggestion}`} initialProductId={suggestion || undefined} disabled={locked} replacing={false} save={rows => void saveLine(rows)} />}
        </>}
      </Panel>)}
      {editable && <div><Button disabled={locked || !supplierId || Boolean(editing)}
        onClick={() => void run(() => api.review(document, supplierId, 'complete_review', []), 'Revisión completa.')}>Cerrar revisión de factura</Button></div>}
    </DataSection>
  </div>
}
