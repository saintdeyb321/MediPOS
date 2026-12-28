import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { ReadOnlyFields } from '../../shared/ui/FormLayout'
import { ShoppingBasket, Trash2 } from 'lucide-react'
import { Panel } from '../../shared/ui/Panel'
import { Badge } from '../../shared/ui/Badge'
import { CheckoutSummary } from './CheckoutSummary'
import { Button } from '../../shared/ui/Button'
import { QuantityField } from '../../shared/ui/NumericFields'
import { Notice } from '../../shared/ui/Notice'
import { decimalLabel } from '../../shared/api/decimal'
import type { JsonNumber } from '../../shared/api/exactJson'
import { changeCartUnit, lineAmounts, lineKey } from './cart'
import type { CartLine } from './cart'

function CartItem({ line, disabled, change, remove }: { line: CartLine; disabled: boolean; change: (line: CartLine) => void; remove: () => void }) {
  const amounts = lineAmounts(line)
  const unit = line.units.find(item => item.id === line.unitId)
  return <li className="cart-item">
    <div className="cart-item-title"><h3>{line.name}</h3><Button variant="quiet" disabled={disabled} onClick={remove} aria-label={`Quitar ${line.name}, ${unit?.name ?? 'presentación'}`}><Trash2 size={16} aria-hidden="true" /></Button></div>
    <div className="cart-item-inputs"><div className="form-field"><label>Presentación
      <select aria-label={`Presentación de ${line.name}`} value={line.unitId} disabled={disabled} onChange={event => change(changeCartUnit(line, event.target.value))}>
        {line.units.filter(item => item.isActive).map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select></label></div>
    <QuantityField label="Cantidad" aria-label={`Cantidad en carrito de ${line.name}, ${unit?.name ?? 'presentación'}`} value={line.quantity}
      maxLength={32} disabled={disabled} onChange={event => change({ ...line, quantity: event.target.value })}
      error={line.priceUnavailable ? 'Esta presentación no tiene el precio elegido.' : !amounts ? 'Revisa la cantidad y su conversión exacta.' : undefined} /></div>
    <p className="cart-item-subtotal">Subtotal estimado <strong>{amounts ? `S/ ${decimalLabel(amounts.total, 2)}` : '—'}</strong></p>
    <InfoAccordion heading="Precio y conversión" description="Cálculo de la presentación y stock consultado.">
    <ReadOnlyFields columns={2} entries={[
      ['Unidades base', amounts ? decimalLabel(amounts.base) : '—'],
      ['Precio estimado por presentación', amounts ? `S/ ${decimalLabel(amounts.unitPrice, 2)}` : '—'],
      ['Subtotal estimado', amounts ? `S/ ${decimalLabel(amounts.total, 2)}` : '—'],
    ]} />
    <p className="muted">Stock consultado: {line.stock ? `${decimalLabel(line.stock)} unidades base` : 'sin consulta actual; actualízalo mediante el buscador'}. El borrador no reserva stock.</p>
    </InfoAccordion>
  </li>
}
export function SaleCartPanel({ lines, total, error, change, disabled, message, readOnly = false }: {
  lines: CartLine[]; total: JsonNumber | null; error: string | null; change: (lines: CartLine[]) => void; disabled: boolean; message: string; readOnly?: boolean
}) {
  return (
    <Panel id="carrito" tabIndex={-1} className="cart-panel" aria-labelledby="cart-title">
      <div className="panel-heading"><h2 id="cart-title"><ShoppingBasket size={18} aria-hidden="true" />Ticket en preparación</h2><Badge>{lines.length} líneas</Badge></div>
      {message && <p className="pos-section-body" role="status">{message}</p>}
      {error && <Notice tone="warning">{error}</Notice>}
      {lines.length ? <ul className="cart-list">{lines.map((line, index) => <CartItem key={lineKey(line)} line={line} disabled={disabled}
        change={updated => change(lines.map((current, at) => at === index ? updated : current))}
        remove={() => change(lines.filter((_, at) => at !== index))} />)}</ul> :
        <p className="cart-empty">{readOnly ? 'Selecciona una sucursal para preparar una venta.' : 'Agrega productos desde el buscador.'}</p>}
      <CheckoutSummary total={total} />
      <a className="button quiet mobile-cart-back" href="#buscador-pos" onClick={event => { event.preventDefault(); document.getElementById('buscador-pos')?.focus() }}>Volver al buscador</a>
    </Panel>
  )
}
