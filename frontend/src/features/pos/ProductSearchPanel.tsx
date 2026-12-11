import { useEffect, useId, useRef, useState } from 'react'
import { Pill, Package, Plus } from 'lucide-react'
import type { ProductMatch } from '../catalog'
import { ApiErrorState } from '../access'
import { Panel } from '../../shared/ui/Panel'
import { SmartSearch } from '../../shared/ui/TextField'
import { EmptyState, LoadingState } from '../../shared/ui/States'
import { Button } from '../../shared/ui/Button'
import { Badge } from '../../shared/ui/Badge'
import { canSelectQuantity, canSelectUnit, decimalLabel } from './productSelection'
import { decimalInput, maximumQuantity } from '../../shared/api/decimal'
import { QuantityField } from '../../shared/ui/NumericFields'
import type { ProductSelection } from './productSelection'
import { useProductSearch } from './useProductSearch'
import { PosCatalogBrowser } from './PosCatalogBrowser'
import { priceFor } from '../../shared/api/presentationPricing'
import { multiply } from '../../shared/api/decimal'
import { Modal } from '../../shared/ui/Modal'
import { FormFooter } from '../../shared/ui/FormLayout'

function ProductChoice({ product, onSelect, disabled }: { product: ProductMatch; onSelect: (selection: ProductSelection) => void; disabled?: boolean }) {
  const id = useId()
  const [unitId, setUnitId] = useState('')
  const [priceKind, setPriceKind] = useState<'retail' | 'wholesale'>('retail')
  const [quantityText, setQuantityText] = useState('1')
  const quantity = decimalInput(quantityText, maximumQuantity, 12)
  const units = product.units.filter(unit => unit.isActive)
  const unit = units.find(item => item.id === unitId) ??
    units.find(item => item.isBaseUnit && canSelectUnit(product, item)) ?? units.find(item => canSelectUnit(product, item)) ?? units[0]
  const selectedPrice = unit ? priceFor(priceKind, unit.presentationPrice, unit.conversionToBase,
    priceKind === 'wholesale' ? product.wholesalePrice : product.retailPrice) : null
  const wholesale = unit ? priceFor('wholesale', unit.presentationPrice, unit.conversionToBase, product.wholesalePrice) : null
  const selectable = Boolean(selectedPrice && unit && quantity && canSelectQuantity(product, unit, quantity))
  const available = units.some(item => canSelectUnit(product, item))
  return (
    <div className="product-choice">
      <div className="product-result-heading"><span className="product-placeholder">{product.productType === 'medicine' ? <Pill size={26} aria-hidden="true" /> : <Package size={26} aria-hidden="true" />}</span><h3>{product.name}</h3><Badge tone={available ? 'success' : 'warning'}>{available ? 'Stock disponible' : 'Sin presentación vendible'}</Badge></div>
      <p>{product.brandOrLaboratory} · Código: {product.internalCode}</p>
      {product.barcode && <p>Código de barras: {product.barcode}</p>}
      <dl className="product-facts">
        <div><dt>{selectedPrice?.review ? 'Precio por presentación' : 'Precio por unidad base'}</dt><dd>{selectedPrice ? 'S/ ' + decimalLabel(selectedPrice.amount) : 'Sin configurar'}</dd></div>
        <div><dt>Stock vendible en unidades base</dt><dd>{decimalLabel(product.quantityAvailableBase)}</dd></div>
      </dl>
      <div className="product-selection"><label>Tipo de precio<select aria-label="Tipo de precio" value={priceKind} disabled={disabled} onChange={event => setPriceKind(event.target.value === 'wholesale' ? 'wholesale' : 'retail')}><option value="retail">Minorista</option><option value="wholesale" disabled={!wholesale}>Mayorista{!wholesale ? ' · sin configurar' : ''}</option></select></label>
        <div className="form-field"><label htmlFor={id}>Presentación de {product.name}</label>
          <select id={id} value={unit?.id ?? ''} disabled={disabled || units.length === 0} onChange={event => setUnitId(event.target.value)}>
            {units.length === 0 && <option value="">Sin presentaciones activas</option>}
            {units.map(item => <option key={item.id} value={item.id}>{item.name} · {decimalLabel(item.conversionToBase)} unidades base</option>)}
          </select>
        </div>
        <QuantityField label={`Cantidad a agregar de ${product.name}`} value={quantityText} maxLength={32} disabled={disabled}
          onChange={event => setQuantityText(event.target.value)} error={!quantity ? 'Cantidad positiva, hasta 12 decimales.' : undefined} />
      </div>
      <FormFooter docked><Button disabled={disabled || !selectable} aria-describedby={!selectable ? `${id}-availability` : undefined} onClick={() => { if (unit && quantity && selectable) onSelect({ product, unit, quantity, priceKind }) }} aria-label={`Seleccionar ${product.name}`}><Plus size={18} aria-hidden="true" />Agregar al ticket</Button></FormFooter>
      {unit && selectedPrice && <p className="selection-price">S/ {decimalLabel(selectedPrice.review ? selectedPrice.amount : multiply(selectedPrice.amount, unit.conversionToBase))} por {unit.name} · {decimalLabel(unit.conversionToBase)} unidades base</p>}
      {!selectable && <p id={`${id}-availability`}>No hay stock vendible suficiente para esta presentación o no hay presentaciones activas.</p>}
    </div>
  )
}

