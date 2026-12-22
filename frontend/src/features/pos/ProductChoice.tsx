import { useState } from 'react'
import { Minus, Plus } from 'lucide-react'
import { Link } from 'react-router'
import { useWorkspace } from '../access'
import type { ProductMatch } from '../catalog'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { FormFooter, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { Notice } from '../../shared/ui/Notice'
import { QuantityField } from '../../shared/ui/NumericFields'
import { SelectField } from '../../shared/ui/TextField'
import { add, commercialLine, decimalInput, decimalLabel, isCommercialMoney, maximumQuantity, multiply, roundEven2 } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'
import { priceFor } from '../../shared/api/presentationPricing'
import { canSelectQuantity, canSelectUnit, packageIsVerifiable, stockState } from './productSelection'
import type { ProductSelection } from './productSelection'
import { PosProductIdentity } from './PosProductCard'

const one = new JsonNumber('1')
const minusOne = new JsonNumber('-1')

export function ProductChoice({ product, onSelect, disabled, verifying }: {
  product: ProductMatch; onSelect: (selection: ProductSelection) => void; disabled?: boolean; verifying: boolean
}) {
  const workspace = useWorkspace()
  const [unitId, setUnitId] = useState('')
  const [priceKind, setPriceKind] = useState<'retail' | 'wholesale'>('retail')
  const [quantityText, setQuantityText] = useState('1')
  const quantity = decimalInput(quantityText, maximumQuantity, 12)
  const units = product.units.filter(unit => unit.isActive)
  const available = units.filter(item => canSelectUnit(product, item))
  const compatibleRetail = available.filter(item => {
    const price = priceFor('retail', item.presentationPrice, item.conversionToBase, product.retailPrice)
    return price && isCommercialMoney(price.amount)
  })
  const defaults = compatibleRetail.length ? compatibleRetail : available
  const unit = unitId ? units.find(item => item.id === unitId)
    : defaults.find(item => item.isBaseUnit) ?? defaults[0] ?? units[0]
  const legacy = priceKind === 'wholesale' ? product.wholesalePrice : product.retailPrice
  const price = unit ? priceFor(priceKind, unit.presentationPrice, unit.conversionToBase, legacy) : null
  const wholesale = unit ? priceFor('wholesale', unit.presentationPrice, unit.conversionToBase, product.wholesalePrice) : null
  const compatible = price && isCommercialMoney(price.amount)
  const amount = unit && quantity && price ? commercialLine(quantity, unit.conversionToBase, price.amount, Boolean(price.review)) : null
  const fitsStock = Boolean(unit && quantity && canSelectQuantity(product, unit, quantity))
  const canAdd = fitsStock && Boolean(amount)
  const lower = quantity ? add(quantity, minusOne) : null
  const higher = quantity ? add(quantity, one) : one
  const productStock = stockState(product)
  const status = verifying ? 'Disponibilidad no confirmada'
    : fitsStock ? 'Disponible'
    : productStock === 'Disponible' && unit && (quantity ? !fitsStock : !canSelectUnit(product, unit)) ? 'Stock insuficiente para la presentación'
    : productStock
  const blocked = disabled || verifying
  const message = verifying ? 'Verificando disponibilidad en esta sucursal…'
    : unitId && !unit ? 'Elige una presentación activa.' : !unit ? 'El producto no tiene una presentación activa.'
    : !packageIsVerifiable(product, unit) ? 'Empaque sin verificar. Selecciona la unidad base.'
    : !price ? 'Elige un tipo de precio disponible.'
    : !compatible ? 'Pide al propietario que revise este precio en Productos y lo guarde con hasta dos decimales.'
    : !quantity ? 'Ingresa una cantidad positiva.'
    : !fitsStock ? 'La cantidad supera el stock vendible para esta presentación.'
    : !amount ? 'La cantidad o el subtotal supera el límite admitido.' : undefined

  return <div className="task-form">
    <FormSection title="Producto">
      <PosProductIdentity product={product} />
      <div className="pos-product-stock"><Badge tone={status === 'Disponible' ? 'success' : 'warning'}>{status}</Badge>
        {!verifying && <span>Stock vendible: {decimalLabel(product.quantityAvailableBase)} base</span>}</div>
    </FormSection>
    <FormSection title="Configuración de venta" columns={3}>
      <SelectField label="Tipo de precio" value={priceKind} disabled={blocked}
        onChange={event => setPriceKind(event.target.value === 'wholesale' ? 'wholesale' : 'retail')}>
        <option value="retail">Minorista</option><option value="wholesale" disabled={!wholesale}>Mayorista</option>
      </SelectField>
      <SelectField label="Presentación" aria-label={`Presentación de ${product.name}`} value={unit?.id ?? ''} disabled={blocked || !units.length}
        onChange={event => setUnitId(event.target.value)}>
        {!unit && <option value="">{units.length ? 'Elige una presentación' : 'Sin presentaciones activas'}</option>}
        {units.map(item => <option key={item.id} value={item.id} disabled={!packageIsVerifiable(product, item)}>
          {item.name} · {packageIsVerifiable(product, item) ? `${decimalLabel(item.conversionToBase)} base` : 'Empaque sin verificar'}
        </option>)}
      </SelectField>
      <div className="pos-quantity-stepper">
        <QuantityField label="Cantidad a agregar" aria-label={`Cantidad a agregar de ${product.name}`} value={quantityText} maxLength={32} disabled={blocked}
          onChange={event => setQuantityText(event.target.value)} />
        <div className="pos-quantity-buttons">
          <IconButton size="sm" label="Reducir cantidad" disabled={blocked || !unit || !lower || !canSelectQuantity(product, unit, lower)}
            onClick={() => { if (lower) setQuantityText(decimalLabel(lower)) }}><Minus size={16} aria-hidden="true" /></IconButton>
          <IconButton size="sm" label="Aumentar cantidad" disabled={blocked || !unit || !canSelectQuantity(product, unit, higher)}
            onClick={() => setQuantityText(decimalLabel(higher))}><Plus size={16} aria-hidden="true" /></IconButton>
        </div>
      </div>
    </FormSection>
    {price && unit && compatible && !verifying && <FormSection title="Importes">
      <ReadOnlyFields entries={[
        ['Precio por unidad base', legacy && isCommercialMoney(legacy) ? `S/ ${decimalLabel(legacy, 2)}` : 'Sin precio base vigente en céntimos'],
        ['Importe por una presentación', `S/ ${decimalLabel(price.review ? price.amount : roundEven2(multiply(price.amount, unit.conversionToBase)), 2)}`],
        ['Subtotal', amount ? `S/ ${decimalLabel(amount.total, 2)}` : 'Pendiente'],
      ]} />
    </FormSection>}
    {message && <Notice tone={verifying ? 'info' : 'warning'}>{message}
      {price && !compatible && !blocked && workspace.access.role === 'owner' &&
        <> <Link to={workspace.base + '/productos?q=' + encodeURIComponent(product.internalCode)}>Revisar el precio en Productos</Link></>}
    </Notice>}
    <FormFooter docked><Button type="button" disabled={blocked || !canAdd} aria-label={`Agregar al ticket: ${product.name}`}
      onClick={() => { if (!blocked && unit && quantity && canAdd) onSelect({ product, unit, quantity, priceKind }) }}>Agregar al ticket</Button></FormFooter>
  </div>
}
