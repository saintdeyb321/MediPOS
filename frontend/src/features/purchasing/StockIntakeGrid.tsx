import { useEffect, useEffectEvent, useId, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { AlertTriangle, CopyPlus, Pencil, Trash2 } from 'lucide-react'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { catalogApi, ContextualProductDialog, InlineProductLookup } from '../catalog'
import type { ProductDetail } from '../catalog'
import { dateOnly, tenantKey } from '../../shared/api/contracts'
import { add, compare, decimalLabel, isSystemDecimal, multiply, roundEven2, systemDecimalInput, zero } from '../../shared/api/decimal'
import { ActionMenu } from '../../shared/ui/ActionMenu'
import { Button, IconButton } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { FormGrid } from '../../shared/ui/FormLayout'
import { Modal } from '../../shared/ui/Modal'
import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { DatePicker } from '../../shared/ui/TemporalFields'
import { SelectField, TextField } from '../../shared/ui/TextField'
import type { IntakeKind, IntakeLineInput, WorkbookLine } from './api'
import { PurchaseWorkbookActions } from './PurchaseWorkbookActions'
import './purchaseGrid.css'

const maximumLines = 200
type Row = { key: string; detail: ProductDetail; unitId: string; quantity: string; cost: string; batch: string; expiration: string; dated: boolean; nature: IntakeKind }
export type IntakeReviewLine = { input: IntakeLineInput; productName: string; unitName: string; key: string }
export type IntakeWorkbookPreview = { products: ProductDetail[]; lines: WorkbookLine[] }

function makeRow(detail: ProductDetail, nature: IntakeKind, imported?: WorkbookLine): Row {
  const units = detail.units.filter(unit => unit.isActive)
  return {
    key: crypto.randomUUID(), detail, unitId: imported?.unitId ?? (units.length === 1 ? units[0]!.id : ''),
    quantity: imported?.quantity ?? '', cost: imported?.cost ?? '', batch: imported?.batch ?? '',
    expiration: imported?.expiration ?? '', dated: Boolean(imported?.expiration), nature: imported?.nature ?? nature,
  }
}

function prepare(row: Row, needsDistribution: boolean): IntakeReviewLine | null {
  const product = row.detail.product
  const medicine = product.productType === 'medicine'
  const unit = row.detail.units.find(item => item.id === row.unitId && item.isActive)
  const quantity = systemDecimalInput(row.quantity)
  const cost = row.cost.trim() ? systemDecimalInput(row.cost, true) : null
  const revision = row.detail.revision
  if (!unit || !product.isActive || !quantity || !/^[1-9]\d{0,9}$/.test(revision) || Number(revision) > 4294967295 ||
    !isSystemDecimal(multiply(quantity, unit.conversionToBase)) || (row.nature === 'purchase' || row.cost.trim()) && !cost ||
    cost && !isSystemDecimal(multiply(quantity, cost)) ||
    medicine && !row.batch.trim()) return null
  if (needsDistribution && decimalLabel(quantity).includes('.') &&
    decimalLabel(multiply(quantity, unit.conversionToBase)).includes('.')) return null
  let expiration: string | null = null
  if (medicine || row.dated) {
    try { expiration = dateOnly(row.expiration) } catch { return null }
  }
  return {
    key: row.key, productName: product.name, unitName: unit.name,
    input: { productId: product.id, unitId: unit.id, expectedProductVersion: Number(revision), quantity, cost,
      manufacturerBatch: medicine ? row.batch.trim() : null, expiration, nature: row.nature },
  }
}

export type IntakeGridStatus = { count: number; invalid: number; unknownCost: number; total: string; ready: boolean }

export function StockIntakeGrid({ initial, defaultNature, disabled, formId, save, initialPreview, onCreated, onBusyChange, onSummary, needsDistribution }: {
  initial?: ProductDetail; defaultNature: IntakeKind; disabled: boolean; formId: string;
  save: (lines: IntakeReviewLine[]) => void; initialPreview?: IntakeWorkbookPreview; onCreated: () => void
  onBusyChange: (busy: boolean) => void; onSummary: (value: IntakeGridStatus) => void
  needsDistribution: boolean
}) {
  const [rows, setRows] = useState<Row[]>(() => initial ? [makeRow(initial, defaultNature)] : [])
  const [unresolved, setUnresolved] = useState<WorkbookLine[]>([])
  const [resolving, setResolving] = useState<WorkbookLine | null>(null)
  const [contextual, setContextual] = useState(false)
  const [draft, setDraft] = useState<Row | null>(null)
  const [selected, setSelected] = useState<string>()
  const [excelBusy, setExcelBusy] = useState(false)
  const { http } = useRuntime()
  const workspace = useTenantWorkspace()
  const locked = disabled || excelBusy
  const full = rows.length + unresolved.length >= maximumLines
  const detail = useQuery({
    queryKey: tenantKey(workspace, 'catalog-detail', workspace.session.userId, workspace.access.membershipId, selected),
    queryFn: ({ signal }) => catalogApi(http!).ownerDetail(workspace, selected!, signal),
    enabled: Boolean(http && selected && !locked), retry: false,
  })
  const prepared = rows.map(row => prepare(row, needsDistribution))
  const valid = prepared.filter((row): row is IntakeReviewLine => row !== null)
  const sum = valid.reduce((total, { input }) => input.cost ? add(total, multiply(input.quantity, input.cost)) : total, zero)
  const count = rows.length + unresolved.length
  const invalid = count - valid.length
  const unknownCost = valid.filter(row => row.input.cost === null).length
  const total = decimalLabel(sum, 2)
  const ready = valid.length > 0 && !selected && !draft && !contextual
  const canSave = ready && invalid === 0 && isSystemDecimal(sum)
  const publishSummary = useEffectEvent((status: IntakeGridStatus) => onSummary(status))
  useEffect(() => publishSummary({ count, invalid, unknownCost, total, ready }), [count, invalid, unknownCost, total, ready])

  function append(product: ProductDetail, previous?: Row) {
    if (!product.product.isActive || !product.units.some(unit => unit.isBaseUnit && unit.isActive)) return
    if (full && !resolving) return
    const newRow = makeRow(product, previous?.nature ?? defaultNature, resolving ?? undefined)
    const onlyUnit = product.units.filter(unit => unit.isActive)
    const row = { ...newRow, unitId: previous?.unitId ?? (resolving ? onlyUnit.length === 1 ? onlyUnit[0]!.id : '' : newRow.unitId) }
    setDraft(row)
    setRows(current => previous ? current.flatMap(item => item.key === previous.key ? [item, row] : [item]) : [...current, row])
    if (resolving) setUnresolved(current => current.filter(item => item !== resolving))
    setResolving(null)
  }
  const selectResult = useEffectEvent((product: ProductDetail) => {
    append(product)
    setSelected(undefined)
  })
  useEffect(() => {
    if (!selected || !detail.isSuccess || detail.isFetching || locked) return
    let current = true
    queueMicrotask(() => { if (current) selectResult(detail.data) })
    return () => { current = false }
  }, [selected, detail.isSuccess, detail.isFetching, detail.data, locked])

  function importPreview(preview: IntakeWorkbookPreview) {
    if (preview.lines.length + count > maximumLines) return 'El ingreso admite hasta 200 partidas.'
    const products = new Map(preview.products.map(product => [product.product.id, product]))
    const additions: Row[] = []; const errors: WorkbookLine[] = []
    for (const line of preview.lines) {
      const product = line.productId ? products.get(line.productId) : undefined
      if (product && line.unitId && !line.errors.length) additions.push(makeRow(product, defaultNature, line))
      else errors.push(line)
    }
    setRows(current => [...current, ...additions]); setUnresolved(current => [...current, ...errors])
    return `${additions.length} partidas importadas · ${errors.length} por corregir`
  }
  const imported = useRef<IntakeWorkbookPreview>(undefined)
  const importInitial = useEffectEvent(importPreview)
  useEffect(() => {
    if (!initialPreview || imported.current === initialPreview) return
    imported.current = initialPreview
    importInitial(initialPreview)
  }, [initialPreview])

  return <section className="intake-workbench" aria-label="Partidas del ingreso">
    <div className="intake-tools">
      <InlineProductLookup id={formId + '-search'} administrative disabled={locked || full && !resolving}
        onSelect={({ id }) => setSelected(id)} />
      <div className="operation-actions intake-tool-actions">
        <PurchaseWorkbookActions disabled={locked || full || Boolean(selected)} intakeKind={defaultNature}
          busyChange={busy => { setExcelBusy(busy); onBusyChange(busy) }} imported={importPreview} />
        <Button variant="secondary" disabled={locked || full || Boolean(selected)} onClick={() => setContextual(true)}>Nuevo producto</Button>
      </div>
    </div>
    {selected && (detail.isError ? <div className="operation-actions">
      <ApiErrorState error={detail.error} retry={() => void detail.refetch()} />
      <Button variant="quiet" onClick={() => setSelected(undefined)}>Limpiar selección</Button>
    </div> : <p role="status">Consultando producto…</p>)}
    {resolving && !contextual && <div className="operation-actions"><p role="status">Busca el producto vigente para la fila {resolving.row}.</p>
      <Button variant="quiet" onClick={() => setResolving(null)}>Dejar de corregir fila</Button></div>}
    <ContextualProductDialog open={contextual} source="guided"
      close={() => { setContextual(false); setResolving(null) }} onSelectProduct={product => { append(product); onCreated() }} />
    {draft && <IntakeLineEditor key={draft.key} row={draft} opening={defaultNature === 'existing'} needsDistribution={needsDistribution} close={() => setDraft(null)}
      save={updated => { setRows(current => current.map(row => row.key === updated.key ? updated : row)); setDraft(null) }} />}
    <form id={formId} onSubmit={event => {
      event.preventDefault()
      if (locked) return
      if (canSave) save(valid)
      else event.currentTarget.querySelector<HTMLElement>('[data-incomplete] :is(button, summary), [data-total-error]')?.focus()
    }}>
      <DataTable label="Partidas del ingreso" density="compact" tableClassName="intake-worksheet" contained>
        <thead><tr><th scope="col">Producto</th><th scope="col">Presentación</th><th scope="col" className="table-number">Cantidad</th>
          <th scope="col" className="table-number">Costo unitario S/</th><th scope="col">Vence</th>
          <th scope="col" className="table-number">Subtotal S/</th><th scope="col">Acciones</th></tr></thead>
        <tbody>
          {count === 0 && <tr><td colSpan={7} className="intake-empty">Busca un producto o importa tu plantilla Excel.</td></tr>}
          {rows.map((row, index) => {
            const product = row.detail.product
            const line = prepared[index]?.input
            const unit = row.detail.units.find(item => item.id === row.unitId)
            const base = row.detail.units.find(item => item.isActive && item.isBaseUnit)
            const costWarning = belowCost(row)
            return <tr key={row.key} data-incomplete={!line || undefined}>
              <th scope="row">{product.name}
                {product.medicine && <div className="data-caption">{product.medicine.dosageForm} · {product.medicine.normalizedStrength}</div>}
                {row.batch && <div className="data-caption">Lote {row.batch}</div>}
                {!line && <div className="field-error">Partida incompleta</div>}
              </th>
              <td>{unit ? unitLabel(unit, base?.name) : 'Por elegir'}</td>
              <td className="table-number">{row.quantity || '—'}</td>
              <td className="table-number">{line?.cost ? decimalLabel(line.cost, 2) : line ? 'Desconocido' : row.cost || '—'}
                {costWarning && <AlertTriangle className="intake-cost-warning" size={15} role="img" aria-label="Precio de venta igual o inferior al costo" />}</td>
              <td>{line?.expiration ? <DateText value={line.expiration} dateOnly /> : <span aria-label="Sin vencimiento">—</span>}</td>
              <td className="table-number">{line?.cost ? decimalLabel(multiply(line.quantity, line.cost), 2) : '—'}</td>
              <td><div className="intake-row-actions">
                <IconButton size="sm" label={`Editar partida ${index + 1} de ${product.name}`} title="Editar partida" disabled={locked}
                  onClick={() => setDraft(row)}><Pencil size={16} /></IconButton>
                <IconButton size="sm" label={`Añadir otra partida de ${product.name}`} title="Añadir otra partida" disabled={locked || full || Boolean(selected)}
                  onClick={() => append(row.detail, row)}><CopyPlus size={16} /></IconButton>
                <IconButton size="sm" label={`Quitar partida ${index + 1} de ${product.name}`} title="Quitar partida" disabled={locked}
                  onClick={() => setRows(current => current.filter(item => item.key !== row.key))}><Trash2 size={16} /></IconButton>
              </div></td>
            </tr>
          })}
          {unresolved.map((row, index) => <tr key={index} data-incomplete>
            <th scope="row">Fila {row.row} · {row.sku || 'Sin código'}</th>
            <td colSpan={5} className="field-error">{row.errors.join(' ')}</td>
            <td><ActionMenu label={`Corregir fila ${row.row}`}>
              <Button variant="quiet" disabled={locked || Boolean(selected) || defaultNature === 'existing' && row.nature === 'purchase'} onClick={() => {
                setResolving(row)
                document.getElementById(formId + '-search')?.focus()
              }}>Elegir producto</Button>
              <Button variant="quiet" disabled={locked || Boolean(selected) || defaultNature === 'existing' && row.nature === 'purchase'}
                onClick={() => { setResolving(row); setContextual(true) }}>Nuevo producto</Button>
              <Button variant="quiet" disabled={locked || Boolean(selected)} onClick={() => {
                setUnresolved(current => current.filter(item => item !== row))
                if (resolving === row) setResolving(null)
              }}>Retirar fila</Button>
            </ActionMenu></td>
          </tr>)}
        </tbody>
      </DataTable>
      {!isSystemDecimal(sum) && <p className="field-error" data-total-error tabIndex={-1} role="alert">El importe supera el límite permitido.</p>}
    </form>
  </section>
}

type IntakeUnit = ProductDetail['units'][number]
function unitLabel(unit: IntakeUnit, base?: string) {
  return unit.isBaseUnit || !base ? unit.name : `${unit.name} × ${decimalLabel(unit.conversionToBase)} ${base.toLowerCase()}`
}

function belowCost(row: Row) {
  if (row.nature !== 'purchase') return false
  const unit = row.detail.units.find(item => item.id === row.unitId)
  const cost = systemDecimalInput(row.cost, true)
  const price = unit && (unit.presentationPrice?.retail ?? roundEven2(multiply(row.detail.product.retailPrice, unit.conversionToBase)))
  return Boolean(price && cost && compare(price, cost) <= 0)
}

function IntakeLineEditor({ row, opening, close, save, needsDistribution }: {
  row: Row; opening: boolean; close: () => void; save: (value: Row) => void; needsDistribution: boolean
}) {
  const form = useId()
  const [draft, setDraft] = useState(row)
  const [attempted, setAttempted] = useState(false)
  const medicine = draft.detail.product.productType === 'medicine'
  const units = draft.detail.units.filter(unit => unit.isActive)
  const base = units.find(unit => unit.isBaseUnit)
  const patch = (value: Partial<Row>) => setDraft(current => ({ ...current, ...value }))
  return <Modal open title="Editar partida" description={draft.detail.product.name} size="md" onClose={close} cancelLabel="Cancelar"
    footer={<Button type="submit" form={form}>Guardar</Button>}>
    <form id={form} className="task-form" onSubmit={event => {
      event.preventDefault()
      if (prepare(draft, needsDistribution)) save(draft)
      else setAttempted(true)
    }}>
      <FormGrid>
        {units.length > 1 && <SelectField label="Presentación de ingreso" value={draft.unitId} required onChange={event => patch({ unitId: event.target.value })}>
          <option value="">Elige una presentación</option>
          {units.map(unit => <option key={unit.id} value={unit.id}>{unitLabel(unit, base?.name)}</option>)}
        </SelectField>}
        <QuantityField exact label="Cantidad" required value={draft.quantity} onChange={event => patch({ quantity: event.target.value })}
          hint={needsDistribution ? 'Para repartir, usa presentaciones o unidades de venta enteras.' : undefined} />
        <MoneyField exact allowZero label="Costo por presentación (S/)" required={draft.nature === 'purchase'} value={draft.cost}
          hint={draft.nature === 'existing' ? 'Déjalo vacío si el costo es desconocido.' : undefined}
          onChange={event => patch({ cost: event.target.value })} />
        {medicine && <TextField label="Lote fabricante" hint="Está impreso en el envase." required maxLength={128} value={draft.batch}
          onChange={event => patch({ batch: event.target.value })} />}
        {(medicine || draft.dated) && <DatePicker label="Vencimiento" required value={draft.expiration}
          onChange={event => patch({ expiration: event.target.value })} />}
      </FormGrid>
      {!medicine && <label className="form-choice"><input type="checkbox" checked={draft.dated}
        onChange={event => patch({ dated: event.target.checked, expiration: '' })} /> Tiene fecha de vencimiento</label>}
      {!opening && <label className="form-choice"><input type="checkbox" checked={draft.nature === 'existing'}
        onChange={event => patch({ nature: event.target.checked ? 'existing' : 'purchase' })} /> Mercadería existente</label>}
      {belowCost(draft) && <p className="data-caption">El costo iguala o supera el precio de venta de esta presentación.</p>}
      {attempted && <p role="alert" className="field-error">Revisa presentación, cantidad, costo y trazabilidad de la partida.</p>}
    </form>
  </Modal>
}
