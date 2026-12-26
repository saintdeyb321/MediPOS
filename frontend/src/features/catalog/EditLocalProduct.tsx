import { BarcodeField } from '../../shared/ui/IdentityFields'
import { useId, useState } from 'react'
import { useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from './api'
import type { Category, ProductDetail } from './api'
import type { CatalogWrite } from './useCatalogWrite'
import { medicineInput, required } from './forms'
import type { MedicineFields } from './forms'
import { MedicineFieldsForm } from './ProductFields'
import { TextField } from '../../shared/ui/TextField'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid } from '../../shared/ui/FormLayout'

export function EditLocalProduct({ detail, categories, write, docked = true }: { detail: ProductDetail; categories: Category[]; write: CatalogWrite; docked?: boolean }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime(); const p = detail.product
  const [revision] = useState(detail.revision)
  const [name, setName] = useState(p.name); const [brand, setBrand] = useState(p.brandOrLaboratory); const [barcode, setBarcode] = useState(p.barcode ?? ''); const [categoryId, setCategory] = useState(p.categoryId)
  const [medicine, setMedicine] = useState<MedicineFields>({ components: p.medicine?.components.map(c => ({ ...c })) ?? [{ ingredient: '', strengthNormalized: '' }], dosageForm: p.medicine?.dosageForm ?? '', route: p.medicine?.route ?? '', sanitaryRegistration: p.medicine?.sanitaryRegistration ?? '' })
  const [reviewed, setReviewed] = useState(false)
  const clinical = p.productType === 'medicine' ? medicineInput(medicine) : null
  const valid = !p.globalProductId && Boolean(revision) && required(name, 256) && brand.trim().length <= 200 && barcode.trim().length <= 128 && categories.some(c => c.id === categoryId && (c.isActive || c.id === p.categoryId)) && (p.productType !== 'medicine' || required(brand, 200) && Boolean(clinical))
  return <form id={form} className="task-form" aria-label="Corregir producto local" onSubmit={event => { event.preventDefault(); if (http && valid && reviewed) { setReviewed(false); void write.run('metadata', p.id, async signal => (await catalogApi(http).correctLocal(w, p.id, { expectedRevision: revision, name: name.trim(), categoryId, brandOrLaboratory: brand.trim(), barcode: barcode.trim() || null, medicine: clinical }, signal)).id) } }}>
    <p>Corrección documentada del producto local. No cambia precios, tipo, código interno, referencias globales ni snapshots comerciales históricos. No convierte dosis ni declara equivalencia terapéutica.</p>
    <fieldset className="task-fieldset" disabled={write.locked || Boolean(p.globalProductId)} onChange={() => setReviewed(false)}><FormGrid>
      <TextField label="Nombre del producto" value={name} maxLength={256} onChange={e => setName(e.target.value)} />
      <TextField label={p.productType === 'medicine' ? 'Laboratorio o fabricante' : 'Marca (opcional)'} required={p.productType === 'medicine'} value={brand} maxLength={200} onChange={e => setBrand(e.target.value)} />
      <BarcodeField label="Código de barras" value={barcode} maxLength={128} onChange={e => setBarcode(e.target.value)} />
      <label>Categoría<select aria-label="Categoría del producto local" value={categoryId} onChange={e => setCategory(e.target.value)}>{categories.filter(c => c.id === p.categoryId || c.isActive &&
        (c.tenantId === null && c.name.localeCompare('Medicamentos', 'es-PE', { sensitivity: 'base' }) === 0) === (p.productType === 'medicine')).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>
      {p.productType === 'medicine' && <div className="form-span"><MedicineFieldsForm value={medicine} change={setMedicine} disabled={write.locked} /></div>}
    </FormGrid></fieldset>
    <label><input type="checkbox" checked={reviewed} disabled={write.locked || !valid} onChange={e => setReviewed(e.target.checked)} /> Verifiqué los atributos contra su fuente y autorizo la corrección auditada.</label>
    <FormFooter docked={docked}><Button form={form} type="submit" disabled={write.locked || !valid || !reviewed}>Guardar corrección documentada</Button></FormFooter>
  </form>
}
