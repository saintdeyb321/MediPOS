import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { useId, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { DataTable } from '../../shared/ui/DataTable'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { FormFooter, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { tenantKey } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import { commercialMoneyInput, decimalLabel, isCommercialMoney, multiply, roundEven2 } from '../../shared/api/decimal'
import { catalogApi } from './api'
import type { ProductDetail, ProductUnit, UnitConfiguration, UnitPriceChange } from './api'
import { medicinePackages, prices, unitInputs } from './forms'
import { priceFor } from '../../shared/api/presentationPricing'
import type { JsonNumber } from '../../shared/api/exactJson'
import type { WholesalePriceMode } from '../../shared/api/presentationPricing'
import type { UnitFields } from './forms'
import { PriceInputs } from './ProductFields'
import type { CatalogWrite } from './useCatalogWrite'

function displayUnitPrice(kind: 'retail' | 'wholesale', unit: ProductUnit, legacy: JsonNumber | null) {
  const price = priceFor(kind, unit.presentationPrice, unit.conversionToBase, legacy)
  if (!price) return 'No disponible'
  if (!isCommercialMoney(price.amount)) return 'Precio por revisar'
  return 'S/ ' + decimalLabel(price.review ? price.amount : roundEven2(multiply(price.amount, unit.conversionToBase)), 2)
}

export function EditPrices({ detail, write, docked = true, verifiedRevision, showAction = true }: { detail: ProductDetail; write: CatalogWrite; docked?: boolean; verifiedRevision?: string; showAction?: boolean }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime(); const p = detail.product
  const [baseline] = useState(detail)
  const samePrices = decimalLabel(baseline.product.retailPrice) === decimalLabel(p.retailPrice) &&
    (baseline.product.wholesalePrice?.literal ?? null) === (p.wholesalePrice?.literal ?? null)
  const revision = samePrices && verifiedRevision === detail.revision ? verifiedRevision : baseline.revision
  const [value, setValue] = useState({ retail: decimalLabel(p.retailPrice), wholesale: p.wholesalePrice ? decimalLabel(p.wholesalePrice) : '' })
  const input = prices(value)
  const requiresReview = !isCommercialMoney(p.retailPrice) || Boolean(p.wholesalePrice && !isCommercialMoney(p.wholesalePrice))
  return <form id={form} className="task-form" aria-label="Actualizar precios" onSubmit={event => { event.preventDefault(); if (http && input && revision && !write.locked) void write.run('prices', p.id, async signal => (await catalogApi(http).prices(w, p.id, { ...input, expectedVersion: Number(revision) }, signal)).id) }}>
    <ReadOnlyFields columns={2} entries={[[ 'Minorista vigente', `S/ ${decimalLabel(p.retailPrice)}` ],
      [ 'Mayorista vigente', p.wholesalePrice ? `S/ ${decimalLabel(p.wholesalePrice)}` : 'Sin configurar' ]]} />
    <FormSection title="Nuevos precios base" columns={2}><PriceInputs value={value} change={setValue} disabled={write.locked} compact /></FormSection>
    {requiresReview && <Notice tone="warning">El precio vigente tiene fracciones de céntimo. Elige y guarda el nuevo importe con hasta dos decimales para habilitar nuevas ventas.</Notice>}
    <p className="form-support">Los nuevos precios se aplican a operaciones futuras.</p>
    {showAction && <FormFooter docked={docked}><Button form={form} type="submit" disabled={write.locked || !input || !revision}>Guardar precios</Button></FormFooter>}
  </form>
}
export function EditStatus({ detail, write, docked = true }: { detail: ProductDetail; write: CatalogWrite; docked?: boolean }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime(); const p = detail.product
  const [active, setActive] = useState(p.isActive)
  const canSave = active !== p.isActive && !write.locked
  return <form id={form} className="catalog-status-form" aria-label="Cambiar estado" onSubmit={event => { event.preventDefault(); if (http && canSave) void write.run('status', p.id, async signal => (await catalogApi(http).status(w, p.id, active, signal)).id) }}>
    <SelectField label="Estado del producto" value={active ? 'active' : 'inactive'} disabled={write.locked}
      onChange={event => setActive(event.target.value === 'active')}>
      <option value="active">Activo</option><option value="inactive">Inactivo</option>
    </SelectField>
    <FormFooter docked={docked}><Button form={form} type="submit" variant="secondary" disabled={!canSave}>Guardar estado</Button></FormFooter>
  </form>
}
export function UnitEditor({ detail, write, active = true, docked = active }: { detail: ProductDetail; write: CatalogWrite; active?: boolean; docked?: boolean }) {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const [revisionInUse, setRevisionInUse] = useState<UnitConfiguration | null>(null)
  const configuration = useQuery({ queryKey: tenantKey(w, 'unit-configuration', w.session.userId, w.access.membershipId, detail.product.id),
    queryFn: ({ signal }) => { if (!http) throw new ApiError(0, 'client.https_required'); return catalogApi(http).unitConfiguration(w, detail.product.id, signal) },
    enabled: Boolean(http && active), retry: false, staleTime: 15_000, refetchOnWindowFocus: true })
  // A recovery GET must not replace the user's original intent or its optimistic version.
  // The parent remounts this editor only after confirmed save/reconciliation.
  const baseline = revisionInUse ?? configuration.data
  return <section aria-label="Configuración de presentaciones" className="task-form">
    <p className="form-support">Para usar otro factor, añade una presentación. Desactiva las que deban salir de la venta.</p>
    {configuration.isPending && <p role="status">Consultando configuración vigente…</p>}
    {configuration.isError && <ApiErrorState error={configuration.error} title="No pudimos consultar la configuración de presentaciones" retry={() => void configuration.refetch()} />}
    {baseline && <UnitConfigurationForm key={baseline.version} productId={detail.product.id} configuration={baseline} basePrice={detail.product.retailPrice} medicine={detail.product.productType === 'medicine'} write={write} docked={docked} onEdit={() => setRevisionInUse(baseline)} />}
  </section>
}
interface PriceFields { retail: string; mode: WholesalePriceMode; wholesale: string }
function UnitConfigurationForm({ productId, configuration, basePrice, medicine, write, onEdit, docked }: { productId: string; configuration: UnitConfiguration; basePrice: JsonNumber; medicine: boolean; write: CatalogWrite; onEdit: () => void; docked: boolean }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const [rows, setRows] = useState<(UnitFields & { newPrice?: string })[]>(() => configuration.units.length ? [...configuration.units].sort((left, right) => Number(right.isBaseUnit) - Number(left.isBaseUnit)).map(unit => ({ id: unit.id, name: unit.name, conversion: decimalLabel(unit.conversionToBase), base: unit.isBaseUnit, active: unit.isActive })) : [{ name: '', conversion: '1', base: true, active: true }])
  const [originalPrices] = useState(() => Object.fromEntries(configuration.units.map(unit => [unit.id, {
    retail: unit.presentationPrice?.retail ? decimalLabel(unit.presentationPrice.retail,
      isCommercialMoney(unit.presentationPrice.retail) ? 2 : undefined) : '',
    mode: unit.presentationPrice?.wholesaleMode ?? 'legacy',
    wholesale: unit.presentationPrice?.wholesale ? decimalLabel(unit.presentationPrice.wholesale) : '',
  } satisfies PriceFields])))
  const [unitPrices, setUnitPrices] = useState(originalPrices)
  const input = rows.some(row => (!row.id && /^\d+$/u.test(row.name.trim())) || (medicine && !row.id && !/^\d+$/u.test(row.conversion))) ? null : unitInputs(rows)
  const presentationPrices: UnitPriceChange[] = []
  let pricesValid = !rows.some(row => row.newPrice?.trim() && !commercialMoneyInput(row.newPrice, true))
  if (configuration.presentationPricingEnabled) for (const row of rows) {
    if (!row.id) continue
    const value = unitPrices[row.id]!
    if (JSON.stringify(value) === JSON.stringify(originalPrices[row.id])) continue
    const retail = value.retail.trim() ? commercialMoneyInput(value.retail, true) : null
    const wholesale = value.mode === 'override' ? commercialMoneyInput(value.wholesale, true) : null
    if (!row.active || (value.retail.trim() && !retail) || (value.mode === 'override' && !wholesale)) { pricesValid = false; continue }
    presentationPrices.push({ unitId: row.id, prices: { retail, wholesaleMode: value.mode, wholesale } })
  }
  function changePrice(id: string, patch: Partial<PriceFields>) {
    onEdit()
    setUnitPrices(current => ({ ...current, [id]: { ...current[id]!, ...patch } }))
  }
  function change(index: number, patch: Partial<UnitFields & { newPrice?: string }>) {
    onEdit()
    setRows(rows.map((row, position) => position === index ? { ...row, ...patch } : patch.base ? { ...row, base: false } : row))
  }
  return <form id={form} className="task-form" aria-label="Guardar configuración de presentaciones" onSubmit={event => { event.preventDefault(); if (http && input && pricesValid && !write.locked) void write.run('units', productId, async signal => { await catalogApi(http).configureUnits(w, productId, configuration.version, input.map((unit, index) => {
          const row = rows[index]!
          const newPrice = configuration.presentationPricingEnabled && !row.id && row.active
            ? commercialMoneyInput(row.newPrice ?? '', true) : null
          return { ...unit, id: row.id ?? null, ...(newPrice ? { retailPricePerPresentation: newPrice } : {}) }
        }), signal, presentationPrices); return productId }) }}>
    <fieldset className="task-fieldset task-form" disabled={write.locked}>
      <p className="catalog-price-scroll-hint data-caption">Desliza la tabla para ver precios y acciones.</p>
      <DataTable label="Presentaciones y precios" tableClassName="catalog-presentation-table catalog-presentation-editor" density="compact">
        <thead><tr><th scope="col">Presentación</th><th scope="col">Contenido</th><th scope="col">Precio de venta S/</th><th scope="col">Estado o acción</th></tr></thead>
        <tbody>{rows.map((row, index) => {
          const current = configuration.units.find(unit => unit.id === row.id)
          const effective = current ? displayUnitPrice('retail', current, basePrice) : null
          const typed = medicine && !row.id && !row.base
          const preset = medicinePackages.includes(row.name) ? row.name : 'Otra'
          return <tr key={row.id ?? index}><td>
      {typed && <SelectField label={`Tipo de presentación ${index + 1}`} value={preset}
        onChange={event => change(index, { name: event.target.value === 'Otra' ? '' : event.target.value })}>
        {medicinePackages.map(name => <option key={name}>{name}</option>)}<option>Otra</option>
      </SelectField>}
      {(!typed || preset === 'Otra') && <TextField label={`Nombre de presentación ${index + 1}`} value={row.name} required maxLength={128} onChange={event => change(index, { name: event.target.value })} />}
      </td><td><QuantityField integer={medicine && !row.id} label={`Contenido ${index + 1}`} value={row.conversion} required maxLength={40} disabled={Boolean(row.id) || row.base} onChange={event => change(index, { conversion: event.target.value })} /></td><td>
      {effective && <small className="data-caption">{effective}{current?.presentationPrice?.retail != null ? ' · Personalizado' : ' · Automático'}</small>}
      {configuration.presentationPricingEnabled && !row.id && !row.base && row.active &&
        <MoneyField allowZero label={`Precio nuevo ${index + 1}`} hint="Vacío aplica el precio automático." value={row.newPrice ?? ''} onChange={event => change(index, { newPrice: event.target.value })} />}
      {configuration.presentationPricingEnabled && row.id && row.active && !row.base && <>
        <MoneyField allowZero label={`Precio minorista por presentación ${index + 1}`}
          placeholder="Automático" value={unitPrices[row.id]!.retail}
          onChange={event => changePrice(row.id!, { retail: event.target.value })} />
        {unitPrices[row.id]!.retail && <Button size="sm" variant="quiet" onClick={() => changePrice(row.id!, { retail: '' })}>Usar automático</Button>}
        <details><summary>Mayorista</summary><label>Precio mayorista<select aria-label={`Modalidad mayorista ${index + 1}`} value={unitPrices[row.id]!.mode}
          onChange={event => changePrice(row.id!, { mode: event.target.value === 'override' ? 'override' : event.target.value === 'unavailable' ? 'unavailable' : 'legacy', wholesale: '' })}>
          <option value="legacy">Usar precio base</option><option value="override">Precio por presentación</option>
          <option value="unavailable">Mayorista no disponible</option>
        </select></label>
        {unitPrices[row.id]!.mode === 'override' && <MoneyField allowZero label={`Precio mayorista por presentación ${index + 1}`}
          value={unitPrices[row.id]!.wholesale} onChange={event => changePrice(row.id!, { wholesale: event.target.value })} />}
        </details></>}
      </td><td>{row.base ? 'Base' : <label className="form-choice"><input type="checkbox" aria-label={`Presentación activa ${index + 1}`} checked={row.active} onChange={event => change(index, { active: event.target.checked })} /> Activa</label>}
      {!row.id && !row.base && <Button size="sm" variant="quiet" onClick={() => { onEdit(); setRows(rows.filter((_, position) => position !== index)) }}>Quitar</Button>}
      </td></tr>})}</tbody></DataTable>
      <div><Button variant="secondary" disabled={rows.length >= 100} onClick={() => { onEdit(); setRows([...rows, { name: '', conversion: '', base: false, active: true }]) }}>Agregar presentación</Button></div></fieldset>
    {!input && <p role="status">Revisa nombres únicos, exactamente una base con factor uno y conversiones positivas de hasta doce decimales.</p>}
    {!pricesValid && <p role="status">Revisa los precios vigentes y guarda importes con hasta dos decimales.</p>}
    {docked && <FormFooter docked><Button form={form} type="submit" aria-label="Guardar presentaciones" disabled={write.locked || !input || !pricesValid}>Guardar cambios</Button></FormFooter>}
  </form>
}
