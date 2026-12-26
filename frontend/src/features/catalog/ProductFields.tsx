import { MoneyField } from '../../shared/ui/NumericFields'
import { TextField } from '../../shared/ui/TextField'
import { Button } from '../../shared/ui/Button'
import { FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import type { Medicine } from './api'
import type { MedicineFields, PriceFields } from './forms'

export function PriceInputs({ value, change, disabled, compact = false }: { value: PriceFields; change: (value: PriceFields) => void; disabled: boolean; compact?: boolean }) {
  return <>
    <MoneyField allowZero label={compact ? 'Minorista base (S/)' : 'Precio minorista por unidad base (S/)'} aria-label="Precio minorista por unidad base (S/)" value={value.retail} maxLength={32} required disabled={disabled} onChange={event => change({ ...value, retail: event.target.value })} />
    <MoneyField allowZero label={compact ? 'Mayorista base (opcional)' : 'Precio mayorista por unidad base (S/, opcional)'} aria-label="Precio mayorista por unidad base (S/, opcional)" value={value.wholesale} maxLength={32} disabled={disabled} onChange={event => change({ ...value, wholesale: event.target.value })} />
  </>
}
export function MedicineFieldsForm({ value, change, disabled, compact = false }: { value: MedicineFields; change: (value: MedicineFields) => void; disabled: boolean; compact?: boolean }) {
  return <fieldset className={compact ? 'catalog-medicine-compact' : undefined} disabled={disabled}>{!compact && <legend>Información farmacéutica documentada</legend>}
    {value.components.map((component, index) => <div key={index} className={compact ? 'catalog-components-compact' : 'catalog-component'}>
      <TextField label={`Principio activo ${index + 1}`} value={component.ingredient} maxLength={200} required onChange={event => change({ ...value, components: value.components.map((row, position) => position === index ? { ...row, ingredient: event.target.value } : row) })} />
      <TextField label={`Concentración documentada ${index + 1}`} value={component.strengthNormalized} maxLength={128} required onChange={event => change({ ...value, components: value.components.map((row, position) => position === index ? { ...row, strengthNormalized: event.target.value } : row) })} />
      {value.components.length > 1 && <Button variant="quiet" onClick={() => change({ ...value, components: value.components.filter((_, position) => position !== index) })}>Quitar componente {index + 1}</Button>}
    </div>)}
    <Button variant={compact ? 'quiet' : 'secondary'} size={compact ? 'sm' : 'md'} onClick={() => change({ ...value, components: [...value.components, { ingredient: '', strengthNormalized: '' }] })}>Agregar componente</Button>
    <FormGrid columns={compact ? 1 : 3}>
    <TextField label="Forma farmacéutica" value={value.dosageForm} maxLength={128} required onChange={event => change({ ...value, dosageForm: event.target.value })} />
    {!compact && <TextField label="Vía (opcional)" value={value.route} maxLength={128} onChange={event => change({ ...value, route: event.target.value })} />}
    {!compact && <TextField label="Registro sanitario documentado (opcional)" value={value.sanitaryRegistration} maxLength={128} onChange={event => change({ ...value, sanitaryRegistration: event.target.value })} />}
    </FormGrid>
  </fieldset>
}
export function MedicineView({ value }: { value: Medicine | null }) {
  return value ? <section aria-label="Datos medicinales"><h3>Información medicinal</h3><MedicineFacts value={value} /></section> : null
}

export function MedicineFacts({ value, category }: { value: Medicine; category?: string }) {
  return <>
    <ReadOnlyFields entries={[
      ['Principio activo', (value.components.length ? value.components.map(row => row.ingredient) : value.activeIngredients).join(' · ')],
      ['Concentración', value.components.length ? value.components.map(row => row.strengthNormalized).join(' · ') : value.normalizedStrength],
      ['Forma farmacéutica', value.dosageForm],
      ...(category ? [['Categoría', category] as const] : []),
      ...(value.sanitaryRegistration ? [['Registro sanitario', value.sanitaryRegistration] as const] : []),
      ...(value.route ? [['Vía documentada', value.route] as const] : []),
    ]} />
    {value.components.length > 1 && <p className="form-support">{value.components.map(row => `${row.ingredient} ${row.strengthNormalized}`).join(' · ')}</p>}
    {!value.components.length && <p className="form-support">La fuente indica la concentración sin asociarla a cada principio activo.</p>}
    <p className="form-support">{value.sanitaryRegistration ? 'El registro publicado no acredita vigencia. ' : ''}La ficha no recomienda sustituciones terapéuticas.</p>
  </>
}
