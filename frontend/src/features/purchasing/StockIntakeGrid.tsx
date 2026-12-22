import { useState } from 'react'
import { ContextualProductDialog, ProductLookup } from '../catalog'
import type { ProductDetail } from '../catalog'
import { dateOnly } from '../../shared/api/contracts'
import { add, decimalLabel, isSystemDecimal, multiply, systemDecimalInput, zero } from '../../shared/api/decimal'
import { Button } from '../../shared/ui/Button'
import { Modal } from '../../shared/ui/Modal'
import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { DatePicker } from '../../shared/ui/TemporalFields'
import { SelectField, TextField } from '../../shared/ui/TextField'
import type { IntakeKind, IntakeLineInput, WorkbookLine } from './api'
import { PurchaseWorkbookActions } from './PurchaseWorkbookActions'
import './purchaseGrid.css'

const maximumLines = 200
type Row = { key: string; detail: ProductDetail; unitId: string; quantity: string; cost: string; batch: string; expiration: string; dated: boolean }

function makeRow(detail: ProductDetail, imported?: WorkbookLine): Row {
  const units = detail.units.filter(unit => unit.isActive)
  return {
    key: crypto.randomUUID(), detail, unitId: imported?.unitId ?? (units.length === 1 ? units[0]!.id : ''),
    quantity: imported?.quantity ?? '', cost: imported?.cost ?? '', batch: imported?.batch ?? '',
    expiration: imported?.expiration ?? '', dated: Boolean(imported?.expiration),
  }
}

function prepare(row: Row, kind: IntakeKind): IntakeLineInput | null {
  const product = row.detail.product
  const medicine = product.productType === 'medicine'
  const unit = row.detail.units.find(item => item.id === row.unitId && item.isActive)
  const quantity = systemDecimalInput(row.quantity)
  const cost = row.cost.trim() ? systemDecimalInput(row.cost, true) : null
  const revision = row.detail.revision
  if (!unit || !product.isActive || !quantity || !/^[1-9]\d{0,9}$/.test(revision) || Number(revision) > 4294967295 ||
    !isSystemDecimal(multiply(quantity, unit.conversionToBase)) || (kind === 'purchase' || row.cost.trim()) && !cost ||
    medicine && !row.batch.trim()) return null
  let expiration: string | null = null
  if (medicine || row.dated) {
    try { expiration = dateOnly(row.expiration) } catch { return null }
  }
  return {
    productId: product.id, unitId: unit.id, expectedProductVersion: Number(revision), quantity, cost,
    manufacturerBatch: medicine ? row.batch.trim() : null, expiration,
  }
}

