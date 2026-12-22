import { useEffect, useEffectEvent, useRef, useState } from 'react'
import { ContextualProductDialog, ProductLookup } from '../catalog'
import type { ProductDetail } from '../catalog'
import { dateOnly } from '../../shared/api/contracts'
import { add, compare, decimalLabel, divide, isCommercialMoney, isSystemDecimal, multiply, roundEven2, systemDecimalInput, zero } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'
import { Button } from '../../shared/ui/Button'
import { Modal } from '../../shared/ui/Modal'
import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { DatePicker } from '../../shared/ui/TemporalFields'
import { SelectField, TextField } from '../../shared/ui/TextField'
import type { IntakeKind, IntakeLineInput, WorkbookLine } from './api'
import { PurchaseWorkbookActions } from './PurchaseWorkbookActions'
import './purchaseGrid.css'

const maximumLines = 200
const one = new JsonNumber('1')
const cent = new JsonNumber('0.01')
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

function prepare(row: Row): IntakeReviewLine | null {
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

export function StockIntakeGrid({ initial, defaultNature, disabled, formId, review, initialPreview, onCreated, onBusyChange }: {
  initial?: ProductDetail; defaultNature: IntakeKind; disabled: boolean; formId: string;
  review: (lines: IntakeReviewLine[]) => void; initialPreview?: IntakeWorkbookPreview; onCreated: () => void; onBusyChange: (busy: boolean) => void
}) {
  const [rows, setRows] = useState<Row[]>(() => initial ? [makeRow(initial, defaultNature)] : [])
  const [unresolved, setUnresolved] = useState<WorkbookLine[]>([])
  const [resolving, setResolving] = useState<WorkbookLine | null>(null)
  const [lookup, setLookup] = useState(false)
  const [contextual, setContextual] = useState(false)
  const [validated, setValidated] = useState(false)
  const error = useRef<HTMLParagraphElement>(null)
  const [excelBusy, setExcelBusy] = useState(false)
  const locked = disabled || excelBusy
  const full = rows.length + unresolved.length >= maximumLines
  const prepared = rows.map(prepare)
  const valid = prepared.filter((row): row is IntakeReviewLine => row !== null)
  const total = valid.reduce((sum, { input: row }) => row.cost ? add(sum, multiply(row.quantity, row.cost)) : sum, zero)
  const unknown = valid.some(row => row.input.cost === null)
  const canReview = valid.length > 0 && !unresolved.length && valid.length === rows.length && isSystemDecimal(total)

  function append(detail: ProductDetail) {
    if (resolving) {
      // A row is re-bound only after the operator selects a current catalog product and presentation.
      setRows(current => [...current, { ...makeRow(detail, defaultNature, resolving), unitId: '' }])
      setUnresolved(current => current.filter(row => row !== resolving))
    } else if (!full) setRows(current => [...current, makeRow(detail, defaultNature)])
    setResolving(null); setLookup(false)
  }
  function update(key: string, patch: Partial<Row>) {
    setRows(current => current.map(row => row.key === key ? { ...row, ...patch } : row))
  }

  function importPreview(preview: IntakeWorkbookPreview) {
    if (preview.lines.length + rows.length + unresolved.length > maximumLines) return 'El ingreso admite hasta 200 partidas.'
    const products = new Map(preview.products.map(detail => [detail.product.id, detail]))
    const additions: Row[] = []; const errors: WorkbookLine[] = []
    for (const line of preview.lines) {
      const detail = line.productId ? products.get(line.productId) : undefined
      if (detail && line.unitId && !line.errors.length) additions.push(makeRow(detail, defaultNature, line))
      else errors.push(line)
    }
    setRows(current => [...current, ...additions]); setUnresolved(current => [...current, ...errors])
    return `${additions.length} partidas importadas · ${errors.length} por revisar`
  }
  const imported = useRef<IntakeWorkbookPreview>(undefined)
  const importInitial = useEffectEvent((preview: IntakeWorkbookPreview) => importPreview(preview))
  useEffect(() => {
    if (!initialPreview || imported.current === initialPreview) return
    imported.current = initialPreview
    importInitial(initialPreview)
  }, [initialPreview])

  return <section className="operation-body" aria-label="Partidas del ingreso">
    <div className="operation-actions">
      <Button variant="secondary" disabled={locked || full} onClick={() => setLookup(true)}>Buscar producto</Button>
      <Button variant="secondary" disabled={locked || full} onClick={() => setContextual(true)}>Nuevo producto</Button>
      <PurchaseWorkbookActions disabled={disabled || full} intakeKind={defaultNature}
        busyChange={busy => { setExcelBusy(busy); onBusyChange(busy) }} imported={importPreview} />
    </div>
    {unresolved.length > 0 && <ul aria-label="Filas por revisar">{unresolved.map((row, index) => <li key={index}>
      Fila {row.row} · {row.sku || 'Sin código'} · {row.errors.join(' ')}
      <Button variant="quiet" disabled={locked} onClick={() => { setResolving(row); setLookup(true) }}>Elegir producto para fila {row.row}</Button>
      <Button variant="quiet" disabled={locked} onClick={() => { setResolving(row); setContextual(true) }}>Nuevo producto para fila {row.row}</Button>
      <Button variant="quiet" disabled={locked} onClick={() => setUnresolved(current => current.filter(item => item !== row))}>Retirar fila {row.row}</Button>
    </li>)}</ul>}
    <Modal open={lookup} title="Buscar producto" onClose={() => { setLookup(false); setResolving(null) }}>
      {lookup && <ProductLookup administrative disabled={locked} onSelect={append} />}
    </Modal>
    <ContextualProductDialog open={contextual} source="guided"
      close={() => { setContextual(false); setResolving(null) }} onSelectProduct={detail => { append(detail); onCreated() }} />
    <form id={formId} className="intake-lines" onSubmit={event => {
      event.preventDefault()
      if (locked) return
      if (canReview) review(valid)
      else {
        const form = event.currentTarget
        setValidated(true)
        requestAnimationFrame(() => {
          const target = form.querySelector<HTMLElement>('[aria-invalid="true"]') ?? error.current
          target?.focus()
        })
      }
    }}>
    {rows.map((row, index) => {
      const medicine = row.detail.product.productType === 'medicine'
      const line = prepared[index]
      const units = row.detail.units.filter(unit => unit.isActive)
      const unit = units.find(item => item.id === row.unitId)
      const cost = line?.input.cost
      const currentPrice = unit && (unit.presentationPrice?.retail ?? roundEven2(multiply(row.detail.product.retailPrice, unit.conversionToBase)))
      const rounded = cost && divide(cost, one, 2, 'ceil')
      const suggested = rounded && cost && (compare(rounded, cost) === 0 ? add(rounded, cent) : rounded)
      return <fieldset className="intake-line" key={row.key} disabled={locked}>
        <legend>{index + 1}. {row.detail.product.name}</legend>
        <SelectField label="Presentación de ingreso" value={row.unitId} required onChange={event => update(row.key, { unitId: event.target.value })}>
          <option value="">Elige una presentación</option>
          {units.map(unit => <option key={unit.id} value={unit.id}>{unit.name} · {decimalLabel(unit.conversionToBase)} base</option>)}
        </SelectField>
        <QuantityField exact label="Cantidad" required value={row.quantity} onChange={event => update(row.key, { quantity: event.target.value })} />
        <MoneyField exact allowZero label="Costo por presentación (S/)" required={row.nature === 'purchase'} value={row.cost}
          onChange={event => update(row.key, { cost: event.target.value })} />
        {medicine ? <TextField label="Lote fabricante" required maxLength={128} value={row.batch}
          onChange={event => update(row.key, { batch: event.target.value })} />
          : <label className="form-choice"><input type="checkbox" checked={row.dated}
            onChange={event => update(row.key, { dated: event.target.checked, expiration: '' })} /> Tiene fecha de vencimiento</label>}
        {(medicine || row.dated) && <DatePicker label="Vencimiento" required value={row.expiration}
          onChange={event => update(row.key, { expiration: event.target.value })} />}
        <div className="operation-actions intake-line-actions">
          <label className="form-choice"><input type="checkbox" checked={row.nature === 'existing'}
            onChange={event => update(row.key, { nature: event.target.checked ? 'existing' : 'purchase' })} /> Mercadería existente</label>
          {line && <strong className="intake-subtotal">{line.input.cost ? `S/ ${decimalLabel(multiply(line.input.quantity, line.input.cost), 2)}` : 'Costo desconocido'}</strong>}
          <Button variant="quiet" size="sm" disabled={full} onClick={() => setRows(current =>
            current.flatMap(item => item.key === row.key ? [item, { ...makeRow(row.detail, row.nature), unitId: row.unitId }] : [item]))}>Otra partida</Button>
          <Button variant="quiet" size="sm" onClick={() => setRows(current => current.filter(item => item.key !== row.key))}>Quitar</Button>
        </div>
        {validated && !line && <p className="field-error">Revisa presentación, cantidad, costo y trazabilidad de la partida {index + 1}.</p>}
        {row.nature === 'purchase' && cost && currentPrice && compare(currentPrice, cost) <= 0 &&
          suggested && isCommercialMoney(suggested) && <p className="intake-price-note">
          El precio actual es S/ {decimalLabel(currentPrice, 2)}. Para superar el costo de esta presentación, considera desde S/ {decimalLabel(suggested, 2)}, antes de otros gastos.
        </p>}
      </fieldset>
    })}
    {validated && !canReview && <p ref={error} tabIndex={-1} role="alert">Completa una partida válida y resuelve todas las filas pendientes. Usa importes dentro del límite permitido.</p>}
    {rows.length > 0 && <div className="operation-actions">
      <strong>{unknown ? 'Importe conocido' : 'Total de partidas completas'} S/ {decimalLabel(total, 2)}</strong>
    </div>}
    </form>
  </section>
}
