import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { ClipboardList } from 'lucide-react'
import { ApiErrorState, isUuid, useRuntime, useTenantWorkspace, useWorkspace } from '../access'
import { ChooseOperationBranch } from '../branches'
import { catalogApi } from '../catalog'
import { inventoryApi } from '../inventory'
import { purchasingApi } from '../purchasing'
import type { PurchaseDistributionAllocation, PurchasePriceChange, Supplier } from '../purchasing'
import { PurchaseHistory } from '../purchasing'
import { PurchaseLineGrid } from '../purchasing'
import { PurchasePaymentPanel } from '../purchasing'
import { PurchaseReview } from '../purchasing'
import { PurchaseTermsFields } from '../purchasing'
import { emptyTerms, readTerms } from '../purchasing'
import type { ReceiptLine } from '../purchasing'
import { OutstandingPurchases, PurchaseCostsDirectory } from '../purchasing'
import { OwnerSupplierEditor, SuppliersPanel } from '../purchasing'
import { usePurchaseReceipt } from '../purchasing'
import { useSuppliers } from '../purchasing'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { scopedKey } from '../../shared/api/contracts'
import { invalidateSupplyReads } from '../purchasing'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { Button } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { decimalLabel } from '../../shared/api/decimal'
import { Notice } from '../../shared/ui/Notice'
import { PageControls } from '../../shared/ui/PageControls'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'
import { SectionTabs } from '../../shared/ui/SectionTabs'
import { SelectField, SmartSearch, TextField } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { SupplierDocumentArchive } from './SupplierDocumentArchive'
import '../../shared/styles/operations.css'

const sections = [{ id: 'entries', label: 'Ingresos' }, { id: 'suppliers', label: 'Proveedores' },
  { id: 'costs', label: 'Costos' }, { id: 'payables', label: 'Pendientes' }] as const
type Section = typeof sections[number]['id']
type Origin = 'purchase' | 'opening'

export function SupplyPage() {
  const w = useTenantWorkspace()
  const [params] = useSearchParams()
  const raw = params.get('producto')
  const productId = isUuid(raw) ? raw : undefined
  if (w.access.role !== 'owner' && w.access.role !== 'pharmacist') return <Notice tone="warning">Abastecimiento requiere acceso de operación.</Notice>
  if (w.branch) return <BranchSupply key={w.branchId} productId={productId} />
  const target = new URLSearchParams({ nueva: '1' })
  if (productId) target.set('producto', productId)
  if (params.get('origen') === 'opening') target.set('origen', 'opening')
  return <section className="operations">
    <PageHeader icon={ClipboardList} title="Abastecimiento" />
    <Panel className="operation-body"><ChooseOperationBranch path={`abastecimiento?${target}`} action="Registrar ingreso en la sucursal" /></Panel>
    <SupplyDirectory />
  </section>
}

