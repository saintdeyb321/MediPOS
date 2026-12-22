import { useId, useState } from 'react'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { BarcodeField } from '../../shared/ui/IdentityFields'
import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { commercialMoneyInput, decimalLabel, multiply, roundEven2 } from '../../shared/api/decimal'
import { useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from './api'
import type { Category, GlobalProduct, InitialUnitInput } from './api'
import { emptyMedicine, medicineInput, required, unitInputs } from './forms'
import { MedicineFieldsForm } from './ProductFields'
import type { CatalogWrite } from './useCatalogWrite'

type AdditionalPresentation = { key: string; name: string; factor: string; price: string }

export function CreateProductForm({ categories, type, write, reference }: {
  categories: Category[]; type: 'medicine' | 'retail'; write: CatalogWrite; reference?: GlobalProduct
}) {
  const workspace = useTenantWorkspace()
  const { http } = useRuntime()
  const form = useId()
  const [requestId] = useState(() => crypto.randomUUID())
  const [name, setName] = useState('')
  const [laboratory, setLaboratory] = useState('')
  const [barcode, setBarcode] = useState('')
  const [category, setCategory] = useState('')
  const [price, setPrice] = useState('')
  const [medicine, setMedicine] = useState(emptyMedicine)
  const [baseName, setBaseName] = useState('')
  const [presentations, setPresentations] = useState<AdditionalPresentation[]>([])
  const [submitted, setSubmitted] = useState(false)
  const isMedicine = type === 'medicine'
  const medicines = categories.find(row => row.tenantId === null && row.isActive &&
    row.name.localeCompare('Medicamentos', 'es-PE', { sensitivity: 'base' }) === 0)
  const retailCategories = categories.filter(row => row.isActive && row.id !== medicines?.id)
  const categoryId = reference?.categoryId ?? (isMedicine ? medicines?.id : category)
  const retailPrice = commercialMoneyInput(price, true)
  const clinical = medicineInput(medicine)
  const initialUnits = unitInputs([
    { name: isMedicine ? baseName : 'Unidad', conversion: '1', base: true, active: true },
    ...presentations.map(row => ({ name: row.name, conversion: row.factor, base: false, active: true })),
  ])
  const pricesByPresentation = presentations.map(row => row.price.trim() ? commercialMoneyInput(row.price, true) : undefined)
  const hasInvalidPrice = pricesByPresentation.includes(null)
  const identified = reference
    ? !isMedicine || required(reference.brandOrLaboratory, 200) && reference.medicine
    : required(name, 256) && (!isMedicine || required(laboratory, 200) && clinical)
  const disabled = write.locked || workspace.viewReady === false

  function changePresentation(key: string, patch: Partial<AdditionalPresentation>) {
    setPresentations(rows => rows.map(row => row.key === key ? { ...row, ...patch } : row))
  }

  async function save(units: InitialUnitInput[]) {
    if (!http || !retailPrice || !categoryId) return
    const api = catalogApi(http)
    const fields = {
      internalCode: null, retailPrice, wholesalePrice: null, isActive: true, barcode: barcode.trim() || null,
      initialUnits: units,
    }
    if (reference) {
      await write.run('global', undefined, async signal => (await api.fromGlobal({ tenantId: workspace.tenantId },
        { ...fields, globalProductId: reference.id }, signal, requestId)).id, `receipt:${requestId}:tenant`)
      return
    }
    await write.run('create', undefined, async signal => (await api.create(workspace, {
      ...fields, productType: type, name: name.trim(), categoryId, stockIntake: true,
      brandOrLaboratory: isMedicine ? laboratory.trim() : '', medicine: isMedicine ? clinical : null,
    }, signal, { id: requestId })).id, `receipt:${requestId}:tenant:local`)
  }

  return <form id={form} className="task-form" aria-label={reference ? 'Asociar producto global' : 'Crear producto local'} onSubmit={event => {
    event.preventDefault()
    if (disabled) return
    setSubmitted(true)
    if (identified && categoryId && retailPrice && initialUnits && !hasInvalidPrice) {
      void save(initialUnits.map((unit, index) => {
        const override = pricesByPresentation[index - 1]
        return override ? { ...unit, retailPricePerPresentation: override } : unit
      }))
    }
  }}>
    <fieldset className="task-fieldset task-form" disabled={disabled}>
      {reference ? <>
        <h3>{reference.name}</h3>
        <ReadOnlyFields entries={[
          ['Principio activo', reference.medicine?.activeIngredients.join(' · ') || 'Sin dato'],
          ['Concentración', reference.medicine?.normalizedStrength || 'Sin dato'],
          ['Presentación', reference.medicine?.dosageForm || 'Sin dato'],
          ['Laboratorio', reference.brandOrLaboratory || 'Sin dato'],
        ]} />
        {!identified && <p className="field-error">La referencia no contiene los datos obligatorios del medicamento.</p>}
      </> : <>
        <FormGrid columns={isMedicine ? 2 : 1}>
          <TextField label="Nombre del producto" value={name} maxLength={256} required
            error={submitted && !required(name, 256) ? 'Ingresa el nombre del producto.' : undefined}
            onChange={event => setName(event.target.value)} />
          {isMedicine && <TextField label="Laboratorio" value={laboratory} maxLength={200} required
            error={submitted && !required(laboratory, 200) ? 'Ingresa el laboratorio.' : undefined}
            onChange={event => setLaboratory(event.target.value)} />}
        </FormGrid>
        {isMedicine ? <>
          <MedicineFieldsForm value={medicine} change={setMedicine} disabled={disabled} compact />
          {!medicines && <p className="field-error">La categoría de sistema Medicamentos no está disponible.</p>}
        </> : <SelectField label="Categoría" value={category} required onChange={event => setCategory(event.target.value)}>
          <option value="">Selecciona una categoría</option>
          {retailCategories.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}
        </SelectField>}
      </>}
      <FormGrid>
        <MoneyField allowZero label="Precio de venta (S/)" value={price} maxLength={32} required
          onChange={event => setPrice(event.target.value)} />
        <BarcodeField label="Código de barras (opcional)" value={barcode} maxLength={128}
          onChange={event => setBarcode(event.target.value)} />
      </FormGrid>
      {isMedicine && <div className="task-form">
        <TextField label="Unidad base de venta" value={baseName} maxLength={128} required
          error={submitted && !required(baseName, 128) ? 'Ingresa la unidad base.' : undefined}
          onChange={event => setBaseName(event.target.value)} />
        {presentations.map((row, index) => {
          const factor = initialUnits?.[index + 1]?.conversionToBase
          return <div className="catalog-component" key={row.key}>
            <FormGrid>
              <TextField label={`Presentación ${index + 1}`} value={row.name} maxLength={128} required
                onChange={event => changePresentation(row.key, { name: event.target.value })} />
              <QuantityField exact label="Unidades base por presentación" value={row.factor} required
                onChange={event => changePresentation(row.key, { factor: event.target.value })} />
            </FormGrid>
            {retailPrice && factor && <MoneyField allowZero label={`Precio de presentación ${index + 1} (opcional)`}
              hint={`Precio calculado S/ ${decimalLabel(roundEven2(multiply(retailPrice, factor)), 2)}`}
              value={row.price} onChange={event => changePresentation(row.key, { price: event.target.value })} />}
            <Button variant="quiet" size="sm" onClick={() => setPresentations(rows => rows.filter(item => item.key !== row.key))}>
              Quitar presentación {index + 1}
            </Button>
          </div>
        })}
        {submitted && !initialUnits && <p className="field-error">Usa nombres distintos y equivalencias positivas.</p>}
        <Button variant="secondary" size="sm" disabled={presentations.length >= 99}
          onClick={() => setPresentations(rows => [...rows, { key: crypto.randomUUID(), name: '', factor: '', price: '' }])}>
          Agregar presentación
        </Button>
      </div>}
    </fieldset>
    <FormFooter docked>
      <Button form={form} type="submit" pending={write.busy} disabled={disabled || !identified && Boolean(reference) || !categoryId && isMedicine}>Guardar</Button>
    </FormFooter>
  </form>
}
