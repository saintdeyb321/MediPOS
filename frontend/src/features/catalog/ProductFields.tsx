import { MoneyField } from '../../shared/ui/NumericFields'
import { TextField } from '../../shared/ui/TextField'
import { Button } from '../../shared/ui/Button'
import { FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import type { Medicine } from './api'
import type { MedicineFields, PriceFields } from './forms'

export function PriceInputs({ value, change, disabled }: { value: PriceFields; change: (value: PriceFields) => void; disabled: boolean }) {
  return <>
    <MoneyField allowZero label="Precio minorista por unidad base (S/)" value={value.retail} maxLength={32} required disabled={disabled} onChange={event => change({ ...value, retail: event.target.value })} />
    <MoneyField allowZero label="Precio mayorista por unidad base (S/, opcional)" value={value.wholesale} maxLength={32} disabled={disabled} onChange={event => change({ ...value, wholesale: event.target.value })} />
  </>
}
export function MedicineFieldsForm({ value, change, disabled }: { value: MedicineFields; change: (value: MedicineFields) => void; disabled: boolean }) {
  return <fieldset disabled={disabled}><legend>Información farmacéutica documentada</legend>
    <p>Transcribe una fuente verificable. No inferimos dosis, fabricante, vigencia del registro ni equivalencias terapéuticas.</p>
    {value.components.map((component, index) => <div key={index} className="catalog-component">
      <TextField label={`Principio activo ${index + 1}`} value={component.ingredient} maxLength={200} required onChange={event => change({ ...value, components: value.components.map((row, position) => position === index ? { ...row, ingredient: event.target.value } : row) })} />
      <TextField label={`Concentración documentada ${index + 1}`} value={component.strengthNormalized} maxLength={128} required onChange={event => change({ ...value, components: value.components.map((row, position) => position === index ? { ...row, strengthNormalized: event.target.value } : row) })} />
      <Button variant="quiet" disabled={value.components.length === 1} onClick={() => change({ ...value, components: value.components.filter((_, position) => position !== index) })}>Quitar componente {index + 1}</Button>
    </div>)}
    <Button variant="secondary" onClick={() => change({ ...value, components: [...value.components, { ingredient: '', strengthNormalized: '' }] })}>Agregar componente</Button>
    <FormGrid columns={3}>
    <TextField label="Forma farmacéutica" value={value.dosageForm} maxLength={128} required onChange={event => change({ ...value, dosageForm: event.target.value })} />
    <TextField label="Vía (opcional)" value={value.route} maxLength={128} onChange={event => change({ ...value, route: event.target.value })} />
    <TextField label="Registro sanitario documentado (opcional)" value={value.sanitaryRegistration} maxLength={128} onChange={event => change({ ...value, sanitaryRegistration: event.target.value })} />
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
