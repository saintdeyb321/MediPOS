import { QuantityField } from '../../shared/ui/NumericFields'
import { BarcodeField } from '../../shared/ui/IdentityFields'
import { useId, useState } from 'react'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from './api'
import type { Category, GlobalProduct, Traceability } from './api'
import { emptyMedicine, medicineInput, prices, required, unitInputs } from './forms'
import { MedicineFieldsForm, MedicineFacts, PriceInputs } from './ProductFields'
import type { CatalogWrite } from './useCatalogWrite'

function TraceabilityField({ value, change }: { value: Traceability; change: (value: Traceability) => void }) {
  return <SelectField label="Trazabilidad de existencias" value={value} onChange={event => change(event.target.value as Traceability)}>
    <option value="simple">Simple</option><option value="lot">Lote</option>
    <option value="expiration">Vencimiento</option><option value="lot_and_expiration">Lote y vencimiento</option>
  </SelectField>
}

type InitialPresentation = { base: string; additional: string; factor: string }
const emptyPresentation: InitialPresentation = { base: '', additional: '', factor: '' }
function initialUnits(value: InitialPresentation) {
  if (!value.base.trim() && !value.additional.trim() && !value.factor.trim()) return undefined
  return unitInputs([
    { name: value.base, conversion: '1', base: true, active: true },
    ...(value.additional.trim() || value.factor.trim() ? [{ name: value.additional, conversion: value.factor, base: false, active: true }] : []),
  ])
}
function InitialPresentations({ value, change }: { value: InitialPresentation; change: (value: InitialPresentation) => void }) {
  return <FormSection title="Presentaciones iniciales (opcional)" columns={2}>
    <TextField label="Nombre de la unidad base" value={value.base} maxLength={128} onChange={event => change({ ...value, base: event.target.value })} />
    <TextField label="Presentación adicional" value={value.additional} maxLength={128} onChange={event => change({ ...value, additional: event.target.value })} />
    {(value.additional || value.factor) && <QuantityField exact label="Unidades base por presentación" value={value.factor}
      onChange={event => change({ ...value, factor: event.target.value })} />}
    {initialUnits(value) === null && <p className="field-error">Indica una unidad base y, si añades otra presentación, un nombre distinto y su factor.</p>}
  </FormSection>
}

export function AdoptProductForm({ product, category, write }: { product: GlobalProduct; category?: string; write: CatalogWrite }) {
  const workspace = useTenantWorkspace()
  const { http } = useRuntime()
  const form = useId()
  const [requestId] = useState(() => crypto.randomUUID())
  const [barcode, setBarcode] = useState('')
  const [price, setPrice] = useState({ retail: '', wholesale: '' })
  const [active, setActive] = useState(true)
  const [traceability, setTraceability] = useState<Traceability>('simple')
  const [submitted, setSubmitted] = useState(false)
  const [presentation, setPresentation] = useState(emptyPresentation)
  const units = initialUnits(presentation)
  const priceInput = prices(price)
  const saved = Boolean(submitted && write.notice && write.observed && !write.pending && !write.busy && write.error == null)
  const valid = units !== null && priceInput && barcode.trim().length <= 128
  return <form id={form} className="task-form" aria-label="Asociar producto global" onSubmit={event => {
    event.preventDefault()
    if (!http || saved || write.locked || workspace.viewReady === false) return
    if (!valid) { event.currentTarget.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus(); return }
    setSubmitted(true)
    void write.run('global', undefined, async signal => (await catalogApi(http).fromGlobal({ tenantId: workspace.tenantId }, {
      globalProductId: product.id, internalCode: null, barcode: barcode.trim() || null, ...priceInput, isActive: active,
      traceability: product.productType === 'medicine' ? 'lot_and_expiration' : traceability,
      ...(units ? { initialUnits: units } : {}),
    }, signal, requestId)).id, `receipt:${requestId}:tenant`)
  }}>
    <div className="task-identity"><h3>{product.name}</h3><p>{product.brandOrLaboratory}</p></div>
    <FormGrid layout="sections">
      {product.medicine ? <FormSection title="Información del medicamento">
        <MedicineFacts value={product.medicine} category={category} />
      </FormSection> : <FormSection title="Datos de la referencia">
        <ReadOnlyFields columns={1} entries={category ? [[ 'Categoría', category ]] : [[ 'Tipo de producto', product.productType === 'medicine' ? 'Medicamento' : 'Venta general' ]]} />
      </FormSection>}
      <FormSection title="Configuración comercial">
        <fieldset className="task-fieldset" disabled={write.locked || saved}>
          <FormGrid>
            <PriceInputs value={price} change={setPrice} disabled={write.locked} />
            <BarcodeField label="Código de barras (opcional)" value={barcode} maxLength={128} onChange={event => setBarcode(event.target.value)} />
            {product.productType === 'retail' && <TraceabilityField value={traceability} change={setTraceability} />}
            <ReadOnlyFields columns={1} entries={[[ 'Código interno', 'Automático al guardar' ]]} />
            <label className="form-choice"><input type="checkbox" checked={active} onChange={event => setActive(event.target.checked)} /> Producto activo</label>
          </FormGrid>
        </fieldset>
        <p className="form-support">Puedes registrar existencias después del alta.</p>
      </FormSection>
      <fieldset disabled={write.locked || saved} className="task-fieldset"><InitialPresentations value={presentation} change={setPresentation} /></fieldset>
    </FormGrid>
    <FormFooter docked>
      <Button form={form} type="submit" pending={write.busy} disabled={write.locked || saved || workspace.viewReady === false}>{saved ? 'Producto guardado' : 'Añadir producto'}</Button>
    </FormFooter>
  </form>
}

