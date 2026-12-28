import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { useEffect, useEffectEvent, useId, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ArrowLeftRight, CalendarPlus, ClipboardList, Eye, Maximize, Minimize, PackageOpen, Pencil } from 'lucide-react'
import { Link, useSearchParams } from 'react-router'
import { ApiErrorState, isUuid, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from '../catalog'
import { intakeKindLabel, purchasingApi, PurchaseWorkbookActions, StockIntakeGrid, SuppliersPanel, invalidateSupplyReads } from '../purchasing'
import type { IntakeAllocation, IntakeDetail, IntakeGridStatus, IntakeReviewLine, IntakeWorkbookPreview, Supplier } from '../purchasing'
import { dateOnly, tenantKey } from '../../shared/api/contracts'
import { add, compare, decimalInput, decimalLabel, divide, maximumQuantity, multiply, zero } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { ActionMenu } from '../../shared/ui/ActionMenu'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { EmptyState } from '../../shared/ui/States'
import { DateText } from '../../shared/ui/DateText'
import { FormFooter, FormGrid } from '../../shared/ui/FormLayout'
import { Modal } from '../../shared/ui/Modal'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { PageControls } from '../../shared/ui/PageControls'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'
import { QuantityField } from '../../shared/ui/NumericFields'
import { DatePicker } from '../../shared/ui/TemporalFields'
import { SelectField, SmartSearch, TextField } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { useToast } from '../../shared/ui/toastContext'

const businessDates = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Lima', year: 'numeric', month: '2-digit', day: '2-digit' })
const one = new JsonNumber('1')
const negativeOne = new JsonNumber('-1')
const steps = ['Proveedor', 'Datos', 'Productos'] as const
const emptySummary: IntakeGridStatus = { count: 0, invalid: 0, unknownCost: 0, total: '0.00', ready: false }

export function StockIntakePage({ initialProductId }: { initialProductId?: string }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const queryClient = useQueryClient()
  const api = http ? purchasingApi(http) : null
  const [params, setParams] = useSearchParams()
  const entry = params.get('ingreso')
  const entryId = isUuid(entry) ? entry : undefined
  const supplierPending = params.has('supplierPending')
  const catalogPending = params.has('catalogPending')
  const creating = params.get('nueva') === '1' || Boolean(initialProductId) || supplierPending || catalogPending
  const distributing = Boolean(entryId) && params.get('distribuir') === '1'
  const key = `${w.session.userId}/${w.access.membershipId}/${w.tenantId}`
  const receipt = usePostedDocument(`medipos-stock-intake/${key}`, (id, signal) => api!.recoverIntake(w, id, false, signal), Boolean(api))
  const allocation = usePostedDocument(`medipos-stock-intake-distribution/${key}`, (id, signal) => api!.recoverIntake(w, id, true, signal), Boolean(api), true)
  const expiration = usePostedDocument(`medipos-stock-intake-expiration/${key}`, (id, signal) => api!.recoverIntakeExpiration(w, id, signal), Boolean(api))
  const defaultNature = params.get('origen') === 'opening' ? 'existing' : 'purchase'
  const [date, setDate] = useState(() => businessDates.format(new Date(w.access.evaluatedAtUtc)))
  const [identifier, setIdentifier] = useState<string>()
  const [supplier, selectSupplier] = useState<Supplier | null>(null)
  const [supplierBusy, setSupplierBusy] = useState(false)
  const [excelBusy, setExcelBusy] = useState(false)
  const [initialPreview, setInitialPreview] = useState<IntakeWorkbookPreview>()
  const opening = defaultNature === 'existing'
  const wizardTitle = opening ? intakeKindLabel.existing : 'Nuevo ingreso'
  const [step, setStep] = useState(() => catalogPending ? 2 : opening ? 1 : 0)
  const [expanded, setExpanded] = useState(false)
  const [summary, setSummary] = useState(emptySummary)
  const [createdProducts, setCreatedProducts] = useState(0)
  const [confirmedId, setConfirmedId] = useState<string>()
  const stepHeading = useRef<HTMLHeadingElement>(null)
  const formId = useId()
  const toast = useToast()
  const directory = useBranchDirectory(w.tenantId, w.session)
  const audience = [w.session.userId, w.access.membershipId]
  const busy = receipt.busy || allocation.busy || expiration.busy || supplierBusy || excelBusy
  const pending = Boolean(receipt.pending || allocation.pending || expiration.pending || supplierPending || catalogPending)
  const detail = useQuery({
    queryKey: tenantKey(w, 'stock-intake', ...audience, entryId),
    queryFn: ({ signal }) => api!.intake(w, entryId!, signal),
    enabled: Boolean(api && entryId),
  })
  const initial = useQuery({
    queryKey: tenantKey(w, 'catalog-detail', ...audience, initialProductId),
    queryFn: ({ signal }) => catalogApi(http!).ownerDetail(w, initialProductId!, signal),
    enabled: Boolean(http && creating && initialProductId),
  })
  const suggested = useQuery({
    queryKey: tenantKey(w, 'stock-intake-identifier', ...audience, date),
    queryFn: ({ signal }) => api!.intakeIdentifier(w, date, signal),
    enabled: Boolean(api && creating && step >= 1 && date && date > '0001-01-01' && date < '9999-12-31'),
  })
  useNavigationProtection({ busy, pending })
  const confirmed = allocation.verified || receipt.verified || expiration.verified
  useEffect(() => {
    if (!confirmed) return
    void queryClient.invalidateQueries({ queryKey: tenantKey({ tenantId: w.tenantId }, 'stock-intakes') })
    void queryClient.invalidateQueries({ queryKey: tenantKey({ tenantId: w.tenantId }, 'stock-intake') })
    void queryClient.invalidateQueries({ queryKey: tenantKey({ tenantId: w.tenantId }, 'stock-intake-identifier') })
    invalidateSupplyReads(queryClient, w.tenantId)
  }, [confirmed, queryClient, w.tenantId, w.branchId])

  useEffect(() => {
    if (!creating) return
    const target = stepHeading.current
    target?.closest('.task-dialog-body')?.scrollTo?.(0, 0)
    target?.focus()
  }, [creating, step])

  function open(id: string, distribute = false) {
    setParams(new URLSearchParams({ ingreso: id, ...(distribute ? { distribuir: '1' } : {}) }))
  }
  function create(lines: IntakeReviewLine[]) {
    if (!api || busy || pending || !lines.length || !directory.data?.length) return
    void receipt.submit((id, signal) => api.receiveIntake(w, { date: dateOnly(date), supplierId: opening ? null : supplier?.id ?? null,
      identifier: identifier?.trim() || null, lines: lines.map(row => row.input) }, id, signal))
  }
  function start(preview?: IntakeWorkbookPreview) {
    setInitialPreview(preview); setIdentifier(undefined); selectSupplier(null); setStep(0); setExpanded(false); setSummary(emptySummary); setCreatedProducts(0)
    setDate(businessDates.format(new Date(w.access.evaluatedAtUtc)))
    setParams({ nueva: '1' })
  }
  function closeWizard() {
    if (createdProducts) toast('success', 'Los productos creados siguen en el catálogo sin stock de este ingreso.')
    setParams({})
  }
  function visitConfirmed(id: string) {
    setConfirmedId(id)
    setParams({})
    toast('success', 'Ingreso registrado.')
  }
  const conclude = useEffectEvent(() => { void receipt.open(visitConfirmed) })
  useEffect(() => {
    if (creating && receipt.verified && !receipt.busy) conclude()
  }, [creating, receipt.verified, receipt.busy])
  function finishDistribution() {
    void allocation.open(id => {
      setConfirmedId(id)
      void queryClient.invalidateQueries({ queryKey: tenantKey(w, 'stock-intake', ...audience, id) })
      open(id)
      toast('success', 'Distribución confirmada.')
    })
  }
  const concludeDistribution = useEffectEvent(finishDistribution)
  useEffect(() => {
    if (allocation.verified && !allocation.busy) concludeDistribution()
  }, [allocation.verified, allocation.busy])
  const pendingIntake = creating && Boolean(receipt.pending)
  const identifierInput = identifier ?? suggested.data ?? ''
  const firstStep = opening ? 1 : 0
  const previous = () => setStep(value => Math.max(firstStep, value - 1))
  const next = () => setStep(value => value + 1)
  return <section className="operations">
    <PageHeader icon={ClipboardList} eyebrow="" title="Compras e ingresos"
      action={<div className="operation-actions">
          <Button disabled={busy || pending || !api} onClick={() => start()}>Nuevo ingreso</Button>
          <ActionMenu label="Excel">
            <PurchaseWorkbookActions disabled={busy || pending || creating || !api} intakeKind="purchase" busyChange={setExcelBusy}
              imported={preview => { start(preview); return '' }} />
          </ActionMenu>
        </div>} />
    {[{ operation: receipt, name: 'Ingreso' }, { operation: allocation, name: 'Distribución' }, { operation: expiration, name: 'Vencimiento' }].map(({ operation, name }) =>
      !(creating && operation === receipt) && !(entryId && (operation === allocation || operation === expiration)) &&
      (operation.pending || operation.error != null) && !(operation === allocation && operation.verified && !operation.error) && <Panel key={name} className="operation-body">
        {operation.error != null && <ApiErrorState error={operation.error} />}
        {operation.pending && <><h2>{operation.verified ? 'Operación confirmada' : `${name} por conciliar`}</h2>
          {operation.verified
            ? <Button onClick={() => operation === allocation ? finishDistribution() : void operation.open(operation === receipt ? visitConfirmed : id => open(id))}>Ver ingreso confirmado</Button>
            : <Button disabled={!api || busy} onClick={() => void operation.recover()}>Consultar constancia original</Button>}</>}
      </Panel>)}
    <IntakeHistory confirmedId={confirmedId}
      open={open} start={!busy && !pending && api ? () => start() : undefined} />
    {entryId && <Modal open size="lg" title={distributing ? 'Distribuir ingreso' : 'Detalle del ingreso'} icon={ClipboardList}
      busy={allocation.busy || expiration.busy} recovery={Boolean(allocation.pending || expiration.pending)}
      dockedActions cancelLabel={distributing ? 'Cancelar' : 'Cerrar'} compactFeedback={Boolean(allocation.verified)} onClose={() => setParams({})}>
      {allocation.error != null && <ApiErrorState error={allocation.error} />}
      {allocation.pending && (allocation.verified
        ? allocation.error != null && <Button onClick={finishDistribution}>Ver ingreso confirmado</Button>
        : !allocation.busy && <Button disabled={busy} onClick={() => void allocation.recover()}>Consultar constancia original</Button>)}
      {expiration.error != null && <ApiErrorState error={expiration.error} />}
      {expiration.pending && (expiration.verified
        ? <Button onClick={() => void expiration.open(id => open(id))}>Ver vencimiento confirmado</Button>
        : <Button disabled={busy} onClick={() => void expiration.recover()}>Consultar constancia de vencimiento</Button>)}
      {(detail.isPending || (!distributing && detail.isFetching && confirmedId === entryId)) && <p role="status">Consultando ingreso…</p>}
      {detail.isError && <ApiErrorState error={detail.error} retry={() => void detail.refetch()} />}
      {detail.data && !detail.isError && (distributing || !detail.isFetching || confirmedId !== entryId) && <IntakeDetailPane key={detail.data.intake.id} detail={detail.data}
        distributing={distributing} disabled={busy || pending} reviseExpiration={(line, date, reason) => {
          if (!api || busy || pending) return
          void expiration.submit((request, signal) => api.reviseIntakeExpiration(w, entryId, line.id,
            { expectedRevision: line.expirationRevision, expiration: date ? dateOnly(date) : null, reason }, request, signal))
        }} openDistribution={() => open(entryId, true)}
        submit={rows => { if (api && !busy && !pending) void allocation.submit(async (request, signal) => {
          const posted = await api.distributeIntake(w, entryId, detail.data.intake.version, rows, request, signal)
          if (posted.id !== entryId) throw new Error('La constancia no corresponde a este ingreso.')
          return posted
        }) }} />}
    </Modal>}
    {creating && <Modal open title={wizardTitle} size={expanded ? 'editor' : 'lg'} icon={ClipboardList} onClose={closeWizard}
      busy={busy} recovery={pendingIntake || supplierPending || catalogPending}
      headingActions={<IconButton className="intake-expand" label={expanded ? 'Reducir asistente' : 'Ampliar asistente'}
        onClick={() => setExpanded(!expanded)}>{expanded ? <Minimize size={20} /> : <Maximize size={20} />}</IconButton>}
      progress={<ol className="intake-progress" aria-label="Pasos del ingreso" data-opening={opening || undefined}>{steps.slice(firstStep).map((label, index) =>
        <li key={label} aria-current={step === index + firstStep ? 'step' : undefined}><span>{index + 1}</span><strong>{label}</strong></li>)}</ol>}
      footer={pendingIntake ? receipt.verified
        ? <Button onClick={() => void receipt.open(visitConfirmed)}>Ver ingreso confirmado</Button>
        : <Button disabled={busy || !api} onClick={() => void receipt.recover()}>Consultar constancia original</Button>
        : <>
          {step === 2 && <div className="intake-total" role="status">
            <span>{summary.count} {summary.count === 1 ? 'partida' : 'partidas'}{summary.invalid > 0 && <strong className="field-error"> · {summary.invalid} por corregir</strong>}</span>
            <strong>{summary.unknownCost || summary.invalid ? 'Total conocido' : 'Total'} S/ {summary.total}</strong>
            {summary.unknownCost > 0 && <small>{summary.unknownCost} con costo desconocido</small>}
          </div>}
          {step > firstStep && <Button variant="secondary" disabled={busy || pending} onClick={previous}>Anterior</Button>}
          {step === 0 ? <>
            {supplier?.isActive && <Button key="supplier-next" disabled={busy || pending} onClick={next}>Continuar con el proveedor</Button>}
            <Button key="supplier-none" variant={supplier ? 'secondary' : 'primary'} disabled={busy || pending}
              onClick={() => { selectSupplier(null); next() }}>Continuar sin proveedor</Button>
          </>
            : step === 1 ? <Button key="details-next" disabled={busy || pending} type="submit" form={formId + '-datos'}>Siguiente</Button>
              : <Button disabled={busy || pending || !summary.ready || !directory.isSuccess || !directory.data.length || !api}
                type="submit" form={formId}>Guardar ingreso</Button>}
        </>}>
      <h3 className="sr-only" ref={stepHeading} tabIndex={-1}>{steps[step]}</h3>
      {receipt.error != null && <ApiErrorState error={receipt.error} />}
      {pendingIntake && <p role="status">{receipt.verified ? 'Ingreso registrado.' : 'Ingreso por conciliar'}</p>}
      {!opening && <div hidden={step !== 0}>
        <SuppliersPanel compact wizard selected={supplier} select={selectSupplier} choose={row => { selectSupplier(row); next() }}
          disabled={receipt.busy || Boolean(receipt.pending)} onBusyChange={setSupplierBusy} />
      </div>}
      <form id={formId + '-datos'} hidden={step !== 1} onSubmit={event => { event.preventDefault(); if (!busy && !pending) next() }}>
        <FormGrid columns={2}>
          <DatePicker label="Fecha de ingreso" required min="0001-01-02" max="9999-12-30" value={date}
            onChange={event => setDate(event.target.value)} disabled={busy || pending} />
          <TextField label="Identificador de ingreso" value={identifierInput} maxLength={64} disabled={busy || pending}
            pattern="[A-Za-z0-9][A-Za-z0-9 ._\/\-]*" placeholder="Automático"
            hint="Puedes editarlo o dejarlo vacío para generar uno al guardar."
            onChange={event => setIdentifier(event.target.value)} />
        </FormGrid>
        {suggested.isError && <ApiErrorState error={suggested.error} title="No pudimos consultar la sugerencia" retry={() => void suggested.refetch()} />}
      </form>
      <div hidden={step !== 2} className="intake-product-step">
        <dl className="intake-document-caption">
          <div><dt>Identificador</dt><dd>{identifier?.trim() || (identifier === undefined && suggested.data) || 'Automático al guardar'}</dd></div>
          <div><dt>Fecha</dt><dd><DateText value={date} dateOnly /></dd></div>
          {!opening && <div><dt>Proveedor</dt><dd>{supplier?.name ?? 'Sin proveedor'}</dd></div>}
        </dl>
        {initialProductId && initial.isPending && <p role="status">Consultando producto…</p>}
        {initial.isError && <ApiErrorState error={initial.error} retry={() => void initial.refetch()} />}
        {(!initialProductId || initial.data) && <StockIntakeGrid key={initialProductId ?? 'new'} initial={initial.data} defaultNature={defaultNature}
          formId={formId} initialPreview={initialPreview} onCreated={() => setCreatedProducts(count => count + 1)} onBusyChange={setExcelBusy}
          onSummary={setSummary} needsDistribution={(directory.data?.length ?? 0) > 1}
          disabled={!api || receipt.busy || pending || !date} save={create} />}
        {directory.isError ? <ApiErrorState error={directory.error} retry={() => void directory.refetch()} />
          : directory.isPending ? <p role="status">Consultando sucursales…</p>
          : <p>{directory.data.length === 1 ? `El stock se asignará a ${directory.data[0]?.name}.`
            : directory.data.length > 1 ? 'La mercadería quedará pendiente de distribución por sucursal.' : 'Se requiere una sucursal activa.'}</p>}
      </div>
    </Modal>}
  </section>
}

function IntakeHistory({ open, start, confirmedId }: {
  open: (id: string, distribute?: boolean) => void; start?: () => void; confirmedId?: string
}) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const [draft, setDraft] = useState('')
  const [search, setSearch] = useState('')
  const [date, setDate] = useState('')
  const [range, setRange] = useState(false)
  const [until, setUntil] = useState('')
  const invalidRange = Boolean(until && (!date || until < date))
  const searching = draft.trim() !== search
  const term = search
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) })
  const history = useQuery({
    queryKey: tenantKey(w, 'stock-intakes', w.session.userId, w.access.membershipId, offset, term, date, until),
    queryFn: ({ signal }) => purchasingApi(http!).intakeHistory(w, offset, term, date, until, signal),
    enabled: Boolean(http && !invalidRange && !searching),
  })
  const lastOffset = history.data && Math.max(0, Math.ceil(history.data.total / 10) - 1) * 10
  if (lastOffset !== undefined && offset > lastOffset) setOffset(lastOffset)
  const rows = invalidRange || searching || history.isError ? undefined : history.data
  return <DataSection density="compact" toolbar={<div className="intake-history-filters">
    <SmartSearch label="Buscar ingreso" placeholder="Proveedor o identificador" maxLength={128}
      value={draft} onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />
    <DatePicker label={range ? 'Desde' : 'Fecha'} value={date} onChange={event => {
      setDate(event.target.value); setOffset(0)
      if (!event.target.value) { setUntil(''); setRange(false) }
    }} />
    {range && <DatePicker label="Hasta" min={date} value={until} onChange={event => { setUntil(event.target.value); setOffset(0) }} />}
    <Button size="sm" variant="secondary" disabled={!date} aria-pressed={range}
      onClick={() => { setRange(!range); setUntil(''); setOffset(0) }}><CalendarPlus size={16} aria-hidden="true" />{range ? 'Día único' : 'Usar rango'}</Button>
    {(draft || date) && <Button size="sm" variant="quiet" onClick={() => {
      setDraft(''); setSearch(''); setDate(''); setUntil(''); setRange(false); setOffset(0)
    }}>Limpiar filtros</Button>}
    {history.data?.hasArchive && <Link className="button quiet button-sm" to="?archivo=1">Archivo y obligaciones</Link>}
  </div>}
    footer={rows && <PageControls size={10} offset={offset} total={rows.total} busy={history.isFetching} change={setOffset} />}>
    {!http ? <p>Se requiere una conexión HTTPS con MediPOS.</p>
      : invalidRange ? <p role="alert">La fecha Hasta debe ser igual o posterior a Desde.</p>
      : searching || history.isPending ? <p role="status">Consultando ingresos…</p>
      : history.isError && <ApiErrorState error={history.error} retry={() => void history.refetch()} />}
    {rows?.total === 0 && <EmptyState title={search || date ? 'Sin ingresos que coincidan' : 'Aún no hay ingresos registrados'}
      description={search || date ? 'Ajusta el término o la fecha de búsqueda.' : 'Registra los productos y partidas de tu primer ingreso.'}
      action={!search && !date && start && <Button onClick={start}>Registrar primer ingreso</Button>} />}
    {Boolean(rows?.rows.length) && <DataTable label="Historial de ingresos" density="compact" layout="directory" tableClassName="intake-history" contained>
      <thead><tr><th scope="col">Identificador</th><th scope="col">Fecha</th><th scope="col">Proveedor</th>
        <th scope="col" className="table-number">Total conocido</th><th scope="col">Distribución</th><th scope="col" className="table-action">Acciones</th></tr></thead>
      <tbody>{rows?.rows.map(row => <tr key={`${row.source}/${row.id}`} data-intake-confirmed={confirmedId === row.id || undefined}>
        <th scope="row">{row.identifier ?? row.id}
          <div className="data-caption">{row.nature ? intakeKindLabel[row.nature] :
            row.source === 'intake' ? 'Sin tipo registrado' : intakeKindLabel[row.source === 'opening' ? 'existing' : 'purchase']}</div>
        </th>
        <td><DateText value={row.date} dateOnly /></td><td>{row.supplierName ?? 'Sin proveedor'}</td>
        <td className="table-number">{row.total ? `${row.currency === 'PEN' ? 'S/' : row.currency ?? ''} ${decimalLabel(row.total, 2)}` : row.hasUnknownCost ? 'Costo desconocido' : 'Sin total registrado'}
          {row.total && row.hasUnknownCost && <div className="data-caption">Importe parcial</div>}</td>
        <td>{row.distribution ? <Badge tone={row.distribution === 'distributed' ? 'success' : 'info'}>
          {row.distribution === 'distributed' ? 'Distribuido' : 'Pendiente'}</Badge> : 'Sin estado registrado'}</td>
        <td className="table-action">{row.source === 'intake' ? <div className="operation-actions intake-history-actions">
          <Button variant="quiet" size="sm" aria-label="Ver" title="Ver" onClick={() => open(row.id)}>
            <Eye size={17} aria-hidden="true" /><span>Ver</span>
          </Button>
          {row.distribution === 'pending' && <Button variant="secondary" size="sm" aria-label="Distribuir" title="Distribuir" onClick={() => open(row.id, true)}>
            <PackageOpen size={17} aria-hidden="true" /><span>Distribuir</span>
          </Button>}
        </div> : <Link className="button quiet button-sm"
          to={`/boticas/${w.tenantId}/sucursales/${row.branchId}/abastecimiento?${row.source === 'opening' ? 'apertura' : 'purchase'}=${row.id}`}>Ver</Link>}</td>
      </tr>)}</tbody>
    </DataTable>}
  </DataSection>
}

