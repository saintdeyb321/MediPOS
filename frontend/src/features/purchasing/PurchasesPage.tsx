import { useEffect, useEffectEvent, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { ArrowLeft, ClipboardList } from 'lucide-react'
import { ApiErrorState, isUuid, useRuntime, useTenantWorkspace, useWorkspace } from '../access'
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
import { tenantKey } from '../../shared/api/contracts'
import type { ReceiptLine } from './receipt'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { purchasingApi } from './api'
import { SuppliersPanel } from './SuppliersPanel'
import { ReceiptEditor } from './ReceiptEditor'
import { PurchaseReview } from './PurchaseReview'
import { PurchaseLookup } from './PurchaseLookup'
import { usePurchaseReceipt } from './usePurchaseReceipt'
import type { PurchaseDistributionAllocation, PurchasePriceChange, Supplier } from './api'
import { GlobalPurchases } from './GlobalPurchases'
import { PurchaseHistory } from './PurchaseHistory'
import { PurchaseTermsFields } from './PurchaseTermsFields'
import { emptyTerms, readTerms } from './purchaseTerms'
import { PurchasePaymentPanel } from './PurchasePaymentPanel'
import { PurchaseLineGrid } from './PurchaseLineGrid'
import { SupplierUblReceipt } from './SupplierUblReceipt'
import type { ProductDetail } from '../catalog'
import { invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { SectionTabs } from '../../shared/ui/SectionTabs'
import { OutstandingPurchases, PurchaseCostsDirectory } from './SupplyReadViews'
import { supplySections } from './supplySections'
import '../../shared/styles/operations.css'

type PurchaseWorkspaceProps = { embedded?: boolean; continuous?: boolean; initialDetail?: ProductDetail; intakeComplete?: () => void; intakePending?: (pending: boolean) => void }

export function SupplyPage() { return <PurchasesPage continuous /> }

export function PurchasesPage({ embedded = false, continuous = false, ...intake }: PurchaseWorkspaceProps = {}) {
  const w = useTenantWorkspace()
  if (!['owner', 'pharmacist'].includes(w.access.role)) return <Notice tone="warning">Compras requiere Owner o Pharmacist con acceso operacional vigente.</Notice>
  if (!w.branch) return <GlobalPurchases continuous={continuous} />
  return <PurchasesWorkspace embedded={embedded} continuous={continuous} {...intake} key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}
function PurchasesWorkspace({ embedded, continuous, initialDetail, intakePending, intakeComplete }: PurchaseWorkspaceProps) {
  const w = useWorkspace(); const receipt = usePurchaseReceipt()
  const client = useQueryClient()
  const [parameters] = useSearchParams()
  const productParameter = parameters.get('producto')
  const initialProductId = isUuid(productParameter) ? productParameter : undefined
  const { http } = useRuntime()
  const direct = usePostedDocument(`medipos-receipt-v1/${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`,
    (id, signal) => purchasingApi(http!).recoverReceipt(w, id, signal), Boolean(http))
  const directLocked = direct.busy || Boolean(direct.pending)
  const directDenied = direct.error instanceof ApiError && [401, 403].includes(direct.error.status)
  useNavigationProtection({ busy: direct.busy, pending: Boolean(direct.pending) })
  useEffect(() => { intakePending?.(Boolean(direct.pending)) }, [intakePending, direct.pending])
  const [supplier, setSupplier] = useState<Supplier | null>(null); const [reference, setReference] = useState('')
  const [termsDraft, setTermsDraft] = useState(emptyTerms)
  const terms = termsDraft.enabled ? readTerms(termsDraft, Boolean(supplier), supplier?.ruc) : undefined
  const [supplierBusy, setSupplierBusy] = useState(false)
  const [xml, setXml] = useState(() => continuous && parameters.has('ubl'))
  const [edit, setEdit] = useState(false); const [reconciled, setReconciled] = useState(false)
  const [starting, setStarting] = useState(() => (embedded && !parameters.has('purchase')) || parameters.get('nueva') === '1')
  const [directory, setDirectory] = useState(false)
  const [directorySection, setDirectorySection] = useState<'search' | 'history' | 'costs' | 'payables'>(continuous ? 'history' : 'search')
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
    receipt.startNew(); setStarting(true); setDirectory(false); setEdit(false); setReconciled(false); setReference(''); setSupplier(null)
    setTermsDraft(emptyTerms)
    setXml(false)
    setDirectEditorVersion(version => version + 1)
  }
  const canLeave = !receipt.busy && !supplierBusy && !directLocked
  const directEditor = import.meta.env.VITE_MB02_DIRECT_POSTING === 'true' && starting && !receipt.id && !receipt.pending
  function receive(lines: ReceiptLine[], priceChanges?: PurchasePriceChange[], distribution?: PurchaseDistributionAllocation[], dispatchNow?: boolean) {
    if (!directEditor || directLocked || directDenied || supplierBusy || supplierPending || !http || receipt.locked || !lines.length || terms === null) return
    if (lines.some(row => !/^[1-9]\d{0,9}$/.test(row.revision) || Number(row.revision) > 4294967295)) return
    const reviewed = lines.map(row => ({ line: row.input, expectedProductVersion: Number(row.revision) }))
    void direct.submit((id, signal) => purchasingApi(http).receive(w, supplier?.id ?? null, reference.trim() || null, reviewed, id, signal, terms, priceChanges, distribution, dispatchNow))
  }
  function showReceipt(id: string) {
    setStarting(false)
    setEdit(false)
    setDirectory(false)
    setXml(false)
    void receipt.consult(id)
  }
  function finishDirect(id: string) {
    void invalidateWorkspaceReads(client, w.tenantId, [w.branchId],
      ['stock-availability', 'home-dashboard', 'branch-overview', 'stock-movements', 'purchase-history', 'product-search', 'catalog-detail', 'catalog-products', 'pos-products', 'stock', 'inventory-lots', 'inventory-expiring'])
    for (const resource of ['purchase-costs', 'purchase-payables', 'catalog-products', 'catalog-detail']) {
      void client.invalidateQueries({ queryKey: tenantKey(w, resource) })
    }
    if (intakeComplete) intakeComplete()
    else showReceipt(id)
  }
  const legacySearch = Boolean(receipt.pending && !receipt.creationPending && !receipt.id)
  return <div className="operations">
    {editor && !receipt.pending && !supplierPending && <Button variant="quiet" disabled={!canLeave} onClick={() => setDirectory(true)}><ArrowLeft size={16} aria-hidden="true" />Volver a compras</Button>}
    <PageHeader icon={ClipboardList} eyebrow="" focusOnChange title={editor ? receipt.id ? 'Recepción' : continuous ? 'Nueva compra' : 'Nueva recepción' : continuous ? 'Abastecimiento' : embedded ? 'Recepciones' : 'Ingresos de mercadería'}
      action={!editor && <>
        {parameters.get('origen') === 'inventario' && canLeave && <Link className="button secondary" to={w.base + '/inventario'}>Volver a inventario</Link>}
        <Button disabled={receipt.locked || supplierBusy || supplierPending || directLocked || directDenied} onClick={startNew}>Nueva recepción</Button>
      </>} />
    {receipt.error != null && <ApiErrorState error={receipt.error} title="No pudimos completar la operación de compra" retry={receipt.id && !receipt.pending && !edit ? () => void receipt.consult() : undefined} />}
    {direct.error != null && <ApiErrorState error={direct.error} title="No pudimos verificar la recepción directa" />}
    {direct.pending && <Panel><h2>{direct.verified ? 'Recepción confirmada' : 'Recepción por conciliar'}</h2>
      {direct.verified ? <Button disabled={Boolean(receipt.pending) || receipt.busy} onClick={() => void direct.open(finishDirect)}>{intakeComplete ? 'Finalizar ingreso' : 'Ver recepción confirmada'}</Button>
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
      {receipt.pending === 'confirm' && <p>La confirmación puede seguir en curso. Consulta la recepción original antes de intentar otro envío.</p>}
    </div></Panel>}
    <div hidden={editor && !legacySearch}>
      <DataSection toolbar={directory && hasEditor && <div className="operation-actions"><Button variant="secondary" onClick={() => setDirectory(false)}>Retomar recepción</Button></div>}>
        <SectionTabs label="Secciones de ingresos" items={continuous && !legacySearch && w.access.role === 'owner' ? supplySections :
          [{ id: 'search', label: 'Buscar recepción' }, { id: 'history', label: 'Historial' }]}
          value={legacySearch ? 'search' : directorySection} change={setDirectorySection}>
        {!editor && directorySection === 'history' ? <PurchaseHistory open={showReceipt} /> :
          !editor && directorySection === 'costs' ? <PurchaseCostsDirectory /> :
          !editor && directorySection === 'payables' ? <OutstandingPurchases open={showReceipt} /> :
          <PurchaseLookup busy={receipt.busy || directLocked} fixedId={receipt.pending ? receipt.id : ''} consult={id => {
          setDirectory(false); setEdit(false); setReconciled(false); void receipt.consult(id)
        }} />}
        </SectionTabs>
      </DataSection>
    </div>
    <div hidden={!editor || (!hasEditor && !supplierPending)}>
      <EditorLayout summary={view && <Panel><div className="operation-body">
        <h2>Resumen de recepción</h2><Badge tone={receipt.pending ? 'warning' : view.purchase.status === 'confirmed' ? 'success' : 'info'}>{receipt.pending ? 'Por conciliar' : view.purchase.status === 'confirmed' ? 'Confirmada' : 'Borrador'}</Badge>
        <dl className="summary-grid"><div><dt>Referencia</dt><dd>{view.purchase.documentReference ?? 'Sin referencia'}</dd></div><div><dt>Líneas guardadas</dt><dd>{view.lines.length}</dd></div><div><dt>Importe guardado</dt><dd>S/ {decimalLabel(receiptTotal(view.lines), 2)}</dd></div></dl>
      </div></Panel>}>
    {(starting || receipt.id || supplierPending) && <SuppliersPanel selected={supplier} select={setSupplier} disabled={receipt.locked || directLocked || Boolean(receipt.id)} onBusyChange={setSupplierBusy} receiptSupplierId={view?.purchase.supplierId} />}
    {directEditor && continuous && !intakeComplete && <div className="operation-actions">
      <Button variant="secondary" disabled={directLocked || supplierBusy || supplierPending} aria-pressed={xml} onClick={() => setXml(true)}>Importar XML</Button>
      {xml && <Button variant="quiet" disabled={supplierPending} onClick={() => setXml(false)}>Volver a la compra manual</Button>}
    </div>}
    {directEditor && continuous && !intakeComplete && (xml || parameters.has('ubl')) &&
      <div hidden={!xml}><SupplierUblReceipt continuous openPurchase={showReceipt} /></div>}
    {directEditor && <Panel hidden={Boolean(xml)}><div className="operation-body">
      <PurchaseTermsFields value={termsDraft} change={setTermsDraft} disabled={directLocked} />
      <TextField label="Referencia del comprobante (opcional)" value={reference} maxLength={256} disabled={directLocked} onChange={event => setReference(event.target.value)} />
      {terms === null && <p className="form-support">Completa los datos de compra. Crédito requiere proveedor y vencimiento. Un comprobante estructurado requiere un proveedor con RUC.</p>}
      {continuous ? <PurchaseLineGrid key={directEditorVersion} initialProductId={initialProductId} initialDetail={initialDetail} supplierId={supplier?.id} disabled={receipt.locked || directLocked || directDenied || supplierBusy || supplierPending} post={receive} postingDisabled={terms === null} />
        : <ReceiptEditor key={directEditorVersion} initialProductId={initialProductId} disabled={receipt.locked || directLocked || directDenied || supplierBusy || supplierPending} replacing={false} direct={receive} postingDisabled={terms === null} />}
    </div></Panel>}
    {!directEditor && !directLocked && starting && !receipt.id && !receipt.pending && <Panel><form className="operation-body" aria-label="Nueva recepción" onSubmit={event => { event.preventDefault(); if (supplierPending || supplierBusy) return; setEdit(false); void receipt.create(supplier?.id ?? null, reference.trim() || null) }}><h2>Referencia y borrador</h2>
      <TextField label="Referencia del comprobante (opcional)" value={reference} maxLength={256} onChange={event => setReference(event.target.value)} hint="Te ayudará a encontrar esta recepción." />
      <div className="operation-actions"><Button type="submit" disabled={receipt.locked || supplierBusy || supplierPending}>Continuar con productos y lotes</Button>
        <HelpPopover label="Sobre el borrador"><p>El stock ingresa al confirmar la recepción. Preparar el borrador no registra existencias.</p></HelpPopover>
      </div>
    </form></Panel>}
    {view && <Panel><div className="operation-body">{!(view.purchase.status === 'draft' && (edit || !view.lines.length)) && <PurchaseReview key={view.purchase.id} view={view} disabled={receipt.locked || directLocked} confirm={() => void receipt.confirm()} />}
      {view.purchase.status === 'confirmed' && view.purchase.paymentCondition === 'credit' && w.access.role === 'owner' && <PurchasePaymentPanel key={view.purchase.id} purchaseId={view.purchase.id} />}
      {!view.fromSupplierInvoice && view.purchase.status === 'draft' && view.lines.length > 0 && !edit && <Button variant="secondary" disabled={receipt.locked || directLocked} onClick={() => setEdit(true)}>Editar líneas del borrador</Button>}
      {!view.fromSupplierInvoice && view.purchase.status === 'draft' && (view.lines.length === 0 || edit) && <ReceiptEditor key={view.purchase.id} initialProductId={initialProductId} disabled={receipt.locked || directLocked} replacing={view.lines.length > 0} save={lines => { void receipt.save(lines)?.then(saved => { if (saved) setEdit(false) }) }} />}
    </div></Panel>}
      </EditorLayout>
    </div>
  </div>
}