function SupplyDirectory({ open, openingId, openOpening }: { open?: (id: string) => void; openingId?: string; openOpening?: (id: string) => void }) {
  const w = useTenantWorkspace()
  const [section, setSection] = useState<Section>('entries')
  const [offset, setOffset] = useState(0)
  const [draftSearch, setDraftSearch] = useState('')
  const [search, setSearch] = useState('')
  useDebouncedCommit(draftSearch.trim(), search, () => { setSearch(draftSearch.trim()); setOffset(0) })
  const [provider, setProvider] = useState<Supplier>()
  const [editingSupplier, setEditingSupplier] = useState<Supplier | null>()
  const [includeInactive, setIncludeInactive] = useState(false)
  const [showArchive, setShowArchive] = useState(false)
  const [showOpenings, setShowOpenings] = useState(false)
  const suppliers = useSuppliers(offset, section === 'suppliers' && !provider, search, includeInactive)
  return <Panel className="operation-body"><SectionTabs label="Secciones de abastecimiento"
    items={w.access.role === 'owner' ? sections : sections.slice(0, 2)} value={section} change={setSection}>
    {section === 'entries' ? <>
      <PurchaseHistory open={open} />
      {openOpening && w.access.role === 'owner' && <details open={openingId ? true : undefined}
        onToggle={event => setShowOpenings(event.currentTarget.open)}>
        <summary>Aperturas de existencias</summary>
        {(showOpenings || openingId) && <OpeningHistory id={openingId} open={openOpening} />}
      </details>}
      {open && <details onToggle={event => setShowArchive(event.currentTarget.open)}>
        <summary>Comprobantes históricos</summary>
        {showArchive && <SupplierDocumentArchive open={open} />}
      </details>}
    </>
      : section === 'costs' ? <PurchaseCostsDirectory />
      : section === 'payables' ? <OutstandingPurchases open={open} />
      : provider ? <div className="operation-body">
        <Button variant="quiet" onClick={() => setProvider(undefined)}>Volver a proveedores</Button>
        <h2>{provider.name}</h2>
        <p>{provider.ruc ?? 'Sin RUC registrado'} · {provider.contact ?? 'Sin contacto'}</p>
        <h3>Historial de ingresos</h3>
        <PurchaseHistory open={open} supplierId={provider.id} />
        {w.access.role === 'owner' && <>
          <h3>Costos por producto</h3>
          <PurchaseCostsDirectory supplierId={provider.id} />
          <h3>Obligaciones pendientes</h3>
          <OutstandingPurchases open={open} supplierId={provider.id} />
        </>}
      </div> : <>
        <div className="operation-actions">
          <SmartSearch label="Buscar proveedor por nombre o RUC" value={draftSearch} maxLength={128}
            onChange={event => setDraftSearch(event.target.value)} onClear={() => setDraftSearch('')} />
          <label><input type="checkbox" checked={includeInactive} onChange={event => { setIncludeInactive(event.target.checked); setOffset(0) }} /> Mostrar inactivos</label>
          <Button onClick={() => setEditingSupplier(null)}>Nuevo proveedor</Button>
        </div>
        {w.access.role === 'owner' && <OwnerSupplierEditor key={editingSupplier?.id ?? (editingSupplier === null ? 'new' : 'closed')}
          editing={editingSupplier} close={() => { setEditingSupplier(undefined); void suppliers.refetch() }} />}
        {suppliers.isError && <ApiErrorState error={suppliers.error} />}
        {suppliers.isPending && <p role="status">Consultando proveedores…</p>}
        {suppliers.data?.length === 0 && <p>No se encontraron proveedores.</p>}
        {Boolean(suppliers.data?.length) && <DataTable label="Proveedores de la botica" density="compact">
          <thead><tr><th scope="col">Proveedor</th><th scope="col">RUC</th><th scope="col">Contacto</th><th scope="col">Estado</th><th scope="col">Acciones</th></tr></thead>
          <tbody>{suppliers.data?.map(row => <tr key={row.id}><th scope="row">{row.name}</th><td>{row.ruc ?? 'No informado'}</td>
            <td>{row.contact ?? 'Sin contacto'}</td>
            <td>{row.isActive ? 'Activo' : 'Inactivo'}</td>
            <td><Button variant="quiet" onClick={() => setProvider(row)}>Ver proveedor</Button>
              {row.revision !== undefined && <Button variant="quiet" onClick={() => setEditingSupplier(row)} aria-label={`Editar proveedor ${row.name}`}>Editar</Button>}
            </td></tr>)}</tbody>
        </DataTable>}
        <PageControls offset={offset} count={suppliers.data?.length} busy={suppliers.isFetching} change={setOffset} />
      </>}
  </SectionTabs></Panel>
}