export function CreateProductForm({ categories, type, write }: { categories: Category[]; type: 'medicine' | 'retail'; write: CatalogWrite }) {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const form = useId()
  const [name, setName] = useState(''); const [brand, setBrand] = useState(''); const [barcode, setBarcode] = useState('')
  const [categoryId, setCategory] = useState('')
  const [price, setPrice] = useState({ retail: '', wholesale: '' }); const [active, setActive] = useState(true)
  const [traceability, setTraceability] = useState<Traceability>('simple')
  const [medicine, setMedicine] = useState(emptyMedicine); const [reviewed, setReviewed] = useState(false)
  const requiresSourceReview = type === 'medicine'
  const [submitted, setSubmitted] = useState(false)
  const [presentation, setPresentation] = useState(emptyPresentation)
  const units = initialUnits(presentation)
  const [requestId] = useState(() => crypto.randomUUID())
  const priceInput = prices(price); const clinical = medicineInput(medicine)
  const valid = units !== null && barcode.trim().length <= 128 && priceInput && required(name, 256) && brand.trim().length <= 200 &&
    categories.some(row => row.id === categoryId && row.isActive) && (type === 'retail' || required(brand, 200) && clinical)
  const saved = Boolean(submitted && write.notice && write.observed && !write.pending && !write.busy && write.error == null)
  return <form id={form} className="task-form" aria-label="Crear producto local" onSubmit={event => {
    event.preventDefault()
    if (saved || write.locked || !http) return
    if (!valid || (requiresSourceReview && !reviewed) || !priceInput) {
      event.currentTarget.querySelector<HTMLElement>('[aria-invalid="true"], input:invalid, select:invalid')?.focus()
      return
    }
    setReviewed(false); setSubmitted(true)
    const api = catalogApi(http)
    void write.run('create', undefined, async signal => (await api.create(w, { internalCode: null, name: name.trim(), productType: type, categoryId,
      brandOrLaboratory: brand.trim(), barcode: barcode.trim() || null, medicine: type === 'medicine' ? clinical : null, ...priceInput, isActive: active,
      traceability: type === 'medicine' ? 'lot_and_expiration' : traceability, ...(units ? { initialUnits: units } : {}) },
      signal, { id: requestId })).id, `receipt:${requestId}:tenant:local`)
  }}>
    <fieldset className="task-fieldset task-form" disabled={write.locked || saved} onChange={() => setReviewed(false)}>
      <FormSection title="Identificación" columns={2}>
        <TextField label="Nombre del producto" value={name} maxLength={256} required onChange={event => setName(event.target.value)}
          error={name && !required(name, 256) ? 'Ingresa el nombre del producto.' : undefined} />
        <SelectField label="Categoría" value={categoryId} required onChange={event => setCategory(event.target.value)}><option value="">Selecciona una categoría existente</option>{categories.filter(row => row.isActive).map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</SelectField>
        {!categories.length && <p className="form-span">Crea una categoría para registrar el producto.</p>}
        <TextField label={type === 'medicine' ? 'Laboratorio o fabricante' : 'Marca (opcional)'} value={brand} maxLength={200} required={type === 'medicine'} onChange={event => setBrand(event.target.value)}
          error={type === 'medicine' && brand && !required(brand, 200) ? 'Ingresa el laboratorio o fabricante.' : undefined}
          hint={type === 'medicine' ? 'El titular del registro puede ser distinto del fabricante.' : undefined} />
      </FormSection>
      {requiresSourceReview && <MedicineFieldsForm value={medicine} change={setMedicine} disabled={write.locked} />}
      <FormSection title="Configuración comercial" columns={2}>
        <PriceInputs value={price} change={setPrice} disabled={write.locked} />
        <BarcodeField label="Código de barras (opcional)" value={barcode} maxLength={128} onChange={event => setBarcode(event.target.value)} />
        {type === 'retail' && <TraceabilityField value={traceability} change={setTraceability} />}
        <label className="form-choice"><input type="checkbox" checked={active} onChange={event => setActive(event.target.checked)} /> Producto activo</label>
      </FormSection>
      <InitialPresentations value={presentation} change={setPresentation} />
    </fieldset>
    {requiresSourceReview && <label className="form-choice"><input required type="checkbox" checked={reviewed} disabled={write.locked || saved} onChange={event => setReviewed(event.target.checked)} /> Verifiqué los atributos del medicamento contra su fuente.</label>}
    <p className="form-support">El código interno se genera al guardar. Las existencias son opcionales.</p>
    <FormFooter docked>
      <Button form={form} type="submit" pending={write.busy} disabled={write.locked || saved || !categories.length}>{saved ? 'Producto guardado' : 'Guardar producto'}</Button>
    </FormFooter>
  </form>
}
