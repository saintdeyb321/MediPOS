import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useWorkspace, useRuntime, useBranchDirectory, ApiErrorState } from '../access'
import { ProductLookup } from '../catalog'
import type { ProductDetail } from '../catalog'
import { ContextualProductDialog } from '../catalog'
import { add, commercialMoneyInput, compare, decimalInput, decimalLabel, maximumQuantity, multiply, zero } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'
import { tenantKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { Modal } from '../../shared/ui/Modal'
import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { DatePicker } from '../../shared/ui/TemporalFields'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { prepareLine, receiptRequirements, receiptTotal } from './receipt'
import type { ReceiptLine } from './receipt'
import type { PurchaseDistributionAllocation, PurchasePriceChange, WorkbookLine } from './api'
import { purchasingApi } from './api'
import { PurchaseWorkbookActions } from './PurchaseWorkbookActions'
import { compareCosts } from './purchaseCosts'
import './purchaseGrid.css'

const maximumLines = 200
type Row = { key: string; detail: ProductDetail; unitId: string; quantity: string; cost: string; batch: string; expiration: string; netCost: boolean; sameTaxBasis: boolean; destinations: Record<string, string> }
function newRow(detail: ProductDetail, unitId?: string): Row {
  const units = detail.units.filter(unit => unit.isActive)
  return { key: crypto.randomUUID(), detail, unitId: unitId ?? (units.length === 1 ? units[0]!.id : ''), quantity: '', cost: '', batch: '', expiration: '', netCost: false, sameTaxBasis: false, destinations: {} }
}
function workbookRow(detail: ProductDetail, imported: WorkbookLine, unitId?: string): Row {
  return { ...newRow(detail, unitId), quantity: imported.quantity, cost: imported.cost, batch: imported.batch, expiration: imported.expiration,
    destinations: Object.fromEntries(imported.destinations.map(row => [row.branchId, decimalLabel(row.quantity)])) }
}

export function PurchaseLineGrid({ initialProductId, initialDetail, supplierId, disabled, postingDisabled, post, historicalDraft = false, opening = false }: {
  initialProductId?: string; initialDetail?: ProductDetail; supplierId?: string; disabled: boolean; postingDisabled: boolean;
  post: (lines: ReceiptLine[], priceChanges?: PurchasePriceChange[], distribution?: PurchaseDistributionAllocation[], dispatchNow?: boolean) => void; historicalDraft?: boolean; opening?: boolean
}) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const [rows, setRows] = useState<Row[]>(() => initialDetail ? [newRow(initialDetail)] : [])
  const [lookup, setLookup] = useState<boolean>(Boolean(initialProductId && !initialDetail))
  const [contextual, setContextual] = useState<'digemid' | 'manual' | null>(null)
  const [excelBusy, setExcelBusy] = useState(false)
  const [unresolved, setUnresolved] = useState<WorkbookLine[]>([])
  const [resolving, setResolving] = useState<WorkbookLine | null>(null)
  const [dispatchNow, setDispatchNow] = useState(false)
  const [priceDrafts, setPriceDrafts] = useState<Record<string, { key: string; price: string }>>({})
  const owner = w.access.role === 'owner'
  const branchDirectory = useBranchDirectory(w.tenantId, w.session)
  const destinations = !historicalDraft && owner && branchDirectory.isSuccess
    ? branchDirectory.data.filter(branch => branch.id !== w.branchId && branch.legalEntityId === w.branch.legalEntityId) : []
  const productIds = [...new Set(rows.map(row => row.detail.product.id))].sort()
  const costs = useQuery({ queryKey: tenantKey(w, 'purchase-costs', w.session.userId, w.access.membershipId, supplierId ?? '', ...productIds),
    queryFn: ({ signal }) => purchasingApi(http!).costs(w, productIds, signal, supplierId), enabled: Boolean(!opening && !historicalDraft && owner && http && productIds.length) })
  const observedCosts = new Map(costs.data?.map(row => [row.productId, row]))
  const prepared = rows.map(row => {
    const result = prepareLine(row.detail, row.detail.units.find(unit => unit.id === row.unitId), row.quantity, row.cost, row.batch, row.expiration)
    return result && { ...result, input: { ...result.input, ...(row.netCost ? { netCostConfirmed: true } : {}) } }
  })
  const valid = prepared.filter((line): line is ReceiptLine => line !== null)
  const distribution = rows.map((row, lineIndex) => {
    const inputs = Object.entries(row.destinations).filter(([, raw]) => raw.trim())
    const allocations = inputs.flatMap(([destinationBranchId, raw]) => {
      const quantity = decimalInput(raw, maximumQuantity, 12, true)
      return quantity && destinations.some(branch => branch.id === destinationBranchId) ? [{ lineIndex, destinationBranchId, quantity }] : []
    })
    const total = allocations.reduce((sum, row) => add(sum, row.quantity), zero)
    const received = prepared[lineIndex]?.input.quantity
    const remaining = received && add(received, multiply(total, new JsonNumber('-1')))
    return { allocations: allocations.filter(row => compare(row.quantity, zero) > 0), remaining,
      valid: inputs.length === allocations.length && (inputs.length === 0 || Boolean(remaining && compare(remaining, zero) >= 0)) }
  })
  const priceChanges = rows.flatMap((row, lineIndex) => {
    const draft = priceDrafts[row.detail.product.id]
    return draft?.key === row.key ? [{ lineIndex, retailPrice: commercialMoneyInput(draft.price, true) }] : []
  })
  const allocations = distribution.flatMap(row => row.allocations)
  function addProduct(detail: ProductDetail) {
    // Keep earlier rows and their optimistic revisions when switching the picker.
    if (resolving) {
      setRows(current => [...current, workbookRow(detail, resolving, '')])
      setUnresolved(current => current.filter(row => row !== resolving)); setResolving(null)
    } else setRows(current => current.length + unresolved.length < maximumLines ? [...current, newRow(detail)] : current)
    setLookup(false)
  }
  function change(key: string, values: Partial<Row>) {
    if (values.destinations || values.quantity !== undefined || values.unitId !== undefined) setDispatchNow(false)
    setRows(current => current.map(row => row.key === key ? { ...row, ...values } : row))
  }
  return <section className="operation-body" aria-label="Líneas de compra">
    <div className="operation-actions"><Button variant="secondary" disabled={disabled || excelBusy || rows.length + unresolved.length >= maximumLines} onClick={() => setLookup(true)}>Buscar producto</Button>
      {owner && !historicalDraft && <>
        <Button variant="quiet" disabled={disabled || excelBusy || rows.length + unresolved.length >= maximumLines}
          onClick={() => setContextual('digemid')}>Desde DIGEMID</Button>
        <Button variant="quiet" disabled={disabled || excelBusy || rows.length + unresolved.length >= maximumLines}
          onClick={() => setContextual('manual')}>Manual</Button>
      </>}
      {!historicalDraft && <PurchaseWorkbookActions disabled={disabled} busyChange={setExcelBusy} imported={result => {
        if (result.lines.length + rows.length + unresolved.length > maximumLines) return 'La compra supera 200 líneas. Retira filas antes de importar.'
        const catalog = new Map(result.products.map(item => [item.product.id, item]))
        const validRows: Row[] = []; const errors: WorkbookLine[] = []
        for (const imported of result.lines) {
          const detail = imported.productId ? catalog.get(imported.productId) : undefined
          if (detail && imported.unitId && imported.errors.length === 0) validRows.push(workbookRow(detail, imported, imported.unitId))
          else errors.push(imported)
        }
        setRows(current => [...current, ...validRows]); setUnresolved(current => [...current, ...errors]); setDispatchNow(false)
        return `${validRows.length} líneas añadidas · ${errors.length} por revisar.`
      }} />}
      <small>{rows.length} de {maximumLines} líneas</small></div>
    {unresolved.length > 0 && <ul>{unresolved.map((row, index) => <li key={index}>Fila {row.row} · {row.sku || 'Sin SKU'} · {row.errors.join(' ')}
      <Button variant="quiet" disabled={disabled || excelBusy} onClick={() => { setResolving(row); setLookup(true) }}>Resolver fila {row.row}</Button>
      <Button variant="quiet" disabled={disabled || excelBusy} onClick={() => setUnresolved(current => current.filter(item => item !== row))}>Retirar fila {row.row}</Button>
    </li>)}</ul>}
    <Modal title="Buscar producto de la botica" open={lookup} onClose={() => { setLookup(false); setResolving(null) }}>
      {lookup && <div className="operation-body"><ProductLookup initialProductId={rows.length === 0 ? initialProductId : undefined} disabled={disabled} onSelect={addProduct} /></div>}
    </Modal>
    {owner && !historicalDraft && <ContextualProductDialog open={contextual !== null} source={contextual ?? 'manual'}
      close={() => setContextual(null)} onSelectProduct={addProduct} />}
    {costs.isError && <ApiErrorState error={costs.error} retry={() => void costs.refetch()} title="No pudimos consultar costos anteriores" />}
    {rows.map((row, index) => {
      const requirements = receiptRequirements(row.detail.product)
      const units = row.detail.units.filter(unit => unit.isActive)
      const product = row.detail.product
      const price = priceDrafts[product.id]
      const unit = units.find(item => item.id === row.unitId)
      const cost = prepared[index]?.input.unitCost
      const observed = costs.isError ? undefined : observedCosts.get(product.id)
      const comparison = owner && row.netCost && unit && cost ? compareCosts(observed, { unitCost: cost, conversionToBase: unit.conversionToBase }, product.retailPrice, row.sameTaxBasis) : null
      return <fieldset key={row.key} className="purchase-line" disabled={disabled} onKeyDown={event => {
        if (event.key !== 'Enter' || !(event.target instanceof HTMLInputElement)) return
        event.preventDefault()
        const controls = [...event.currentTarget.querySelectorAll<HTMLElement>('input:not([disabled]), select:not([disabled]), button:not([disabled])')]
        controls[controls.indexOf(event.target) + 1]?.focus()
      }}><legend>{index + 1}. {row.detail.product.name} · {row.detail.product.internalCode}</legend>
        <SelectField label="Presentación" value={row.unitId} onChange={event => change(row.key, { unitId: event.target.value })}>
          <option value="">Elige una presentación</option>{units.map(unit => <option key={unit.id} value={unit.id}>{unit.name} · {decimalLabel(unit.conversionToBase)} base</option>)}
        </SelectField>
        <QuantityField exact label="Cantidad" value={row.quantity} onChange={event => change(row.key, { quantity: event.target.value })} />
        <MoneyField exact allowZero label="Costo por presentación (S/)" value={row.cost} onChange={event => change(row.key, { cost: event.target.value })} />
        <TextField label={requirements.batch ? 'Lote' : 'Lote (opcional)'} required={requirements.batch} value={row.batch}
          maxLength={128} onChange={event => change(row.key, { batch: event.target.value })} />
        <div className="purchase-line-expiration">
          <DatePicker label={requirements.expiration ? 'Vencimiento del lote' : 'Vencimiento del lote (opcional)'} required={requirements.expiration}
            value={row.expiration} onChange={event => change(row.key, { expiration: event.target.value })} />
        </div>
        {(destinations.length > 0 || Object.values(row.destinations).some(value => value.trim())) && <details className="purchase-line-cost"><summary>Repartir este lote</summary>
          <div className="form-grid">{destinations.map(branch => <QuantityField exact key={branch.id} label={`Cantidad para ${branch.name}`}
            value={row.destinations[branch.id] ?? ''} onChange={event => change(row.key, { destinations: { ...row.destinations, [branch.id]: event.target.value } })} />)}</div>
          {distribution[index]?.valid && distribution[index]?.remaining
            ? <p>Quedan en {w.branch.name}: {decimalLabel(distribution[index]!.remaining!)} presentaciones.</p>
            : <p className="field-error">Verifica sedes activas y cantidades. El reparto debe caber en este lote.</p>}
          <p className="form-support">El reparto reserva el lote en origen. El traslado se despacha desde Transferencias.</p>
        </details>}
        {owner && !historicalDraft && !opening && <details className="purchase-line-cost"><summary>Costos y precio</summary>
          <label className="form-choice"><input type="checkbox" checked={row.netCost} onChange={event => change(row.key, { netCost: event.target.checked, sameTaxBasis: false })} /> Costo neto comprobado tras descuentos</label>
          {row.netCost && <label className="form-choice"><input type="checkbox" checked={row.sameTaxBasis} onChange={event => change(row.key, { sameTaxBasis: event.target.checked })} /> El precio de venta coincide con su valor neto</label>}
          {comparison ? <>
            <p>Por unidad base · Nuevo S/ {decimalLabel(comparison.currentBase, 2)} · {comparison.previousBase ? `Anterior S/ ${decimalLabel(comparison.previousBase, 2)}` : 'Sin costo anterior comparable'}
              {comparison.direction !== null && ` · ${comparison.direction > 0 ? 'Subió' : comparison.direction < 0 ? 'Bajó' : 'Igual'}`}
              {comparison.variation && ` (${decimalLabel(comparison.variation, 2)} %)`}</p>
            {comparison.margin && <p>Margen bruto {decimalLabel(comparison.margin, 2)} % · Recargo {comparison.markup ? `${decimalLabel(comparison.markup, 2)} %` : 'Sin cálculo'}</p>}
            {!comparison.suggested && <p>Sin sugerencia de precio. Verifica la base tributaria, el costo anterior y el margen.</p>}
          </> : <p>Sin costo comparable para esta línea.</p>}
          {price?.key === row.key ? <>
            <MoneyField allowZero label={`Nuevo precio minorista de ${product.name}`} value={price.price}
              onChange={event => setPriceDrafts(current => ({ ...current, [product.id]: { key: row.key, price: event.target.value } }))} />
            <p>Precio actual S/ {decimalLabel(product.retailPrice, 2)}. El nuevo precio base se aplicará a toda la botica al confirmar.</p>
            <Button variant="quiet" size="sm" onClick={() => setPriceDrafts(current => Object.fromEntries(Object.entries(current).filter(([id]) => id !== product.id)))}>Conservar precio vigente</Button>
          </> : <Button variant="quiet" size="sm" onClick={() => setPriceDrafts(current => ({ ...current,
            [product.id]: { key: row.key, price: comparison?.suggested ? decimalLabel(comparison.suggested, 2) : '' } }))}>Elegir esta línea para ajustar precio</Button>}
        </details>}
        <div className="operation-actions">
          <Button variant="quiet" size="sm" disabled={excelBusy || rows.length + unresolved.length >= maximumLines} onClick={() => setRows(current => current.flatMap(item => item.key !== row.key ? [item] : [item, newRow(item.detail, item.unitId)]))}>Otro lote</Button>
          <Button variant="quiet" size="sm" onClick={() => { setDispatchNow(false); setRows(current => current.filter(item => item.key !== row.key)) }}>Quitar línea</Button>
        </div>
        {!units.length && <p className="form-support">Configura una presentación activa antes de comprar este producto.</p>}
        {prepared[index] && <small>{decimalLabel(prepared[index]!.baseQuantity)} unidades base</small>}
      </fieldset>
    })}
    {allocations.length > 0 && <label className="form-choice"><input type="checkbox" checked={dispatchNow} disabled={disabled}
      onChange={event => setDispatchNow(event.target.checked)} /> Confirmo que la mercadería repartida se despacha físicamente ahora</label>}
    {rows.length > 0 && <div className="operation-actions">
      <strong>Costo de líneas completas S/ {decimalLabel(receiptTotal(valid.map(line => line.input)), 2)}</strong>
      <Button disabled={disabled || excelBusy || unresolved.length > 0 || postingDisabled || valid.length !== rows.length || priceChanges.some(change => change.retailPrice === null) || distribution.some(row => !row.valid)}
        onClick={() => post(valid, priceChanges.flatMap(change => change.retailPrice === null ? [] : [{ ...change, retailPrice: change.retailPrice }]),
          allocations, allocations.length > 0 && dispatchNow)}>{historicalDraft ? 'Guardar líneas del borrador' : allocations.length > 0 && dispatchNow ? 'Confirmar ingreso y despacho' : 'Confirmar recepción e ingresar stock'}</Button>
    </div>}
  </section>
}