function OpeningHistory({ id, open }: { id?: string; open: (id: string) => void }) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const key = [w.session.userId, w.access.membershipId] as const
  const history = useQuery({ queryKey: scopedKey(w, 'inventory-openings', ...key, offset),
    queryFn: ({ signal }) => inventoryApi(http!).openings(w, offset, signal), enabled: Boolean(http && !id) })
  const detail = useQuery({ queryKey: scopedKey(w, 'inventory-openings', ...key, id),
    queryFn: ({ signal }) => inventoryApi(http!).opening(w, id!, signal), enabled: Boolean(http && id) })
  const active = id ? detail : history
  if (active.isError) return <ApiErrorState error={active.error} />
  if (active.isPending) return <p role="status">Consultando aperturas…</p>
  if (id && detail.data) return <div className="operation-body">
    <Button variant="quiet" onClick={() => open('')}>Ver todas las aperturas</Button>
    <h3>{detail.data.document.reference}</h3>
    <p>Apertura confirmada · <DateText value={detail.data.document.createdAt} /></p>
    <DataTable label="Líneas de apertura" density="compact">
      <thead><tr><th scope="col">Producto</th><th scope="col">Cantidad base</th><th scope="col">Costo base</th>
        <th scope="col">Lote</th><th scope="col">Vencimiento</th></tr></thead>
      <tbody>{detail.data.lines.map(line => <tr key={line.id}><th scope="row">{line.productName}</th>
        <td>{decimalLabel(line.quantityBase)}</td><td>S/ {decimalLabel(line.unitCostBase, 4)}</td>
        <td>{line.batchNumber ?? 'Sin lote registrado'}</td><td><DateText value={line.expirationDate} dateOnly /></td></tr>)}</tbody>
    </DataTable>
  </div>
  return <>
    {history.data?.length ? <DataTable label="Historial de aperturas" density="compact">
      <thead><tr><th scope="col">Referencia</th><th scope="col">Fecha</th><th scope="col">Acción</th></tr></thead>
      <tbody>{history.data.map(row => <tr key={row.id}><th scope="row">{row.reference}</th>
        <td><DateText value={row.createdAt} /></td><td><Button variant="quiet" onClick={() => open(row.id)}>Ver apertura</Button></td></tr>)}</tbody>
    </DataTable> : <p>No hay aperturas en esta página.</p>}
    <PageControls offset={offset} count={history.data?.length} busy={history.isFetching} change={setOffset} />
  </>
}

