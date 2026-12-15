import { useState } from 'react'
import { ProductLookup } from '../catalog'
import type { ProductDetail } from '../catalog'
import { decimalInput, maximumMoney } from '../../shared/api/decimal'
import { MoneyField, PercentField } from '../../shared/ui/NumericFields'
import { SelectField } from '../../shared/ui/TextField'
import { FormFooter, FormSection } from '../../shared/ui/FormLayout'
import { Button } from '../../shared/ui/Button'
import { UtcDateTimeField } from '../../shared/ui/UtcDateTimeField'
import { validRule } from './api'
import type { RuleInput } from './api'
import { utcTicks } from './instant'

export function RuleForm({ locked, save }: { locked: boolean; save: (productId: string, input: RuleInput) => void }) {
  const [product, setProduct] = useState<ProductDetail | null>(null); const [type, setType] = useState<RuleInput['ruleType']>('fixed'); const [text, setText] = useState(''); const [from, setFrom] = useState(''); const [until, setUntil] = useState('')
  const value = decimalInput(text, maximumMoney, 4); const input = value ? { ruleType: type, value, validFrom: from.trim(), validUntil: until.trim() || null } : null
  const valueProps = { value: text, maxLength: 60, onChange: (event: React.ChangeEvent<HTMLInputElement>) => setText(event.target.value) }
  const start = utcTicks(from.trim()); const end = utcTicks(until.trim())
  const dateError = start !== null && end !== null && end <= start
    ? 'La fecha final debe ser posterior al inicio.' : undefined
  return <section className="task-form" aria-label="Nueva regla de comisión"><fieldset className="task-fieldset task-form" disabled={locked}>
    <ProductLookup administrative disabled={locked} onSelect={setProduct} />{product && <p>Producto consultado: {product.product.name}</p>}
    <FormSection title="Importe y vigencia" columns={2}>
    <SelectField id="commission-type" label="Tipo de regla" value={type} onChange={event => setType(event.target.value as RuleInput['ruleType'])}><option value="fixed">Fijo por unidad base vendida (PEN)</option><option value="percentage">Porcentaje del importe neto de la línea</option></SelectField>
    {type === 'fixed' ? <MoneyField internal label="Comisión fija PEN por unidad base" {...valueProps} />
      : <PercentField label="Porcentaje de comisión" {...valueProps} />}
    <UtcDateTimeField label="Vigente desde" value={from} change={setFrom} required /><UtcDateTimeField label="Vigente hasta · opcional, exclusivo" value={until} change={setUntil} error={dateError} />
    </FormSection>
    </fieldset>
    <p className="form-support">La regla anterior y los importes registrados quedan en el historial.</p>
    <FormFooter docked><Button disabled={locked || !product?.product.isActive || !input || !validRule(input)} onClick={() => { if (product && input && validRule(input)) save(product.product.id, input) }}>Confirmar nueva regla de comisión</Button></FormFooter>
  </section>
}
