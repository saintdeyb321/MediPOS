import { useState } from 'react'
import { ProductLookup } from '../catalog'
import type { ProductDetail } from '../catalog'
import { decimalInput, maximumMoney } from '../../shared/api/decimal'
import { TextField } from '../../shared/ui/TextField'
import { FormFooter } from '../../shared/ui/FormLayout'
import { Button } from '../../shared/ui/Button'
import { UtcDateTimeField } from '../../shared/ui/UtcDateTimeField'
import { validRule } from './api'
import type { RuleInput } from './api'

export function RuleForm({ locked, save }: { locked: boolean; save: (productId: string, input: RuleInput) => void }) {
  const [product, setProduct] = useState<ProductDetail | null>(null); const [type, setType] = useState<RuleInput['ruleType']>('fixed'); const [text, setText] = useState(''); const [from, setFrom] = useState(''); const [until, setUntil] = useState('')
  const value = decimalInput(text, maximumMoney, 4); const input = value ? { ruleType: type, value, validFrom: from.trim(), validUntil: until.trim() || null } : null
  return <section aria-label="Nueva regla de comisión"><h2>Crear/reemplazar regla de un producto</h2><p>El servidor crea una revisión y desactiva la regla anterior del producto atómicamente. Se conserva el historial y no se recalculan comisiones ya registradas.</p><fieldset disabled={locked}><legend>Producto activo y regla</legend>
    <ProductLookup disabled={locked} onSelect={setProduct} />{product && <p>Producto consultado: {product.product.name}</p>}
    <label htmlFor="commission-type">Tipo de regla</label><select id="commission-type" value={type} onChange={event => setType(event.target.value as RuleInput['ruleType'])}><option value="fixed">Fijo por unidad base vendida (PEN)</option><option value="percentage">Porcentaje del importe neto de la línea</option></select>
    <TextField label={type === 'fixed' ? 'Comisión fija PEN por unidad base' : 'Porcentaje de comisión'} inputMode="decimal" value={text} maxLength={60} onChange={event => setText(event.target.value)} /><p>Positivo, máximo cuatro decimales. Porcentaje hasta 100; fijo hasta {maximumMoney.literal} PEN.</p>
    <UtcDateTimeField label="Vigente desde" value={from} change={setFrom} required /><UtcDateTimeField label="Vigente hasta · opcional, exclusivo" value={until} change={setUntil} /><p>El final, si se indica, debe ser posterior al inicio. Las fechas de esta regla se introducen explícitamente en UTC.</p>
    <FormFooter><Button disabled={!product?.product.isActive || !input || !validRule(input)} onClick={() => { if (product && input && validRule(input)) save(product.product.id, input) }}>Confirmar nueva regla de comisión</Button></FormFooter>
  </fieldset></section>
}