function IntakeDetailPane({ detail, distributing, disabled, submit, openDistribution, reviseExpiration }: {
  detail: IntakeDetail; distributing: boolean; disabled: boolean
  submit: (rows: IntakeAllocation[]) => void; openDistribution: () => void
  reviseExpiration: (line: IntakeDetail['lines'][number], date: string, reason: string) => void
}) {
  const w = useTenantWorkspace()
  const directory = useBranchDirectory(w.tenantId, w.session)
  const [amounts, setAmounts] = useState<Record<string, string>>({})
  const [baseUnits, setBaseUnits] = useState<Record<string, boolean>>(() => Object.fromEntries(detail.lines.map(line => [
    line.id, decimalLabel(line.quantity).includes('.') && !decimalLabel(line.quantityBase).includes('.'),
  ])))
  const [confirming, setConfirming] = useState(false)
  const [editingLot, setEditingLot] = useState<IntakeDetail['lines'][number] | null>(null)
  const [conversionError, setConversionError] = useState('')
  const columns = useRef<HTMLDivElement>(null)
  const branches = directory.data ?? []
  const rows = detail.lines.map(line => {
    const inBaseUnits = Boolean(baseUnits[line.id])
    const received = inBaseUnits ? line.quantityBase : line.quantity
    const inputs = branches.map(branch => {
      const raw = amounts[`${line.id}/${branch.id}`] ?? ''
      const amount = raw ? decimalInput(raw, maximumQuantity, 0, true) : zero
      return { branchId: branch.id, raw, amount }
    })
    const total = inputs.reduce((sum, row) => row.amount ? add(sum, row.amount) : sum, zero)
    const remaining = add(received, multiply(total, negativeOne))
    const allocations = inputs.flatMap(row => row.amount && compare(row.amount, zero) > 0 ? [
      { lineId: line.id, branchId: row.branchId, quantity: row.amount, inBaseUnits },
    ] : [])
    return { line, remaining, allocations, inBaseUnits, valid: branches.length > 0 && inputs.every(row => row.amount !== null) && compare(total, received) === 0 }
  })
  const valid = directory.isSuccess && rows.length > 0 && rows.every(row => row.valid)
  function changeUnit(line: IntakeDetail['lines'][number], inBase: boolean) {
    const received = inBase ? line.quantity : line.quantityBase
    if (decimalLabel(received).includes('.')) {
      setConversionError(`La cantidad de ${line.productName} solo se puede repartir en la unidad actual.`)
      return
    }
    const converted = { ...amounts }
    for (const branch of branches) {
      const key = `${line.id}/${branch.id}`
      if (!converted[key]) continue
      const amount = decimalInput(converted[key]!, maximumQuantity, 0, true)
      const next = amount && (inBase ? divide(amount, line.conversionToBase, 0, 'nearest') : multiply(amount, line.conversionToBase))
      if (!amount || !next || !decimalInput(decimalLabel(next), maximumQuantity, 0, true) ||
        inBase && compare(multiply(next, line.conversionToBase), amount) !== 0) {
        setConversionError(`Las cantidades de ${line.productName} no se pueden convertir en cantidades enteras equivalentes.`)
        return
      }
      converted[key] = decimalLabel(next)
    }
    setAmounts(converted); setConversionError('')
    setBaseUnits(current => ({ ...current, [line.id]: !inBase }))
  }
  const linesById = new Map(detail.lines.map(line => [line.id, line]))
  return <Panel className={distributing ? 'operation-body' : 'operation-body intake-detail'}>
    <dl className="intake-document-caption">
      <div><dt>Ingreso</dt><dd>{detail.intake.identifier ?? detail.intake.documentReference ?? detail.intake.id}</dd></div>
      <div><dt>Fecha</dt><dd><DateText value={detail.intake.date} dateOnly /></dd></div>
      <div><dt>Proveedor</dt><dd>{detail.intake.supplierName ?? 'Sin proveedor'}</dd></div>
      <div><dt>Tipo de ingreso</dt><dd>{intakeKindLabel[detail.intake.kind]}</dd></div>
      <div><dt>Estado</dt><dd>{detail.intake.isDistributed ? 'Ingresado' : 'Distribución pendiente'}</dd></div>
    </dl>
    {distributing && !detail.intake.isDistributed ? <>
      {directory.isError && <ApiErrorState error={directory.error} retry={() => void directory.refetch()} />}
      {directory.isPending && <p role="status">Consultando sucursales…</p>}
      {conversionError && <p className="field-error" role="alert">{conversionError}</p>}
      {branches.length > 1 && <div className="operation-actions intake-branch-tools" data-many={branches.length > 4 || undefined}>
        <SelectField label="Ir a sucursal" value="" disabled={disabled} onChange={event => {
          const region = columns.current?.querySelector<HTMLElement>('.data-table')
          const heading = region?.querySelector<HTMLElement>(`[data-branch="${CSS.escape(event.target.value)}"]`)
          if (!region || !heading) return
          const cell = heading.getBoundingClientRect()
          region.scrollLeft += cell.left - region.getBoundingClientRect().left - (region.clientWidth - cell.width) / 2
        }}><option value="">Elige una sucursal</option>
          {branches.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
        </SelectField>
        {branches.length > 4 && <InfoAccordion heading="Resumen de asignaciones" description="Partidas asignadas a cada sucursal.">
          <DataTable label="Partidas por sucursal" density="compact">
            <thead><tr><th scope="col">Sucursal</th><th scope="col">Partidas asignadas</th></tr></thead>
            <tbody>{branches.map(branch => {
              const assigned = rows.filter(row => row.allocations.some(item => item.branchId === branch.id)).length
              return <tr key={branch.id}><th scope="row">{branch.name}</th><td>{assigned}</td></tr>
            })}</tbody>
          </DataTable>
        </InfoAccordion>}
      </div>}
      <div ref={columns} className="intake-distribution-frame">
      <DataTable label="Distribución por partida" density="compact" tableClassName="intake-distribution" contained>
        <thead><tr><th scope="col">Producto</th><th scope="col">Recibido</th>
          {branches.map(branch => <th key={branch.id} scope="col" data-branch={branch.id}>{branch.name}</th>)}
          <th scope="col" className="table-number">Por repartir</th></tr></thead>
        <tbody>{rows.map(({ line, remaining, inBaseUnits }) => <tr key={line.id}>
          <th scope="row">{line.productName}<div className="data-caption">{line.manufacturerBatch ? `Lote ${line.manufacturerBatch}` : line.lotCode}
            {line.expiration && <> · Vence <DateText value={line.expiration} dateOnly /></>}</div></th>
          <td><div className="intake-row-actions">
            <span>{decimalLabel(inBaseUnits ? line.quantityBase : line.quantity)} {inBaseUnits ? 'unidades de venta' : line.unitName}</span>
            {compare(line.conversionToBase, one) !== 0 && <IconButton size="sm" disabled={disabled || confirming}
              label={`Repartir ${line.lotCode} en ${inBaseUnits ? line.unitName : 'unidades de venta'}`}
              title={inBaseUnits ? 'Repartir en presentaciones de ingreso' : 'Repartir en unidades de venta'}
              onClick={() => changeUnit(line, inBaseUnits)}><ArrowLeftRight size={16} /></IconButton>}
          </div>
            {compare(line.conversionToBase, one) !== 0 && <div className="data-caption">{line.unitName} × {decimalLabel(line.conversionToBase)} unidades de venta</div>}
          </td>
          {branches.map(branch => {
            const key = `${line.id}/${branch.id}`
            const raw = amounts[key] ?? ''
            const limit = add(remaining, decimalInput(raw, maximumQuantity, 0, true) ?? zero)
            return <td key={branch.id}><QuantityField integer allowZero restrictCharacters disabled={disabled || confirming}
              label={`${line.lotCode} en ${branch.name}`} value={raw}
              onChange={event => {
                const next = event.target.value
                const amount = next ? decimalInput(next, maximumQuantity, 0, true) : zero
                if (!amount || (next && compare(amount, limit) > 0)) {
                  setConversionError(`En ${branch.name}, el máximo para ${line.lotCode} es ${decimalLabel(limit)} en la unidad elegida.`)
                  return
                }
                setAmounts(current => ({ ...current, [key]: next })); setConversionError('')
              }} /></td>
          })}
          <td className="table-number">{compare(remaining, zero) < 0 ? <span className="field-error">Excede {decimalLabel(multiply(remaining, negativeOne))}</span> : decimalLabel(remaining)}</td>
        </tr>)}</tbody>
      </DataTable>
      </div>
      <FormFooter docked>
        <Button disabled={disabled || !valid || confirming} onClick={() => setConfirming(true)}>Confirmar distribución</Button>
      </FormFooter>
      {confirming && <Modal open title="Confirmar llegada de la mercadería" size="sm" onClose={() => setConfirming(false)} cancelLabel="Volver"
        footer={<Button disabled={disabled || !valid} onClick={() => {
          if (disabled || !valid) return
          setConfirming(false)
          submit(rows.flatMap(row => row.allocations))
        }}>Confirmar llegada y distribuir</Button>}>
        <p>Confirma que la mercadería ya está físicamente en las sucursales indicadas. Al continuar se registrarán las existencias.</p>
      </Modal>}
    </> : <>
      <DataTable label="Partidas del ingreso" density="compact">
        <thead><tr><th scope="col">Producto</th><th scope="col">Partida</th><th scope="col">Tipo de ingreso</th><th scope="col">Lote fabricante</th><th scope="col">Vencimiento</th>
          <th scope="col">Cantidad</th><th scope="col">Costo por presentación</th><th scope="col">Acción</th></tr></thead>
        <tbody>{detail.lines.map(line => <tr key={line.id}><th scope="row">{line.productName}</th><td>{line.lotCode}</td>
          <td>{line.nature ? intakeKindLabel[line.nature] : detail.intake.kind === 'mixed' ? 'Sin tipo registrado' : intakeKindLabel[detail.intake.kind]}</td>
          <td>{line.manufacturerBatch ?? '—'}</td><td><DateText value={line.expiration} dateOnly /></td>
          <td>{decimalLabel(line.quantity)} {line.unitName}</td><td>{line.cost ? `S/ ${decimalLabel(line.cost, 2)}` : 'Costo desconocido'}</td>
          <td><IconButton size="sm" disabled={disabled} onClick={() => setEditingLot(line)}
            label={`Corregir vencimiento de ${line.lotCode}`} title="Corregir vencimiento"><Pencil size={16} aria-hidden="true" /></IconButton></td></tr>)}</tbody>
      </DataTable>
      {!detail.intake.isDistributed && <Button disabled={disabled} onClick={openDistribution}>Distribuir</Button>}
      {detail.destinations.length > 0 && <InfoAccordion heading="Sucursales de destino" description="Cantidades recibidas por sucursal y partida.">
        <DataTable label="Detalle por destino" density="compact">
          <thead><tr><th scope="col">Producto</th><th scope="col">Partida</th><th scope="col">Sucursal</th><th scope="col" className="table-number">Cantidad</th></tr></thead>
          <tbody>{detail.destinations.map(row => {
            const line = linesById.get(row.lineId)
            return <tr key={`${row.lineId}/${row.branchId}`}>
              <th scope="row">{line?.productName ?? 'Producto histórico'}</th><td>{line?.lotCode ?? '—'}</td>
              <td>{directory.data?.find(branch => branch.id === row.branchId)?.name ?? 'Sucursal histórica'}</td>
              <td className="table-number">{decimalLabel(row.quantityBase)} {line && compare(line.conversionToBase, one) === 0 ? line.unitName : 'unidades base'}</td>
            </tr>
          })}</tbody>
        </DataTable>
      </InfoAccordion>}
    </>}
    {editingLot && <IntakeExpirationDialog line={editingLot} close={() => setEditingLot(null)} submit={(date, reason) => {
      reviseExpiration(editingLot, date, reason)
      setEditingLot(null)
    }} />}
  </Panel>
}

function IntakeExpirationDialog({ line, close, submit }: {
  line: IntakeDetail['lines'][number]; close: () => void; submit: (date: string, reason: string) => void
}) {
  const formId = useId()
  const original = line.expiration ?? ''
  const [date, changeDate] = useState(original)
  const [reason, changeReason] = useState('')
  const valid = date !== original && (date || !line.manufacturerBatch) && reason.trim().length > 0
  return <Modal open size="sm" title="Corregir vencimiento" description={`${line.productName} · ${line.lotCode}`}
    cancelLabel="Cancelar" onClose={close} footer={<Button type="submit" form={formId} disabled={!valid}>Guardar corrección</Button>}>
    <form id={formId} onSubmit={event => { event.preventDefault(); if (valid) submit(date, reason.trim()) }}>
      <FormGrid columns={1}>
        <DatePicker label="Fecha de vencimiento" value={date} onChange={event => changeDate(event.target.value)} required={Boolean(line.manufacturerBatch)} />
        <TextField label="Motivo" value={reason} maxLength={512} required onChange={event => changeReason(event.target.value)} />
      </FormGrid>
    </form>
  </Modal>
}
