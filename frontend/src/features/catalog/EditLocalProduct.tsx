import { BarcodeField } from '../../shared/ui/IdentityFields'
import { useId, useState } from 'react'
import { useRuntime, useTenantWorkspace } from '../access'
import { catalogApi } from './api'
import type { Category, ProductDetail } from './api'
import type { CatalogWrite } from './useCatalogWrite'
import { medicineInput, required } from './forms'
import type { MedicineFields } from './forms'
import { MedicineFieldsForm } from './ProductFields'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid } from '../../shared/ui/FormLayout'

export function EditLocalProduct({ detail, categories, write, docked = true, verifiedRevision }: { detail: ProductDetail; categories: Category[]; write: CatalogWrite; docked?: boolean; verifiedRevision?: string }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime(); const p = detail.product
  const [baseline] = useState(detail)
  const original = baseline.product
  const sameIdentity = original.name === p.name && original.brandOrLaboratory === p.brandOrLaboratory && original.barcode === p.barcode &&
    original.categoryId === p.categoryId && JSON.stringify(original.medicine) === JSON.stringify(p.medicine)
  const revision = sameIdentity && verifiedRevision === detail.revision ? verifiedRevision : baseline.revision
  const [name, setName] = useState(p.name); const [brand, setBrand] = useState(p.brandOrLaboratory); const [barcode, setBarcode] = useState(p.barcode ?? ''); const [categoryId, setCategory] = useState(p.categoryId)
  const [medicine, setMedicine] = useState<MedicineFields>({ components: p.medicine?.components.map(c => ({ ...c })) ?? [{ ingredient: '', strengthNormalized: '' }], dosageForm: p.medicine?.dosageForm ?? '', route: p.medicine?.route ?? '', sanitaryRegistration: p.medicine?.sanitaryRegistration ?? '' })
  const [reviewed, setReviewed] = useState(false)
  const [active, setActive] = useState(p.isActive)
  const clinical = p.productType === 'medicine' ? medicineInput(medicine) : null
  const changed = name.trim() !== original.name || brand.trim() !== original.brandOrLaboratory ||
    (barcode.trim() || null) !== original.barcode || categoryId !== original.categoryId ||
    JSON.stringify(clinical) !== JSON.stringify(original.medicine && medicineInput({
      components: original.medicine.components, dosageForm: original.medicine.dosageForm,
      route: original.medicine.route ?? '', sanitaryRegistration: original.medicine.sanitaryRegistration ?? '',
    }))
  const valid = !p.globalProductId && Boolean(revision) && required(name, 256) && brand.trim().length <= 200 && barcode.trim().length <= 128 && categories.some(c => c.id === categoryId && (c.isActive || c.id === p.categoryId)) && (p.productType !== 'medicine' || required(brand, 200) && Boolean(clinical))
  const statusChanged = active !== p.isActive
  const canSave = !write.locked && (changed || statusChanged) && (!changed || valid && (p.productType !== 'medicine' || reviewed))
  return <form id={form} className="task-form" aria-label="Datos y estado del producto local" onSubmit={event => {
    event.preventDefault()
    if (!http || !canSave) return
    const api = catalogApi(http)
    const saveStatus = async (signal: AbortSignal) => (await api.status(w, p.id, active, signal)).id
    if (!changed) { void write.run('status', p.id, saveStatus); return }
    setReviewed(false)
    void write.run('metadata', p.id, async signal => (await api.correctLocal(w, p.id, {
      expectedRevision: revision, name: name.trim(), categoryId, brandOrLaboratory: brand.trim(),
      barcode: barcode.trim() || null, medicine: clinical,
    }, signal)).id, undefined, statusChanged ? { write: saveStatus } : undefined)
  }}>
    <fieldset className="task-fieldset" disabled={write.locked || Boolean(p.globalProductId)} onChange={() => setReviewed(false)}><FormGrid>
      <TextField label="Nombre del producto" value={name} maxLength={256} onChange={e => setName(e.target.value)} />
      <TextField label={p.productType === 'medicine' ? 'Laboratorio o fabricante' : 'Marca (opcional)'} required={p.productType === 'medicine'} value={brand} maxLength={200} onChange={e => setBrand(e.target.value)} />
      <BarcodeField label="Código de barras" value={barcode} maxLength={128} onChange={e => setBarcode(e.target.value)} />
      <SelectField label="Categoría" aria-label="Categoría del producto local" value={categoryId} onChange={e => setCategory(e.target.value)}>{categories.filter(c => c.id === p.categoryId || c.isActive &&
        (c.tenantId === null && c.name.localeCompare('Medicamentos', 'es-PE', { sensitivity: 'base' }) === 0) === (p.productType === 'medicine')).map(c => <option key={c.id} value={c.id}>{c.name}</option>)}</SelectField>
      {p.productType === 'medicine' && <div className="form-span"><MedicineFieldsForm value={medicine} change={setMedicine} disabled={write.locked} /></div>}
    </FormGrid></fieldset>
    <SelectField label="Estado del producto" value={active ? 'active' : 'inactive'} disabled={write.locked}
      onChange={event => setActive(event.target.value === 'active')}>
      <option value="active">Activo</option><option value="inactive">Inactivo</option>
    </SelectField>
    {p.productType === 'medicine' && <label className="form-choice"><input type="checkbox" checked={reviewed} disabled={write.locked || !valid || !changed} onChange={e => setReviewed(e.target.checked)} /> Verifiqué los atributos contra su fuente y autorizo la corrección auditada.</label>}
    <FormFooter docked={docked}><Button form={form} type="submit" disabled={!canSave} pending={write.busy}>Guardar cambios</Button></FormFooter>
  </form>
}
