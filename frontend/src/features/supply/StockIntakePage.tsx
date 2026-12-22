import { useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ClipboardList, Pencil } from 'lucide-react'
import { useSearchParams } from 'react-router'
import { ApiErrorState, isUuid, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from '../catalog'
import { purchasingApi, StockIntakeGrid, SuppliersPanel, invalidateSupplyReads } from '../purchasing'
import type { IntakeAllocation, IntakeDetail, IntakeKind, IntakeLineInput, Supplier } from '../purchasing'
import { dateOnly, tenantKey } from '../../shared/api/contracts'
import { add, compare, decimalInput, decimalLabel, maximumQuantity, multiply, zero } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { Dialog } from '../../shared/ui/Dialog'
import { FormGrid } from '../../shared/ui/FormLayout'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { PageControls } from '../../shared/ui/PageControls'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'
import { QuantityField } from '../../shared/ui/NumericFields'
import { DatePicker } from '../../shared/ui/TemporalFields'
import { SelectField, SmartSearch, TextField } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'

const businessDates = new Intl.DateTimeFormat('sv-SE', { timeZone: 'America/Lima', year: 'numeric', month: '2-digit', day: '2-digit' })
const one = new JsonNumber('1')
const negativeOne = new JsonNumber('-1')

export function StockIntakePage({ initialProductId, history }: { initialProductId?: string; history?: ReactNode }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const queryClient = useQueryClient()
  const api = http ? purchasingApi(http) : null
  const [params, setParams] = useSearchParams()
  const entry = params.get('ingreso')
  const entryId = isUuid(entry) ? entry : undefined
  const creating = params.get('nueva') === '1' || Boolean(initialProductId)
  const distributing = Boolean(entryId) && params.get('distribuir') === '1'
  const key = `${w.session.userId}/${w.access.membershipId}/${w.tenantId}`
  const receipt = usePostedDocument(`medipos-stock-intake/${key}`, (id, signal) => api!.recoverIntake(w, id, false, signal), Boolean(api))
  const allocation = usePostedDocument(`medipos-stock-intake-distribution/${key}`, (id, signal) => api!.recoverIntake(w, id, true, signal), Boolean(api))
  const expiration = usePostedDocument(`medipos-stock-intake-expiration/${key}`, (id, signal) => api!.recoverIntakeExpiration(w, id, signal), Boolean(api))
  const [kind, setKind] = useState<IntakeKind>(params.get('origen') === 'opening' ? 'existing' : 'purchase')
  const [date, setDate] = useState(() => businessDates.format(new Date(w.access.evaluatedAtUtc)))
  const [reference, setReference] = useState('')
  const [supplier, selectSupplier] = useState<Supplier | null>(null)
  const [supplierBusy, setSupplierBusy] = useState(false)
  const audience = [w.session.userId, w.access.membershipId]
  const busy = receipt.busy || allocation.busy || expiration.busy || supplierBusy
  const pending = Boolean(receipt.pending || allocation.pending || expiration.pending || params.has('supplierPending'))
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
  useNavigationProtection({ busy, pending })
  const confirmed = allocation.verified || receipt.verified || expiration.verified
  useEffect(() => {
    if (!confirmed) return
    void queryClient.invalidateQueries({ queryKey: tenantKey({ tenantId: w.tenantId }, 'stock-intakes') })
    void queryClient.invalidateQueries({ queryKey: tenantKey({ tenantId: w.tenantId }, 'stock-intake') })
    invalidateSupplyReads(queryClient, w.tenantId)
  }, [confirmed, queryClient, w.tenantId, w.branchId])

  function open(id: string, distribute = false) {
    setParams(new URLSearchParams({ ingreso: id, ...(distribute ? { distribuir: '1' } : {}) }))
  }
  function create(lines: IntakeLineInput[]) {
    if (!api || busy || pending) return
    void receipt.submit((id, signal) => api.receiveIntake(w, { kind, date: dateOnly(date), supplierId: supplier?.id ?? null,
      documentReference: reference.trim() || null, lines }, id, signal))
  }
  return <section className="operations">
    <PageHeader icon={ClipboardList} title={distributing ? 'Distribuir ingreso' : entryId ? 'Detalle del ingreso' : creating ? 'Nuevo ingreso' : 'Compras e ingresos'}
      action={creating || entryId
        ? <Button variant="secondary" disabled={busy || pending} onClick={() => setParams({})}>Volver a ingresos</Button>
        : <Button disabled={busy || pending || !api} onClick={() => {
          setKind('purchase'); setReference(''); selectSupplier(null)
          setDate(businessDates.format(new Date(w.access.evaluatedAtUtc))); setParams({ nueva: '1' })
        }}>Nuevo ingreso</Button>} />
    {[{ operation: receipt, name: 'Ingreso' }, { operation: allocation, name: 'Distribución' }, { operation: expiration, name: 'Vencimiento' }].map(({ operation, name }) =>
      (operation.pending || operation.error != null) && <Panel key={name} className="operation-body">
        {operation.error != null && <ApiErrorState error={operation.error} />}
        {operation.pending && <><h2>{operation.verified ? 'Operación confirmada' : `${name} por conciliar`}</h2>
          {operation.verified
            ? <Button onClick={() => void operation.open(id => open(id))}>Ver ingreso confirmado</Button>
            : <Button disabled={!api || busy} onClick={() => void operation.recover()}>Consultar constancia original</Button>}</>}
      </Panel>)}
    {entryId ? <>
      {detail.isPending && <p role="status">Consultando ingreso…</p>}
      {detail.isError && <ApiErrorState error={detail.error} retry={() => void detail.refetch()} />}
      {detail.data && !detail.isError && <IntakeDetailPane key={detail.data.intake.id} detail={detail.data}
        distributing={distributing} disabled={busy || pending} openDetail={() => open(entryId)} reviseExpiration={(line, date, reason) => {
          if (!api || busy || pending) return
          void expiration.submit((request, signal) => api.reviseIntakeExpiration(w, entryId, line.id,
            { expectedRevision: line.expirationRevision, expiration: date ? dateOnly(date) : null, reason }, request, signal))
        }} openDistribution={() => open(entryId, true)}
        submit={rows => { if (api && !busy && !pending) void allocation.submit((request, signal) =>
          api.distributeIntake(w, entryId, detail.data.intake.version, rows, request, signal)) }} />}
    </> : creating ? <>
      <Panel className="operation-body"><FormGrid columns={3}>
        <DatePicker label="Fecha de ingreso" required value={date} onChange={event => setDate(event.target.value)} disabled={busy || pending} />
        <SelectField label="Tipo de ingreso" value={kind} disabled={busy || pending}
          onChange={event => setKind(event.target.value === 'existing' ? 'existing' : 'purchase')}>
          <option value="purchase">Compra</option><option value="existing">Mercadería existente</option>
        </SelectField>
        <TextField label="Referencia del documento (opcional)" value={reference} maxLength={256} disabled={busy || pending}
          onChange={event => setReference(event.target.value)} />
      </FormGrid></Panel>
      <SuppliersPanel compact selected={supplier} select={selectSupplier} disabled={receipt.busy || Boolean(receipt.pending)} onBusyChange={setSupplierBusy} />
      <Panel className="operation-body">
        {initialProductId && initial.isPending && <p role="status">Consultando producto…</p>}
        {initial.isError && <ApiErrorState error={initial.error} retry={() => void initial.refetch()} />}
        {(!initialProductId || initial.data) && <StockIntakeGrid key={initialProductId ?? 'new'} initial={initial.data} kind={kind}
          disabled={!api || busy || pending || !date} post={create} />}
      </Panel>
    </> : <><IntakeHistory open={open} />{history}</>}
  </section>
}

function IntakeHistory({ open }: { open: (id: string, distribute?: boolean) => void }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const [draft, setDraft] = useState('')
  const [search, setSearch] = useState('')
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) })
  const history = useQuery({
    queryKey: tenantKey(w, 'stock-intakes', w.session.userId, w.access.membershipId, offset, search),
    queryFn: ({ signal }) => purchasingApi(http!).intakeHistory(w, offset, search, signal), enabled: Boolean(http),
  })
  return <DataSection toolbar={<SmartSearch label="Buscar ingreso" placeholder="Proveedor o referencia" maxLength={128}
    value={draft} onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />}
    footer={<PageControls offset={offset} count={history.data?.length} busy={history.isFetching} change={setOffset} />}>
    {history.isPending && <p role="status">Consultando ingresos…</p>}
    {history.isError && <ApiErrorState error={history.error} retry={() => void history.refetch()} />}
    {history.isSuccess && !history.data.length && <p>{search ? 'Sin ingresos que coincidan.' : 'Aún no hay ingresos registrados.'}</p>}
    {history.isSuccess && history.data.length > 0 && <DataTable label="Historial de ingresos" density="compact">
      <thead><tr><th scope="col">Ingreso</th><th scope="col">Fecha</th><th scope="col">Proveedor</th>
        <th scope="col">Total</th><th scope="col">Estado</th><th scope="col">Acción</th></tr></thead>
      <tbody>{history.data.map(row => <tr key={row.id}>
        <th scope="row">{row.documentReference ?? row.id.slice(0, 8).toUpperCase()}</th>
        <td><DateText value={row.date} dateOnly /></td><td>{row.supplierName ?? 'Sin proveedor'}</td>
        <td>{row.total ? `S/ ${decimalLabel(row.total, 2)}` : 'Sin costo completo'}</td>
        <td><Badge tone={row.isDistributed ? 'success' : 'info'}>{row.isDistributed ? 'Ingresado' : 'Distribución pendiente'}</Badge></td>
        <td><Button variant="quiet" size="sm" onClick={() => open(row.id, !row.isDistributed)}>
          {row.isDistributed ? 'Ver detalle' : 'Distribuir'}
        </Button></td>
      </tr>)}</tbody>
    </DataTable>}
  </DataSection>
}

