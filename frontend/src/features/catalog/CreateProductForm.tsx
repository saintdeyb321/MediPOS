import { useId, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Trash2 } from 'lucide-react'
import { Button, IconButton } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { FormFooter, FormGrid, FormSection } from '../../shared/ui/FormLayout'
import { tenantKey } from '../../shared/api/contracts'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { BarcodeField } from '../../shared/ui/IdentityFields'
import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { commercialMoneyInput, decimalLabel, isCommercialMoney, multiply, roundEven2 } from '../../shared/api/decimal'
import { useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from './api'
import type { Category, GlobalProduct, InitialUnitInput } from './api'
import { emptyMedicine, medicineInput, medicinePackages as packs, required, unitInputs } from './forms'
import { MedicineFieldsForm } from './ProductFields'
import type { CatalogWrite } from './useCatalogWrite'

type AdditionalPresentation = { key: string; name: string; factor: string; price: string | null }
const saleUnits = ['Tableta', 'Cápsula', 'Frasco', 'Tubo', 'Sobre', 'Ampolla', 'Vial', 'Unidad']
const namedUnit = (value: string) => /\p{L}/u.test(value)

function suggestedUnit(form: string) {
  const words = form.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
  const recognized: [RegExp, string][] = [
    [/\b(tableta|comprimido)\w*/, 'Tableta'], [/\bcapsula\w*/, 'Cápsula'],
    [/\b(jarabe|suspension oral|solucion oral|gotas)\b/, 'Frasco'],
    [/\b(crema|gel|pomada|unguento)\b/, 'Tubo'], [/\b(sobre|sachet)\w*/, 'Sobre'],
    [/\bampolla\w*/, 'Ampolla'], [/\bvial\b/, 'Vial'],
  ]
  const matches = recognized.filter(([pattern]) => pattern.test(words))
  return matches.length === 1 ? matches[0]![1] : ''
}

export function CreateProductForm({ categories, type, write, reference, customPricing }: {
  categories: Category[]; type: 'medicine' | 'retail'; write: CatalogWrite; reference?: GlobalProduct; customPricing: boolean
}) {
  const workspace = useTenantWorkspace()
  const { http } = useRuntime()
  const form = useId()
  const [requestId] = useState(() => crypto.randomUUID())
  const [name, setName] = useState('')
  const [referenceSearch, setReferenceSearch] = useState('')
  const [laboratory, setLaboratory] = useState('')
  const [barcode, setBarcode] = useState('')
  const [category, setCategory] = useState('')
  const [price, setPrice] = useState('')
  const [medicine, setMedicine] = useState(emptyMedicine)
  const [baseChoice, setBaseChoice] = useState<string>()
  const [customBase, setCustomBase] = useState('')
  const [presentations, setPresentations] = useState<AdditionalPresentation[]>([])
  const [submitted, setSubmitted] = useState(false)
  const isMedicine = type === 'medicine'
  useDebouncedCommit(name.trim(), referenceSearch, () => setReferenceSearch(name.trim()), isMedicine && !reference)
  const possibleReferences = useQuery({
    queryKey: tenantKey(workspace, 'catalog-reference-name', workspace.session.userId, workspace.access.membershipId, referenceSearch),
    queryFn: ({ signal }) => catalogApi(http!).global(workspace, 0, 20, signal, referenceSearch, false, true),
    enabled: Boolean(http && isMedicine && !reference && referenceSearch.length >= 3), retry: false,
  })
  const hasSimilarReference = referenceSearch === name.trim() && possibleReferences.data?.some(row =>
    row.name.localeCompare(referenceSearch, 'es-PE', { sensitivity: 'base' }) === 0)
  const medicines = categories.find(row => row.tenantId === null && row.isActive &&
    row.name.localeCompare('Medicamentos', 'es-PE', { sensitivity: 'base' }) === 0)
  const retailCategories = categories.filter(row => row.isActive && row.id !== medicines?.id)
  const categoryId = reference?.categoryId ?? (isMedicine ? medicines?.id : category)
  const retailPrice = commercialMoneyInput(price, true)
  const clinical = medicineInput(medicine)
  const base = baseChoice ?? suggestedUnit(reference?.medicine?.dosageForm ?? medicine.dosageForm)
  const baseName = base === 'Otra' ? customBase.trim() : base
  const initialUnits = unitInputs([
    { name: isMedicine ? baseName : 'Unidad', conversion: '1', base: true, active: true },
    ...presentations.map(row => ({ name: row.name, conversion: row.factor, base: false, active: true })),
  ])
  const pricesByPresentation = presentations.map(row => row.price === null ? undefined : commercialMoneyInput(row.price, true))
  const suggestions = presentations.map((_, index) => retailPrice && initialUnits?.[index + 1]
    ? roundEven2(multiply(retailPrice, initialUnits[index + 1]!.conversionToBase)) : null)
  const hasInvalidPrice = pricesByPresentation.includes(null) ||
    suggestions.some((amount, index) => !pricesByPresentation[index] && amount && !isCommercialMoney(amount))
  const validUnits = !isMedicine || namedUnit(baseName) &&
    presentations.every(row => namedUnit(row.name) && /^\d+$/.test(row.factor.trim()))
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
    if (identified && categoryId && retailPrice && initialUnits && validUnits && !hasInvalidPrice) {
      void save(initialUnits.map((unit, index) => {
        const override = customPricing ? pricesByPresentation[index - 1] : undefined
        return override ? { ...unit, retailPricePerPresentation: override } : unit
      }))
    }
  }}>
    {hasSimilarReference && <p className="form-support" role="status">DIGEMID contiene el mismo nombre. Revisa laboratorio, concentración y forma antes de guardar o busca la referencia para incorporarla.</p>}
    <fieldset className="task-fieldset task-form" disabled={disabled}>
      <FormSection title={isMedicine ? 'Datos del medicamento' : 'Datos'}>
      {reference ? <>
        <FormGrid columns={2}>
          <TextField label="Nombre del producto" value={reference.name} readOnly />
          <TextField label="Laboratorio" value={reference.brandOrLaboratory || ''} placeholder="Sin dato" readOnly />
          {isMedicine && <>
            <TextField label="Principio activo" value={reference.medicine?.activeIngredients.join(' · ') ?? ''} placeholder="Sin dato" readOnly />
            <TextField label="Concentración" value={reference.medicine?.normalizedStrength ?? ''} placeholder="Sin dato" readOnly />
            <TextField label="Forma farmacéutica" value={reference.medicine?.dosageForm ?? ''} placeholder="Sin dato" readOnly />
          </>}
        </FormGrid>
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
      <FormGrid columns={isMedicine ? 1 : 2}>
        {!isMedicine && <MoneyField allowZero label="Precio de venta (S/)" value={price} maxLength={32} required
          onChange={event => setPrice(event.target.value)} />}
        <BarcodeField label="Código de barras (opcional)" value={barcode} maxLength={128}
          onChange={event => setBarcode(event.target.value)} />
      </FormGrid>
      </FormSection>
      {isMedicine && <FormSection title="Presentaciones y precios">
        <DataTable label="Presentaciones y precios" density="compact" tableClassName="catalog-presentation-table">
          <thead><tr><th>Presentación</th><th>Contenido</th><th>Precio de venta S/</th><th>Acción</th></tr></thead>
          <tbody><tr>
            <td><SelectField label="Unidad base de venta" value={base} required onChange={event => setBaseChoice(event.target.value)}>
              <option value="">Elige la unidad</option>{[...saleUnits, 'Otra'].map(unit => <option key={unit}>{unit}</option>)}
            </SelectField>
              {base === 'Otra' && <TextField label="Nombre de la unidad" value={customBase} maxLength={128} required
                error={submitted && !namedUnit(baseName) ? 'Escribe un nombre descriptivo.' : undefined}
                onChange={event => setCustomBase(event.target.value)} />}</td>
            <td>1 {baseName.toLowerCase()}</td>
            <td><MoneyField allowZero required label="Precio de venta base (S/)" value={price} maxLength={32}
              onChange={event => setPrice(event.target.value)}
              onBlur={() => { if (retailPrice) setPrice(decimalLabel(retailPrice, 2)) }} /></td>
            <td><span className="data-caption">Base</span></td>
          </tr>{presentations.map((row, index) => {
            const computed = suggestions[index]
            const override = pricesByPresentation[index]
            const preset = packs.includes(row.name) ? row.name : 'Otra'
            return <tr key={row.key}>
              <td><SelectField label={`Presentación ${index + 1}`} value={preset} onChange={event => changePresentation(row.key, { name: event.target.value === 'Otra' ? '' : event.target.value })}>
                {packs.map(pack => <option key={pack}>{pack}</option>)}<option>Otra</option>
              </SelectField>
                {preset === 'Otra' && <TextField label={`Nombre de presentación ${index + 1}`} value={row.name} maxLength={128}
                  required onChange={event => changePresentation(row.key, { name: event.target.value })} />}</td>
              <td><QuantityField integer label={`Contenido en ${baseName.toLowerCase() || 'unidades'} · ${index + 1}`} value={row.factor} required
                onChange={event => changePresentation(row.key, { factor: event.target.value })} /></td>
              <td><MoneyField allowZero readOnly={!customPricing} label={`Precio de presentación ${index + 1}`}
                value={row.price ?? (computed ? decimalLabel(computed, 2) : '')}
                onChange={event => changePresentation(row.key, { price: event.target.value })}
                onBlur={() => { if (override) changePresentation(row.key, { price: decimalLabel(override, 2) }) }} />
                <span className="data-caption">{!customPricing ? 'Automático · personalización no disponible' : row.price === null ? 'Automático' : 'Personalizado'}</span>
                {row.price !== null && <Button size="sm" variant="quiet" onClick={() => changePresentation(row.key, { price: null })}>Usar automático</Button>}</td>
              <td><IconButton label={`Quitar presentación ${index + 1}`} onClick={() => setPresentations(rows => rows.filter(item => item.key !== row.key))}><Trash2 size={16} /></IconButton></td>
            </tr>
          })}</tbody>
        </DataTable>
        {submitted && (!initialUnits || !validUnits) && <p className="field-error" role="alert">Usa nombres descriptivos y distintos, y contenidos enteros positivos.</p>}
        {submitted && hasInvalidPrice && <p className="field-error" role="alert">Revisa los precios de las presentaciones.</p>}
        <Button variant="secondary" size="sm" disabled={presentations.length >= 99}
          onClick={() => setPresentations(rows => [...rows, { key: crypto.randomUUID(), name: packs.find(pack => !rows.some(row => row.name === pack)) ?? '', factor: '', price: null }])}>
          Agregar presentación
        </Button>
      </FormSection>}
    </fieldset>
    <FormFooter docked>
      <Button form={form} type="submit" pending={write.busy} disabled={disabled || !identified && Boolean(reference) || !categoryId && isMedicine}>Guardar</Button>
    </FormFooter>
  </form>
}