function BranchSupply({ productId }: { productId?: string }) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const api = http ? purchasingApi(http) : null
  const inventory = http ? inventoryApi(http) : null
  const client = useQueryClient()
  const [params, setParams] = useSearchParams()
  const purchase = usePurchaseReceipt()
  const [origin, setOrigin] = useState<Origin>(() => w.access.role === 'owner' && params.get('origen') === 'opening' ? 'opening' : 'purchase')
  const [reference, setReference] = useState('')
  const [supplier, setSupplier] = useState<Supplier | null>(null)
  const [termsDraft, setTermsDraft] = useState(emptyTerms)
  const [supplierBusy, setSupplierBusy] = useState(false)
  const [replaceDraft, setReplaceDraft] = useState(false)
  const [acknowledged, setAcknowledged] = useState(false)
  const supplierPending = params.has('supplierPending')
  const identity = `${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`
  const receiving = usePostedDocument(`medipos-receipt-v1/${identity}`, (id, signal) => api!.recoverReceipt(w, id, signal), Boolean(api))
  const opening = usePostedDocument(`medipos-inventory-opening/${identity}`, (id, signal) => inventory!.recoverOpening(w, id, signal), Boolean(inventory) && w.access.role === 'owner')
  const busy = receiving.busy || opening.busy || supplierBusy || purchase.busy
  const pending = Boolean(receiving.pending || opening.pending || supplierPending || purchase.pending)
  useNavigationProtection({ busy, pending })
  const editing = params.get('nueva') === '1' || Boolean(productId) || supplierPending
  const detail = useQuery({ queryKey: scopedKey(w, 'catalog-detail', w.session.userId, w.access.membershipId, productId),
    queryFn: ({ signal }) => catalogApi(http!).detail(w, productId!, signal), enabled: Boolean(http && editing && productId) })
  const terms = termsDraft.enabled ? readTerms(termsDraft, Boolean(supplier), supplier?.ruc) : undefined
  const isOpening = origin === 'opening'
  function returnToIncome() { setReplaceDraft(false); setParams(new URLSearchParams()) }
  function start() {
    purchase.startNew()
    setOrigin('purchase')
    setReference('')
    setSupplier(null)
    setTermsDraft(emptyTerms)
    setParams(new URLSearchParams({ nueva: '1' }))
  }
  const verified = receiving.verified || opening.verified
  const { tenantId, branchId } = w
  useEffect(() => {
    if (verified) invalidateSupplyReads(client, tenantId, branchId)
  }, [verified, client, tenantId, branchId])
  function post(lines: ReceiptLine[], prices?: PurchasePriceChange[], distribution?: PurchaseDistributionAllocation[], dispatchNow?: boolean) {
    if (!api || !inventory || busy || pending || !lines.length ||
      lines.some(line => !/^[1-9]\d{0,9}$/.test(line.revision) || Number(line.revision) > 4294967295)) return
    if (isOpening) {
      if (!reference.trim() || w.access.role !== 'owner' || lines.some(line => !line.productCode)) return
      void opening.submit((id, signal) => inventory.receiveReviewedOpening(w, reference.trim(), lines.map(line => ({
        productCode: line.productCode!, productUnitId: line.input.productUnitId, expectedProductVersion: Number(line.revision),
        quantity: line.input.quantity, unitCost: line.input.unitCost, batchNumber: line.input.batchNumber, expirationDate: line.input.expirationDate,
      })), id, signal, distribution, dispatchNow))
    } else if (terms !== null) {
      const rows = lines.map(line => ({ line: line.input, expectedProductVersion: Number(line.revision) }))
      void receiving.submit((id, signal) => api.receive(w, supplier?.id ?? null, reference.trim() || null,
        rows, id, signal, terms, prices, distribution, dispatchNow))
    }
  }
  const view = purchase.server?.purchase.id.toLowerCase() === purchase.id.toLowerCase() ? purchase.server : null
  const rawOpening = params.get('apertura')
  return <section className="operations">
    <PageHeader icon={ClipboardList} title={editing && !purchase.id ? 'Nuevo ingreso' : 'Abastecimiento'}
      action={editing || purchase.id ? <Button variant="quiet" disabled={busy || pending || purchase.locked} onClick={returnToIncome}>Volver a ingresos</Button>
        : <Button disabled={busy || pending || !api} onClick={start}>Nuevo ingreso</Button>} />
    {[{ label: 'Recepción', operation: receiving, visit: (id: string) => {
      setParams(new URLSearchParams({ purchase: id }))
    } }, { label: 'Apertura', operation: opening, visit: (id: string) => {
      setParams(new URLSearchParams({ apertura: id }))
    } }].map(({ label, operation, visit }) => <div key={label}>
      {operation.error != null && <ApiErrorState error={operation.error} />}
      {operation.pending && <Panel className="operation-body"><h2>{operation.verified ? `${label} confirmada` : `${label} por conciliar`}</h2>
        {operation.verified ? <Button onClick={() => void operation.open(visit)}>{label === 'Recepción' ? 'Ver recepción confirmada' : 'Ver apertura confirmada'}</Button>
          : <Button disabled={busy || !http} onClick={() => void operation.recover()}>Consultar constancia de {label.toLowerCase()}</Button>}
      </Panel>}
    </div>)}
    {purchase.error != null && <ApiErrorState error={purchase.error} title="No pudimos completar la operación de compra"
      retry={purchase.id && !purchase.pending ? () => void purchase.consult() : undefined} />}
    {purchase.notice && <p role="status">{purchase.notice}</p>}
    {purchase.creationPending ? <Panel className="operation-body"><h2>Alta de borrador por conciliar</h2>
      <Button disabled={busy} onClick={() => void purchase.recoverCreation()}>Consultar constancia del alta</Button>
    </Panel> : purchase.pending ? <Panel className="operation-body"><h2>Recepción por conciliar</h2>
      {purchase.id ? <Button disabled={busy} onClick={() => void purchase.consult()}>Consultar la recepción original</Button>
        : <PurchaseHistory open={id => void purchase.consult(id)} />}
      {view && <PurchaseReview view={view} disabled confirm={() => {}} />}
      {view && purchase.pending === 'lines' && <>
        <label><input type="checkbox" checked={acknowledged} onChange={event => setAcknowledged(event.target.checked)} /> Verifiqué el resultado del registro original y la finalización de la solicitud.</label>
        <Button disabled={!acknowledged || busy} onClick={() => { purchase.acknowledge(); setAcknowledged(false) }}>Continuar tras conciliación</Button>
      </>}
    </Panel> : purchase.id ? view ? <Panel className="operation-body">
      {replaceDraft && view.purchase.status === 'draft' && !view.fromSupplierInvoice ? <>
        <p>Captura todas las líneas que debe conservar este borrador.</p>
        <PurchaseLineGrid historicalDraft disabled={purchase.locked} postingDisabled={false}
          post={lines => void purchase.save(lines.map(line => line.input))?.then(saved => { if (saved) setReplaceDraft(false) })} />
      </> : <>
      <PurchaseReview view={view} disabled={purchase.locked} confirm={() => void purchase.confirm()} />
      {view.purchase.status === 'draft' && !view.fromSupplierInvoice &&
        <Button variant="secondary" disabled={purchase.locked} onClick={() => setReplaceDraft(true)}>Reemplazar líneas del borrador</Button>}
      {view.purchase.status === 'confirmed' && view.purchase.paymentCondition === 'credit' && w.access.role === 'owner' &&
        <PurchasePaymentPanel purchaseId={purchase.id} />}
      </>}
    </Panel> : purchase.error == null && <p role="status">Consultando ingreso…</p> : editing ? <>
      <Panel className="operation-body">
        {w.access.role === 'owner' && <SelectField label="Origen de la mercadería" value={origin} disabled={busy || pending}
          onChange={event => setOrigin(event.target.value === 'opening' ? 'opening' : 'purchase')}>
          <option value="purchase">Compra</option><option value="opening">Apertura de existencias</option>
        </SelectField>}
        <TextField label={isOpening ? 'Referencia de apertura' : 'Referencia del comprobante (opcional)'}
          required={isOpening} maxLength={256} value={reference} disabled={busy || pending} onChange={event => setReference(event.target.value)} />
        {!isOpening && <PurchaseTermsFields value={termsDraft} change={setTermsDraft} disabled={busy || pending} />}
        {terms === null && !isOpening && <p className="form-support">Completa los datos del comprobante. El crédito requiere proveedor y fecha de vencimiento.</p>}
      </Panel>
      {(!isOpening || supplierPending) && <SuppliersPanel selected={supplier} select={setSupplier} disabled={busy || Boolean(receiving.pending || opening.pending)} onBusyChange={setSupplierBusy} />}
      <Panel className="operation-body">
        {detail.isError && <ApiErrorState error={detail.error} />}
        {!productId || detail.data ? <PurchaseLineGrid key={productId ?? 'search'} initialDetail={detail.data} opening={isOpening} supplierId={supplier?.id}
          disabled={busy || pending || !api} postingDisabled={isOpening ? !reference.trim() : terms === null} post={post} />
          : !detail.isError && <p role="status">Consultando producto y presentaciones…</p>}
      </Panel>
    </> : <SupplyDirectory open={id => setParams(new URLSearchParams({ purchase: id }))}
      openingId={isUuid(rawOpening) ? rawOpening : undefined}
      openOpening={id => setParams(id ? new URLSearchParams({ apertura: id }) : new URLSearchParams())} />}
  </section>
}