function IntakeDetailPane({ detail, distributing, disabled, submit, openDistribution, openDetail, reviseExpiration }: {
  detail: IntakeDetail; distributing: boolean; disabled: boolean
  submit: (rows: IntakeAllocation[]) => void; openDistribution: () => void; openDetail: () => void
  reviseExpiration: (line: IntakeDetail['lines'][number], date: string, reason: string) => void
}) {
  const w = useTenantWorkspace()
  const directory = useBranchDirectory(w.tenantId, w.session)
  const [selected, setSelected] = useState<string[]>([])
  const [amounts, setAmounts] = useState<Record<string, string>>({})
  const [baseUnits, setBaseUnits] = useState<Record<string, boolean>>({})
  const [arrived, setArrived] = useState(false)
  const [editingLot, setEditingLot] = useState<IntakeDetail['lines'][number] | null>(null)
  const branches = directory.data?.filter(branch => selected.includes(branch.id)) ?? []
  const rows = detail.lines.map(line => {
    const inBaseUnits = Boolean(baseUnits[line.id])
    const received = inBaseUnits ? line.quantityBase : line.quantity
    const inputs = branches.map(branch => {
      const raw = amounts[`${line.id}/${inBaseUnits}/${branch.id}`] ?? ''
      const amount = raw ? decimalInput(raw, maximumQuantity, 0, true) : zero
      return { branchId: branch.id, raw, amount }
    })
    const total = inputs.reduce((sum, row) => row.amount ? add(sum, row.amount) : sum, zero)
    const remaining = add(received, multiply(total, negativeOne))
    const allocations = inputs.flatMap(row => row.amount && compare(row.amount, zero) > 0 ? [
      { lineId: line.id, branchId: row.branchId, quantity: row.amount, inBaseUnits },
    ] : [])
    return { line, total, remaining, allocations, inBaseUnits, valid: inputs.every(row => row.amount !== null) && compare(total, received) === 0 }
  })
  return <Panel className="operation-body">
    <dl className="data-summary">
      <div><dt>Ingreso</dt><dd>{detail.intake.documentReference ?? detail.intake.id.slice(0, 8).toUpperCase()}</dd></div>
      <div><dt>Fecha</dt><dd><DateText value={detail.intake.date} dateOnly /></dd></div>
      <div><dt>Proveedor</dt><dd>{detail.intake.supplierName ?? 'Sin proveedor'}</dd></div>
      <div><dt>Estado</dt><dd>{detail.intake.isDistributed ? 'Ingresado' : 'Distribución pendiente'}</dd></div>
    </dl>
    {distributing && !detail.intake.isDistributed ? <>
      <Button variant="quiet" disabled={disabled} onClick={openDetail}>Ver partidas</Button>
      {directory.isError && <ApiErrorState error={directory.error} retry={() => void directory.refetch()} />}
      {directory.isPending && <p role="status">Consultando sucursales…</p>}
      <fieldset className="operation-actions" disabled={disabled}><legend>Sucursales de destino</legend>
        {directory.data?.map(branch => <label className="form-choice" key={branch.id}>
          <input type="checkbox" checked={selected.includes(branch.id)} onChange={event => {
            setSelected(current => event.target.checked ? [...current, branch.id] : current.filter(id => id !== branch.id)); setArrived(false)
          }} /> {branch.name}
        </label>)}
      </fieldset>
      <DataTable label="Distribución por partida">
        <thead><tr><th scope="col">Partida</th>{branches.map(branch => <th key={branch.id} scope="col">{branch.name}</th>)}
          <th scope="col">Asignado</th><th scope="col">Restante</th></tr></thead>
        <tbody>{rows.map(({ line, total, remaining, inBaseUnits }) => <tr key={line.id}>
          <th scope="row">{line.productName}<div className="data-caption">{line.lotCode} · {decimalLabel(line.quantity)} {line.unitName}
            {compare(line.conversionToBase, one) !== 0 && ` · ${decimalLabel(line.conversionToBase)} base por presentación`}</div>
            {compare(line.conversionToBase, one) !== 0 && <SelectField label={`Unidad de reparto de ${line.lotCode}`}
              disabled={disabled} value={inBaseUnits ? 'base' : 'presentation'}
              onChange={event => { setBaseUnits(current => ({ ...current, [line.id]: event.target.value === 'base' })); setArrived(false) }}>
              <option value="presentation">{line.unitName}</option><option value="base">Unidad base</option>
            </SelectField>}</th>
          {branches.map(branch => <td key={branch.id}><QuantityField integer allowZero disabled={disabled}
            label={`${line.lotCode} en ${branch.name}`} value={amounts[`${line.id}/${inBaseUnits}/${branch.id}`] ?? ''}
            onChange={event => { setAmounts(current => ({ ...current, [`${line.id}/${inBaseUnits}/${branch.id}`]: event.target.value })); setArrived(false) }} /></td>)}
          <td>{decimalLabel(total)}</td><td>{compare(remaining, zero) < 0 ? 'Supera la cantidad' : decimalLabel(remaining)}</td>
        </tr>)}</tbody>
      </DataTable>
      <label className="form-choice"><input type="checkbox" checked={arrived} disabled={disabled || !rows.every(row => row.valid)}
        onChange={event => setArrived(event.target.checked)} /> Confirmo que la mercadería está disponible en las sucursales indicadas</label>
      <Button disabled={disabled || !arrived || !rows.every(row => row.valid)}
        onClick={() => submit(rows.flatMap(row => row.allocations))}>Confirmar distribución</Button>
    </> : <>
      <DataTable label="Partidas del ingreso" density="compact">
        <thead><tr><th scope="col">Producto</th><th scope="col">Partida</th><th scope="col">Lote fabricante</th><th scope="col">Vencimiento</th>
          <th scope="col">Cantidad</th><th scope="col">Costo por presentación</th><th scope="col">Acción</th></tr></thead>
        <tbody>{detail.lines.map(line => <tr key={line.id}><th scope="row">{line.productName}</th><td>{line.lotCode}</td>
          <td>{line.manufacturerBatch ?? '—'}</td><td><DateText value={line.expiration} dateOnly /></td>
          <td>{decimalLabel(line.quantity)} {line.unitName}</td><td>{line.cost ? `S/ ${decimalLabel(line.cost, 2)}` : 'Desconocido'}</td>
          <td><IconButton size="sm" disabled={disabled} onClick={() => setEditingLot(line)}
            label={`Corregir vencimiento de ${line.lotCode}`} title="Corregir vencimiento"><Pencil size={16} aria-hidden="true" /></IconButton></td></tr>)}</tbody>
      </DataTable>
      {!detail.intake.isDistributed && <Button disabled={disabled} onClick={openDistribution}>Distribuir</Button>}
      {detail.destinations.length > 0 && <details><summary>Sucursales de destino</summary><ul>{detail.destinations.map(row => <li key={`${row.lineId}/${row.branchId}`}>
        {detail.lines.find(line => line.id === row.lineId)?.lotCode} · {directory.data?.find(branch => branch.id === row.branchId)?.name ?? 'Sucursal histórica'} · {decimalLabel(row.quantityBase)} base
      </li>)}</ul></details>}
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
  const ref = useRef<HTMLDialogElement>(null)
  const original = line.expiration ?? ''
  const [date, changeDate] = useState(original)
  const [reason, changeReason] = useState('')
  const valid = date !== original && (date || !line.manufacturerBatch) && reason.trim().length > 0
  useEffect(() => { ref.current?.showModal() }, [])
  return <Dialog dialogRef={ref} label="Corregir vencimiento" className="task-dialog task-dialog-sm" onRequestClose={close}>
    <form className="task-dialog-body" onSubmit={event => { event.preventDefault(); if (valid) submit(date, reason.trim()) }}>
      <h2>Corregir vencimiento</h2>
      <p>{line.productName} · {line.lotCode}</p>
      <DatePicker label="Fecha de vencimiento" value={date} onChange={event => changeDate(event.target.value)} required={Boolean(line.manufacturerBatch)} />
      <TextField label="Motivo" value={reason} maxLength={512} required onChange={event => changeReason(event.target.value)} />
      <div className="form-actions">
        <Button variant="secondary" onClick={close}>Cancelar</Button>
        <Button type="submit" disabled={!valid}>Guardar corrección</Button>
      </div>
    </form>
  </Dialog>
}
