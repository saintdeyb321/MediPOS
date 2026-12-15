import { BarcodeField } from '../../shared/ui/IdentityFields'
import { useId, useState } from 'react'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from './api'
import type { Category, GlobalProduct, Traceability } from './api'
import { emptyMedicine, medicineInput, prices, required } from './forms'
import { MedicineFieldsForm, MedicineFacts, PriceInputs } from './ProductFields'
import type { CatalogWrite } from './useCatalogWrite'

function TraceabilityField({ value, change }: { value: Traceability; change: (value: Traceability) => void }) {
  return <SelectField label="Trazabilidad de existencias" value={value} onChange={event => change(event.target.value as Traceability)}>
    <option value="simple">Simple</option><option value="lot">Lote</option>
    <option value="expiration">Vencimiento</option><option value="lot_and_expiration">Lote y vencimiento</option>
  </SelectField>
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
  const branches = useBranchDirectory(http && !workspace.branch ? workspace.tenantId : '', workspace.session)
  const [branchId, setBranchId] = useState(workspace.branchId ?? '')
  const receiptBranch = workspace.branchId === branchId ? workspace.branch :
    !branches.isError && branches.data?.find(branch => branch.id === branchId)
  const [submitted, setSubmitted] = useState(false)
  const priceInput = prices(price)
  const saved = Boolean(submitted && write.notice && write.observed && !write.pending && !write.busy && write.error == null)
  const valid = priceInput && barcode.trim().length <= 128
  return <form id={form} className="task-form" aria-label="Asociar producto global" onSubmit={event => {
    event.preventDefault()
    if (!http || !valid || saved || write.locked || !receiptBranch || workspace.viewReady === false) return
    setSubmitted(true)
    void write.run('global', undefined, async signal => (await catalogApi(http).fromGlobal({ tenantId: workspace.tenantId, branchId }, {
      globalProductId: product.id, internalCode: null, barcode: barcode.trim() || null, ...priceInput, isActive: active,
      traceability: product.productType === 'medicine' ? 'lot_and_expiration' : traceability,
    }, signal, requestId)).id, `receipt:${requestId}:${branchId}`)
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
            {!workspace.branch && <SelectField label="Sucursal de la constancia" required value={branchId}
              onChange={event => setBranchId(event.target.value)} disabled={!branches.isSuccess}>
              <option value="">Selecciona una sucursal</option>{!branches.isError && branches.data?.map(branch =>
                <option key={branch.id} value={branch.id}>{branch.name}</option>)}
            </SelectField>}
            <label className="form-choice"><input type="checkbox" checked={active} onChange={event => setActive(event.target.checked)} /> Producto activo</label>
          </FormGrid>
        </fieldset>
        <p className="form-support">Las existencias y las presentaciones se registran por separado.</p>
      </FormSection>
    </FormGrid>
    <FormFooter docked>
      <Button form={form} type="submit" pending={write.busy} disabled={write.locked || saved || !valid || !receiptBranch || workspace.viewReady === false}>{saved ? 'Producto guardado' : 'Añadir producto'}</Button>
    </FormFooter>
    {write.notice && <p role="status">{write.notice}</p>}
  </form>
}

export function CreateProductForm({ categories, write }: { categories: Category[]; write: CatalogWrite }) {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const form = useId()
  const [code, setCode] = useState(''); const [name, setName] = useState(''); const [brand, setBrand] = useState(''); const [barcode, setBarcode] = useState('')
  const [categoryId, setCategory] = useState(''); const [type, setType] = useState<'' | 'medicine' | 'retail'>('')
  const [price, setPrice] = useState({ retail: '', wholesale: '' }); const [active, setActive] = useState(true)
  const [traceability, setTraceability] = useState<Traceability>('simple')
  const [medicine, setMedicine] = useState(emptyMedicine); const [reviewed, setReviewed] = useState(false)
  const requiresSourceReview = type === 'medicine'
  const [submittedCode, setSubmittedCode] = useState('')
  const [requestId] = useState(() => crypto.randomUUID())
  const [chosenBranch, setChosenBranch] = useState('')
  const branches = useBranchDirectory(http && !w.branch ? w.tenantId : '', w.session)
  const options = branches.isSuccess ? branches.data : []
  const branchId = w.branchId ?? (options.some(branch => branch.id === chosenBranch) ? chosenBranch : options.length === 1 ? options[0]!.id : '')
  const sku = code.trim()
  const automatic = !sku
  const priceInput = prices(price); const clinical = medicineInput(medicine)
  const valid = (!automatic || Boolean(branchId)) && sku.length <= 64 && barcode.trim().length <= 128 && priceInput && (type && required(name, 256) && required(brand, 200) &&
    categories.some(row => row.id === categoryId && row.isActive) && (type === 'retail' || clinical))
  const saved = Boolean(submittedCode && write.notice && write.observed && (submittedCode === requestId || write.observed.product.internalCode === submittedCode) && !write.pending && !write.busy && write.error == null)
  return <form id={form} className="task-form" aria-label="Crear producto local" onSubmit={event => {
    event.preventDefault(); if (saved || write.locked || !http || !valid || (requiresSourceReview && !reviewed) || !priceInput) return
    setReviewed(false); setSubmittedCode(sku || requestId)
    const api = catalogApi(http)
    if (type) void write.run('create', undefined, async signal => (await api.create(w, { internalCode: sku || null, name: name.trim(), productType: type, categoryId,
      brandOrLaboratory: brand.trim(), barcode: barcode.trim() || null, medicine: type === 'medicine' ? clinical : null, ...priceInput, isActive: active,
      traceability: type === 'medicine' ? 'lot_and_expiration' : traceability },
      signal, automatic ? { id: requestId, branchId } : undefined)).id, sku || `receipt:${requestId}:${branchId}:local`)
  }}>
    <fieldset className="task-fieldset task-form" disabled={write.locked || saved} onChange={() => setReviewed(false)}>
      <FormSection title="Identificación" columns={3}>
        <div className="form-span-two">
          <TextField label="Nombre del producto" value={name} maxLength={256} required onChange={event => setName(event.target.value)} />
        </div>
        <TextField label="Código interno" placeholder="Automático al guardar" value={code} maxLength={64} onChange={event => setCode(event.target.value)} />
        <SelectField label="Tipo de producto" required value={type} onChange={event => setType(event.target.value === 'medicine' ? 'medicine' : event.target.value === 'retail' ? 'retail' : '')}><option value="">Selecciona</option><option value="medicine">Medicamento</option><option value="retail">Venta general</option></SelectField>
        <SelectField label="Categoría" value={categoryId} required onChange={event => setCategory(event.target.value)}><option value="">Selecciona una categoría existente</option>{categories.filter(row => row.isActive).map(row => <option key={row.id} value={row.id}>{row.name}</option>)}</SelectField>
        {!categories.length && <p className="form-span">Crea una categoría para registrar el producto.</p>}
        <TextField label="Marca o laboratorio documentado" value={brand} maxLength={200} required onChange={event => setBrand(event.target.value)} hint="El titular del registro puede ser distinto del fabricante." />
      </FormSection>
      {requiresSourceReview && <MedicineFieldsForm value={medicine} change={setMedicine} disabled={write.locked} />}
      <FormSection title="Configuración comercial" columns={2}>
        <PriceInputs value={price} change={setPrice} disabled={write.locked} />
        <BarcodeField label="Código de barras (opcional)" value={barcode} maxLength={128} onChange={event => setBarcode(event.target.value)} />
        {type === 'retail' && <TraceabilityField value={traceability} change={setTraceability} />}
        <label className="form-choice"><input type="checkbox" checked={active} onChange={event => setActive(event.target.checked)} /> Producto activo</label>
        {automatic && !w.branch && options.length !== 1 && <SelectField label="Sucursal de la constancia" required value={branchId}
          disabled={!branches.isSuccess} onChange={event => setChosenBranch(event.target.value)}>
          <option value="">Selecciona una sucursal</option>
          {options.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
        </SelectField>}
      </FormSection>
    </fieldset>
    {requiresSourceReview && <label className="form-choice"><input type="checkbox" checked={reviewed} disabled={write.locked || saved} onChange={event => setReviewed(event.target.checked)} /> Verifiqué los atributos del medicamento contra su fuente.</label>}
    <p className="form-support">Las existencias y las presentaciones se registran por separado.</p>
    <FormFooter docked>
      <Button form={form} type="submit" pending={write.busy} disabled={write.locked || saved || !valid || (requiresSourceReview && !reviewed)}>{saved ? 'Producto guardado' : 'Guardar producto'}</Button>
    </FormFooter>
    {write.notice && <p role="status">{write.notice}</p>}
  </form>
}