export function StockIntakeGrid({ initial, kind, disabled, post }: {
  initial?: ProductDetail; kind: IntakeKind; disabled: boolean; post: (lines: IntakeLineInput[]) => void
}) {
  const [rows, setRows] = useState<Row[]>(() => initial ? [makeRow(initial)] : [])
  const [unresolved, setUnresolved] = useState<WorkbookLine[]>([])
  const [resolving, setResolving] = useState<WorkbookLine | null>(null)
  const [lookup, setLookup] = useState(false)
  const [contextual, setContextual] = useState<'manual' | 'digemid' | null>(null)
  const [excelBusy, setExcelBusy] = useState(false)
  const locked = disabled || excelBusy
  const full = rows.length + unresolved.length >= maximumLines
  const prepared = rows.map(row => prepare(row, kind))
  const valid = prepared.filter((row): row is IntakeLineInput => row !== null)
  const total = valid.reduce((sum, row) => row.cost ? add(sum, multiply(row.quantity, row.cost)) : sum, zero)
  const unknown = valid.some(row => row.cost === null)

  function append(detail: ProductDetail) {
    if (resolving) {
      // A row is re-bound only after the operator selects a current catalog product and presentation.
      setRows(current => [...current, { ...makeRow(detail, resolving), unitId: '' }])
      setUnresolved(current => current.filter(row => row !== resolving))
    } else if (!full) setRows(current => [...current, makeRow(detail)])
    setResolving(null); setLookup(false)
  }
  function update(key: string, patch: Partial<Row>) {
    setRows(current => current.map(row => row.key === key ? { ...row, ...patch } : row))
  }

  return <section className="operation-body" aria-label="Partidas del ingreso">
    <div className="operation-actions">
      <Button variant="secondary" disabled={locked || full} onClick={() => setLookup(true)}>Buscar producto</Button>
      <Button variant="quiet" disabled={locked || full} onClick={() => setContextual('digemid')}>Desde DIGEMID</Button>
      <Button variant="quiet" disabled={locked || full} onClick={() => setContextual('manual')}>Manual</Button>
      <PurchaseWorkbookActions disabled={disabled || full} intakeKind={kind} busyChange={setExcelBusy} imported={preview => {
        if (preview.lines.length + rows.length + unresolved.length > maximumLines) return 'El ingreso admite hasta 200 partidas.'
        const products = new Map(preview.products.map(detail => [detail.product.id, detail]))
        const additions: Row[] = []; const errors: WorkbookLine[] = []
        for (const line of preview.lines) {
          const detail = line.productId ? products.get(line.productId) : undefined
          if (detail && line.unitId && !line.errors.length) additions.push(makeRow(detail, line))
          else errors.push(line)
        }
        setRows(current => [...current, ...additions]); setUnresolved(current => [...current, ...errors])
        return `${additions.length} partidas importadas · ${errors.length} por revisar`
      }} />
    </div>
    {unresolved.length > 0 && <ul aria-label="Filas por revisar">{unresolved.map((row, index) => <li key={index}>
      Fila {row.row} · {row.sku || 'Sin código'} · {row.errors.join(' ')}
      <Button variant="quiet" disabled={locked} onClick={() => { setResolving(row); setLookup(true) }}>Corregir fila {row.row}</Button>
      <Button variant="quiet" disabled={locked} onClick={() => setUnresolved(current => current.filter(item => item !== row))}>Retirar fila {row.row}</Button>
    </li>)}</ul>}
    <Modal open={lookup} title="Buscar producto" onClose={() => { setLookup(false); setResolving(null) }}>
      {lookup && <ProductLookup administrative disabled={locked} onSelect={append} />}
    </Modal>
    <ContextualProductDialog open={contextual !== null} source={contextual ?? 'manual'}
      close={() => setContextual(null)} onSelectProduct={append} />
    {rows.map((row, index) => {
      const medicine = row.detail.product.productType === 'medicine'
      const line = prepared[index]
      const units = row.detail.units.filter(unit => unit.isActive)
      return <fieldset className="purchase-line" key={row.key} disabled={locked}>
        <legend>{row.detail.product.name}</legend>
        <SelectField label="Presentación de ingreso" value={row.unitId} required onChange={event => update(row.key, { unitId: event.target.value })}>
          <option value="">Elige una presentación</option>
          {units.map(unit => <option key={unit.id} value={unit.id}>{unit.name} · {decimalLabel(unit.conversionToBase)} base</option>)}
        </SelectField>
        <QuantityField exact label="Cantidad" required value={row.quantity} onChange={event => update(row.key, { quantity: event.target.value })} />
        <MoneyField exact allowZero label="Costo por presentación (S/)" required={kind === 'purchase'} value={row.cost}
          onChange={event => update(row.key, { cost: event.target.value })} />
        {medicine ? <TextField label="Lote fabricante" required maxLength={128} value={row.batch}
          onChange={event => update(row.key, { batch: event.target.value })} />
          : <label className="form-choice"><input type="checkbox" checked={row.dated}
            onChange={event => update(row.key, { dated: event.target.checked, expiration: '' })} /> Tiene fecha de vencimiento</label>}
        {(medicine || row.dated) && <DatePicker label="Vencimiento" required value={row.expiration}
          onChange={event => update(row.key, { expiration: event.target.value })} />}
        <div className="operation-actions">
          <Button variant="quiet" size="sm" disabled={full} onClick={() => setRows(current =>
            current.flatMap(item => item.key === row.key ? [item, { ...makeRow(row.detail), unitId: row.unitId }] : [item]))}>Otra partida</Button>
          <Button variant="quiet" size="sm" onClick={() => setRows(current => current.filter(item => item.key !== row.key))}>Quitar</Button>
        </div>
        {line && <p>Subtotal {line.cost ? `S/ ${decimalLabel(multiply(line.quantity, line.cost), 2)}` : 'sin costo registrado'}</p>}
      </fieldset>
    })}
    {rows.length > 0 && <div className="operation-actions">
      <strong>{unknown ? 'Importe conocido' : 'Total de partidas completas'} S/ {decimalLabel(total, 2)}</strong>
      <Button disabled={locked || unresolved.length > 0 || prepared.length !== valid.length} onClick={() => post(valid)}>Guardar ingreso</Button>
    </div>}
  </section>
}
