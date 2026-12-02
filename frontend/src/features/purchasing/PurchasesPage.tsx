import { useEffect, useEffectEvent, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ArrowLeft, ClipboardList } from 'lucide-react'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { Button } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Notice } from '../../shared/ui/Notice'
import { TextField } from '../../shared/ui/TextField'
import { DataSection } from '../../shared/ui/DataSection'
import { EditorLayout } from '../../shared/ui/EditorLayout'
import { HelpPopover } from '../../shared/ui/HelpPopover'
import { Badge } from '../../shared/ui/Badge'
import { decimalLabel } from '../../shared/api/decimal'
import { receiptTotal } from './receipt'
import { ApiError } from '../../shared/api/http'
import type { ReceiptLine } from './receipt'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { purchasingApi } from './api'
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog'
import { SuppliersPanel } from './SuppliersPanel'
import { ReceiptEditor } from './ReceiptEditor'
import { PurchaseReview } from './PurchaseReview'
import { PurchaseLookup } from './PurchaseLookup'
import { usePurchaseReceipt } from './usePurchaseReceipt'
import type { Supplier } from './api'
import '../../shared/styles/operations.css'

export function PurchasesPage() {
  const w = useWorkspace()
  if (!['owner', 'pharmacist'].includes(w.access.role)) return <Notice tone="warning">Compras requiere Owner o Pharmacist con acceso operacional vigente.</Notice>
  return <PurchasesWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}