function focusBarcodeResult(products: readonly ProductMatch[], barcode: string, searchId: string) {
  const exact = products.filter(product => product.barcode === barcode)
  if (exact.length !== 1) return ''
  const id = exact[0]!.businessProductId
  const button = document.getElementById(`${searchId}-${id}`)
  button?.focus()
  return button && document.activeElement === button ? id : ''
}

export function ProductSearchPanel({ onSelect, disabled }: { onSelect: (selection: ProductSelection) => void; disabled?: boolean }) {
  const [input, setInput] = useState('')
  const searchId = useId()
  const focusAfterScan = useRef('')
  const scanProduct = useRef('')
  const resumeScanning = useRef(false)
  useEffect(() => {
    const frame = window.requestAnimationFrame(() => {
      const field = document.getElementById(searchId)
      if (field && document.activeElement === document.body && !field.matches(':disabled') && !document.querySelector('dialog[open]')) field.focus({ preventScroll: true })
    })
    return () => window.cancelAnimationFrame(frame)
  }, [searchId])
  const [choice, setChoice] = useState<ProductMatch | null>(null)
  const { query, ready, text, connected, searchNow } = useProductSearch(input)
  const matches = query.data?.directMatches ?? []
  useEffect(() => {
    if (!ready || query.isFetching || !query.isSuccess || focusAfterScan.current !== text) return
    focusAfterScan.current = ''
    if (document.activeElement?.id !== searchId || document.querySelector('dialog[open]')) return
    scanProduct.current = focusBarcodeResult(query.data.directMatches, text, searchId)
  }, [query.data, query.isFetching, query.isSuccess, ready, searchId, text])
  useEffect(() => {
    if (choice || !resumeScanning.current) return
    resumeScanning.current = false
    const frame = window.requestAnimationFrame(() => {
      const field = document.getElementById(searchId)
      if (field instanceof HTMLInputElement && !field.disabled && !document.querySelector('dialog[open]')) {
        field.focus({ preventScroll: true })
        field.select()
      }
    })
    return () => window.cancelAnimationFrame(frame)
  }, [choice, searchId])
  function addToTicket(selection: ProductSelection) {
    onSelect(selection)
    resumeScanning.current = scanProduct.current === selection.product.businessProductId
    scanProduct.current = ''
    setChoice(null)
  }
  return (
    <Panel className="product-workspace" aria-label="Búsqueda y resultados">
      <div className="pos-search"><SmartSearch id={searchId} label="Buscar producto" placeholder="Nombre, principio activo o código de barras" maxLength={128} value={input} onClear={() => { focusAfterScan.current = ''; scanProduct.current = ''; setInput('') }}
        disabled={!connected || disabled} onChange={event => { focusAfterScan.current = ''; scanProduct.current = ''; setInput(event.target.value) }}
        onKeyDown={event => {
          if (event.key !== 'Enter' || event.nativeEvent.isComposing || !text || disabled) return
          event.preventDefault()
          if (ready && query.isSuccess && !query.isFetching) scanProduct.current = focusBarcodeResult(matches, text, searchId)
          else { focusAfterScan.current = text; searchNow() }
        }}
        hint={!connected ? 'Requiere conexión HTTPS.' : undefined} /></div>
      <div className="product-results" aria-busy={Boolean(text) && (!ready || query.isFetching)}>
        {!text ? <PosCatalogBrowser search={setInput} disabled={disabled} /> :
          !ready || query.isPending || query.isFetching ? <LoadingState label="Buscando productos…" /> :
          query.isError ? <ApiErrorState error={query.error} title="No pudimos buscar productos" retry={() => void query.refetch()} /> :
          matches.length === 0 ? <EmptyState title="Sin coincidencias en esta sucursal" description="No encontramos productos del negocio para esta búsqueda. Prueba otro nombre o código." /> :
          <><p className="product-count" role="status">{matches.length} coincidencias directas en esta sucursal</p>
            <ul className="product-list">{matches.map(product => <li key={product.businessProductId} className="product-tile">
              <span className="product-placeholder">{product.productType === 'medicine' ? <Pill size={22} aria-hidden="true" /> : <Package size={22} aria-hidden="true" />}</span><h3>{product.name}</h3><small>{product.brandOrLaboratory}</small>
              <strong>S/ {decimalLabel(product.retailPrice, 2)} <small>/ base</small></strong><span className="data-caption">Stock vendible: {decimalLabel(product.quantityAvailableBase)} base</span>
              <Button id={`${searchId}-${product.businessProductId}`} variant="secondary" disabled={disabled} onClick={() => setChoice(product)}>Elegir presentación</Button>
            </li>)}</ul></>}
      </div>
      {ready && query.isSuccess && !query.isFetching && text && query.data.equivalentInBranch.length > 0 && <section aria-label="Coincidencias estructuradas en esta sucursal"><h3>Coincidencias estructuradas · misma sucursal</h3><p>No son recomendaciones médicas ni sustitución terapéutica automática. Revisa composición, forma y concentración documentadas.</p><ul>{query.data.equivalentInBranch.map(row => <li key={row.product.businessProductId}><strong>{row.product.name}</strong><p>{row.description} · Stock vendible base: {decimalLabel(row.product.quantityAvailableBase)}</p><Button disabled={disabled} onClick={() => setChoice(row.product)}>Elegir presentación de {row.product.name}</Button></li>)}</ul></section>}
      {ready && query.isSuccess && !query.isFetching && text && query.data.otherBranchAvailability.length > 0 && <section aria-label="Disponibilidad en otras sucursales"><h3>Otras sucursales · solo consulta</h3><ul>{query.data.otherBranchAvailability.map(row => <li key={row.branchId + row.businessProductId}>{[...matches, ...query.data.equivalentInBranch.map(v => v.product)].find(p => p.businessProductId === row.businessProductId)?.name ?? 'Producto relacionado'} · {row.branchName} · {decimalLabel(row.quantityAvailableBase)} base. No se puede agregar este stock al ticket de la sede actual.</li>)}</ul></section>}
      <Modal open={choice !== null} dockedActions icon={choice?.productType === 'medicine' ? Pill : Package} title="Agregar al ticket" onClose={() => setChoice(null)}>
        {choice && <ProductChoice key={choice.businessProductId} product={choice} disabled={disabled} onSelect={addToTicket} />}
      </Modal>
    </Panel>
  )
}
