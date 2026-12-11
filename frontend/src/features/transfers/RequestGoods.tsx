import { useId, useState } from 'react'
import type { Branch } from '../access'
import { ProductLookup } from '../catalog'
import type { ProductDetail } from '../catalog'
import { decimalLabel } from '../../shared/api/decimal'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { SelectField } from '../../shared/ui/TextField'
import { QuantityField } from '../../shared/ui/NumericFields'
import { equalId } from './api'
import type { TransferLineInput } from './api'
import { requestLine, validRequest } from './model'
import type { RequestLine } from './model'

export function RequestGoods({ branches, destinationId, destinationName, disabled, create, cancel }: { branches: readonly Branch[]; destinationId: string; destinationName: string; disabled: boolean; create: (source: string, lines: TransferLineInput[]) => void; cancel?: () => void }) {
  const [source, setSource] = useState(''); const [product, setProduct] = useState<ProductDetail | null>(null); const [unitId, setUnitId] = useState(''); const [quantity, setQuantity] = useState('')
  const [lines, setLines] = useState<RequestLine[]>([]); const id = useId()
  const candidate = product ? requestLine(product, product.units.find(row => equalId(row.id, unitId)), quantity) : null
  const sources = branches.filter(branch => !equalId(branch.id, destinationId))
  return <section className="task-form" aria-label="Solicitar mercadería"><h2>Solicitar mercadería</h2>
    <ReadOnlyFields columns={2} entries={[[ 'Sucursal destino', destinationName ]]} />
    <p className="form-support">El stock se descuenta al despachar. Cada sucursal actúa con sus propios permisos.</p>
    <fieldset disabled={disabled}><legend>Origen, productos y cantidades</legend>
      <SelectField id={id} label="Sucursal origen" value={source} onChange={event => { setSource(event.target.value) }}><option value="">Seleccionar origen consultable</option>{sources.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}</SelectField>
      {!sources.length && <p>No tienes otra sucursal disponible como origen.</p>}
      <ProductLookup disabled={disabled || Boolean(quantity.trim())} onSelect={value => { setProduct(value); setUnitId(''); setQuantity('') }} />
      {product && <><p>{product.product.name}</p>{!product.units.some(unit => unit.isActive) && <p>Sin presentaciones activas. Owner debe configurar o activar una presentación desde Productos antes de solicitar este producto.</p>}
        <FormGrid>
        <SelectField id={id + '-unit'} label="Presentación solicitada" value={unitId} onChange={event => setUnitId(event.target.value)}><option value="">Seleccionar presentación</option>{product.units.filter(unit => unit.isActive).map(unit => <option key={unit.id} value={unit.id}>{unit.name} · {decimalLabel(unit.conversionToBase)} unidades base</option>)}</SelectField>
        <QuantityField label="Cantidad solicitada" value={quantity} maxLength={60} onChange={event => setQuantity(event.target.value)} />
        </FormGrid>
        {candidate && <p className="form-support">Conversión base exacta: {decimalLabel(candidate.base)}</p>}
        <Button variant="secondary" disabled={!candidate || !validRequest([...lines, candidate])} onClick={() => { if (candidate && validRequest([...lines, candidate])) { setLines(current => [...current, candidate]); setQuantity('') } }}>Agregar producto a la solicitud</Button>
      </>}
      <p>Puedes solicitar hasta 200 productos y presentaciones distintos.</p>
      <ul>{lines.map((row, index) => <li key={row.input.businessProductId + '/' + row.input.productUnitId}>{row.name} · {decimalLabel(row.input.quantity)} {row.unit} = {decimalLabel(row.base)} base <Button variant="quiet" onClick={() => { setLines(current => current.filter((_, position) => position !== index)) }}>Quitar {row.name} · {row.unit}</Button></li>)}</ul>
      {quantity.trim() && <p>Agrega la cantidad en edición o vacía el campo antes de enviar.</p>}
    </fieldset>
    <FormFooter>
      {cancel && <Button variant="secondary" onClick={cancel}>Cancelar solicitud</Button>}
      <Button disabled={disabled || !sources.some(branch => equalId(branch.id, source)) || !validRequest(lines) || Boolean(quantity.trim())} onClick={() => { create(source, lines.map(row => row.input)) }}>Enviar solicitud de mercadería</Button>
    </FormFooter>
  </section>
}