function PurchasesWorkspace() {
  const w = useWorkspace(); const receipt = usePurchaseReceipt()
  const [parameters] = useSearchParams()
  const { http } = useRuntime()
  const direct = usePostedDocument(`medipos-receipt-v1/${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`,
    (id, signal) => purchasingApi(http!).recoverReceipt(w, id, signal), Boolean(http))
  const directLocked = direct.busy || Boolean(direct.pending)
  const directDenied = direct.error instanceof ApiError && [401, 403].includes(direct.error.status)
  useNavigationProtection({ busy: direct.busy, pending: Boolean(direct.pending) })
  const [supplier, setSupplier] = useState<Supplier | null>(null); const [reference, setReference] = useState('')
  const [supplierBusy, setSupplierBusy] = useState(false)
  const [edit, setEdit] = useState(false); const [reconciled, setReconciled] = useState(false)
  const [starting, setStarting] = useState(() => parameters.get('nueva') === '1')
  const [directory, setDirectory] = useState(false)
  const [newRequested, setNewRequested] = useState(false)
  const [directDirty, setDirectDirty] = useState(false)
  const [directEditorVersion, setDirectEditorVersion] = useState(0)
  const view = receipt.server?.purchase.id.toLowerCase() === receipt.id.toLowerCase() ? receipt.server : null
  const hasEditor = starting || Boolean(receipt.id)
  const supplierPending = parameters.has('supplierPending')
  const editor = Boolean(receipt.pending || supplierPending || (!directory && hasEditor))
  const revisit = useEffectEvent(() => {
    if (receipt.id && receipt.error == null && !receipt.busy && !receipt.pending && !directLocked && !edit && view?.lines.length) void receipt.consult()
  })
  useEffect(() => {
    const onVisible = () => { if (document.visibilityState === 'visible') revisit() }
    document.addEventListener('visibilitychange', onVisible)
    return () => document.removeEventListener('visibilitychange', onVisible)
  }, [])
  function startNew() {
    receipt.startNew(); setStarting(true); setDirectory(false); setEdit(false); setReconciled(false); setReference(''); setSupplier(null); setNewRequested(false)
    setDirectDirty(false); setDirectEditorVersion(version => version + 1)
  }
  const canLeave = !receipt.busy && !supplierBusy && !directLocked
  const unsaved = directDirty || edit || Boolean(view && view.purchase.status === 'draft' && !view.lines.length) || (starting && !receipt.id && Boolean(reference || supplier))
  const directEditor = import.meta.env.VITE_MB02_DIRECT_POSTING === 'true' && starting && !receipt.id && !receipt.pending
  function receive(lines: ReceiptLine[]) {
    if (!directEditor || directLocked || directDenied || supplierBusy || supplierPending || !http || receipt.locked || !lines.length) return
    if (lines.some(row => !/^[1-9]\d{0,9}$/.test(row.revision) || Number(row.revision) > 4294967295)) return
    const reviewed = lines.map(row => ({ line: row.input, expectedProductVersion: Number(row.revision) }))
    void direct.submit((id, signal) => purchasingApi(http).receive(w, supplier?.id ?? null, reference.trim() || null, reviewed, id, signal))
  }
  function showReceipt(id: string) {
    setDirectDirty(false)
    setStarting(false)
    setEdit(false)
    setDirectory(false)
    void receipt.consult(id)
  }
  const legacySearch = Boolean(receipt.pending && !receipt.creationPending && !receipt.id)
  return <div className="operations">
    {editor && !receipt.pending && !supplierPending && <Button variant="quiet" disabled={!canLeave} onClick={() => setDirectory(true)}><ArrowLeft size={16} aria-hidden="true" />Volver a compras</Button>}
    <PageHeader icon={ClipboardList} eyebrow="" focusOnChange title={editor ? receipt.id ? 'Recepción' : 'Nueva recepción' : 'Compras'}
      action={!editor && <>
        {parameters.get('origen') === 'inventario' && canLeave && !unsaved && <Link className="button secondary" to={w.base + '/inventario'}>Volver a inventario</Link>}
        <Button disabled={receipt.locked || supplierBusy || supplierPending || directLocked || directDenied} onClick={() => { if (unsaved || (receipt.id && !view)) setNewRequested(true); else startNew() }}>Nueva recepción</Button>
      </>} />
    <ConfirmDialog open={newRequested} title="Preparar otra recepción" confirmLabel="Continuar con otra recepción" disabled={receipt.locked || supplierBusy || directLocked} onClose={() => setNewRequested(false)} onConfirm={startNew}><p>Las líneas que aún no guardaste se descartarán. La recepción ya persistida conserva su estado y no se elimina ni se confirma.</p></ConfirmDialog>
    {receipt.error != null && <ApiErrorState error={receipt.error} title="No pudimos completar la operación de compra" retry={receipt.id && !receipt.pending && !edit ? () => void receipt.consult() : undefined} />}
    {direct.error != null && <ApiErrorState error={direct.error} title="No pudimos verificar la recepción directa" />}
    {direct.pending && <Panel><h2>{direct.verified ? 'Recepción confirmada' : 'Recepción por conciliar'}</h2>
      {direct.verified ? <Button disabled={Boolean(receipt.pending) || receipt.busy} onClick={() => void direct.open(showReceipt)}>Ver recepción confirmada</Button>
        : <Button disabled={!http || direct.busy} onClick={() => void direct.recover()}>Consultar constancia de la recepción</Button>}</Panel>}
    {receipt.notice && <p role="status">{receipt.notice}</p>}
    {receipt.creationPending && <Panel><div className="operation-body"><h2>Recepción pendiente de conciliación</h2>
      <p>Consulta la constancia para recuperar el borrador original. Si todavía no aparece, reconsulta más tarde.</p>
      <Button variant="secondary" disabled={receipt.busy} onClick={() => void receipt.recoverCreation()}>Consultar constancia del alta</Button>
    </div></Panel>}
    {receipt.pending && !receipt.creationPending && <Panel><div className="operation-body"><h2>Recepción pendiente de conciliación</h2><p>No pudimos confirmar el resultado. Consulta la recepción original antes de repetir la operación.</p>
    {receipt.id && <Button variant="secondary" disabled={receipt.busy} onClick={() => { setReconciled(false); void receipt.consult() }}>Consultar estado de la misma recepción</Button>}
      {view && receipt.pending !== 'confirm' && <><label><input type="checkbox" checked={reconciled} onChange={event => setReconciled(event.target.checked)} /> Verifiqué el registro original, todas sus líneas y la finalización de la solicitud; no queda otra escritura en curso.</label>
        <Button variant="secondary" disabled={!reconciled || receipt.busy} onClick={() => { receipt.acknowledge(); setReconciled(false) }}>Continuar tras conciliación verificada</Button></>}
      {receipt.pending === 'confirm' && <p>Si todavía aparece borrador, la confirmación puede seguir en curso. Solo una lectura confirmada libera este bloqueo; no se vuelve a enviar el POST.</p>}
    </div></Panel>}
    <div hidden={editor && !legacySearch}>
      <DataSection toolbar={directory && hasEditor && <div className="operation-actions"><Button variant="secondary" onClick={() => setDirectory(false)}>Retomar recepción</Button></div>}>
        <PurchaseLookup busy={receipt.busy || directLocked || unsaved} fixedId={receipt.pending ? receipt.id : ''} consult={id => {
          setDirectory(false); setEdit(false); setReconciled(false); void receipt.consult(id)
        }} />
      </DataSection>
    </div>
    <div hidden={!editor || (!hasEditor && !supplierPending)}>
      <EditorLayout summary={view && <Panel><div className="operation-body">
        <h2>Resumen de recepción</h2><Badge tone={receipt.pending ? 'warning' : view.purchase.status === 'confirmed' ? 'success' : 'info'}>{receipt.pending ? 'Por conciliar' : view.purchase.status === 'confirmed' ? 'Confirmada' : 'Borrador'}</Badge>
        <dl className="summary-grid"><div><dt>Referencia</dt><dd>{view.purchase.documentReference ?? 'Sin referencia'}</dd></div><div><dt>Líneas guardadas</dt><dd>{view.lines.length}</dd></div><div><dt>Importe guardado</dt><dd>S/ {decimalLabel(receiptTotal(view.lines), 2)}</dd></div></dl>
      </div></Panel>}>
    {(starting || receipt.id || supplierPending) && <SuppliersPanel selected={supplier} select={setSupplier} disabled={receipt.locked || directLocked || Boolean(receipt.id)} onBusyChange={setSupplierBusy} receiptSupplierId={view?.purchase.supplierId} />}
    {directEditor && <Panel><div className="operation-body">
      <TextField label="Referencia del comprobante (opcional)" value={reference} maxLength={256} disabled={directLocked} onChange={event => setReference(event.target.value)} />
      <ReceiptEditor key={directEditorVersion} disabled={receipt.locked || directLocked || directDenied || supplierBusy || supplierPending} replacing={false} direct={receive} onDirtyChange={setDirectDirty} />
    </div></Panel>}
    {!directEditor && !directLocked && starting && !receipt.id && !receipt.pending && <Panel><form className="operation-body" aria-label="Nueva recepción" onSubmit={event => { event.preventDefault(); if (supplierPending || supplierBusy) return; setEdit(false); void receipt.create(supplier?.id ?? null, reference.trim() || null) }}><h2>Referencia y borrador</h2>
      <TextField label="Referencia del comprobante (opcional)" value={reference} maxLength={256} onChange={event => setReference(event.target.value)} hint="Te ayudará a encontrar esta recepción." />
      <div className="operation-actions"><Button type="submit" disabled={receipt.locked || supplierBusy || supplierPending}>Continuar con productos y lotes</Button>
        <HelpPopover label="Sobre el borrador"><p>El stock ingresa al confirmar la recepción. Preparar el borrador no registra existencias.</p></HelpPopover>
      </div>
    </form></Panel>}
    {view && <Panel><div className="operation-body">{!(view.purchase.status === 'draft' && (edit || !view.lines.length)) && <PurchaseReview key={view.purchase.id} view={view} disabled={receipt.locked || directLocked} confirm={() => void receipt.confirm()} />}
      {view.purchase.status === 'draft' && view.lines.length > 0 && !edit && <Button variant="secondary" disabled={receipt.locked || directLocked} onClick={() => setEdit(true)}>Editar conjunto de líneas del borrador</Button>}
      {view.purchase.status === 'draft' && (view.lines.length === 0 || edit) && <ReceiptEditor key={view.purchase.id} disabled={receipt.locked || directLocked} replacing={view.lines.length > 0} save={lines => { void receipt.save(lines)?.then(saved => { if (saved) setEdit(false) }) }} />}
    </div></Panel>}
      </EditorLayout>
    </div>
  </div>
}
