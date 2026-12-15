import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { useId, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { DataTable } from '../../shared/ui/DataTable'
import { ChooseOperationBranch } from '../branches/ChooseOperationBranch'
import { TextField } from '../../shared/ui/TextField'
import { FormFooter, FormGrid, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { tenantKey } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import { commercialMoneyInput, decimalLabel, isCommercialMoney, multiply, roundEven2 } from '../../shared/api/decimal'
import { catalogApi } from './api'
import type { ProductDetail, ProductUnit, UnitConfiguration, UnitPriceChange } from './api'
import { prices, unitInputs } from './forms'
import { priceFor } from '../../shared/api/presentationPricing'
import type { JsonNumber } from '../../shared/api/exactJson'
import type { WholesalePriceMode } from '../../shared/api/presentationPricing'
import type { UnitFields } from './forms'
import { MedicineView, PriceInputs } from './ProductFields'
import type { CatalogWrite } from './useCatalogWrite'
import { useAvailability } from './useAvailability'

export type ProductTask = 'prices' | 'status' | 'units' | 'metadata'
export function ProductDetailPanel({ detail, category, write, onEdit }: { detail: ProductDetail; category: string; write: CatalogWrite; onEdit: (task: ProductTask) => void }) {
  const [tab, setTab] = useState<'data' | 'prices' | 'units' | 'stock'>('data')
  const p = detail.product
  return <section className="task-form" aria-label="Detalle del producto">
    {!p.globalProductId && <Button disabled={write.locked} onClick={() => onEdit('metadata')}>Corregir datos del producto local</Button>}
    <div className="task-identity"><h2>{p.name}</h2><p>{p.productType === 'medicine' ? 'Medicamento' : 'Venta general'} · {p.isActive ? 'Activo' : 'Inactivo'}</p></div>
    <nav className="task-tabs" aria-label="Detalle del producto">{([['data', 'Datos'], ['prices', 'Precios'], ['units', 'Presentaciones'], ['stock', 'Lotes y stock']] as const).map(([id, label]) => <Button key={id} variant="quiet" aria-pressed={tab === id} onClick={() => setTab(id)}>{label}</Button>)}</nav>
    {tab === 'data' && <><ReadOnlyFields columns={2} entries={[[ 'Código interno', p.internalCode ], [ 'Categoría', category ],
      [ 'Marca o laboratorio', p.brandOrLaboratory ], [ 'Código de barras', p.barcode ?? 'No indicado' ],
      [ 'Origen', p.globalProductId ? 'Catálogo global' : 'Local del negocio' ]]} />
    <MedicineView value={p.medicine} /><Button variant="secondary" disabled={write.locked} onClick={() => onEdit('status')}>{p.isActive ? 'Desactivar producto' : 'Activar producto'}</Button></>}
    {tab === 'prices' && <><dl className="summary-grid"><div><dt>Minorista · unidad base</dt><dd>S/ {decimalLabel(p.retailPrice, 2)}</dd></div><div><dt>Mayorista · unidad base</dt><dd>{p.wholesalePrice ? `S/ ${decimalLabel(p.wholesalePrice, 2)}` : 'Sin configurar'}</dd></div></dl><Button disabled={write.locked} onClick={() => onEdit('prices')}>Editar precios</Button></>}
    {tab === 'units' && <>
    <h3>Presentaciones configuradas</h3>
    {!detail.units.length ? <p>Aún no tiene presentaciones.</p> : <ul>{detail.units.map(unit => <li key={unit.id}>{unit.name} · Conversión exacta: {decimalLabel(unit.conversionToBase)} · {unit.isBaseUnit ? 'Unidad base' : 'Presentación comercial'} · {unit.isActive ? 'Activa' : 'Inactiva'}
      <p>Precio minorista por presentación: {displayUnitPrice('retail', unit, p.retailPrice)} · Mayorista: {displayUnitPrice('wholesale', unit, p.wholesalePrice)}</p>
    </li>)}</ul>}
    <Button disabled={write.locked} onClick={() => onEdit('units')}>Configurar presentaciones</Button></>}
    {tab === 'stock' && <><ProductStockDetail id={p.id} />
      {p.isActive && detail.units.some(unit => unit.isActive) &&
        <ChooseOperationBranch path={`compras?nueva=1&producto=${p.id}`} action="Registrar recepción" />}
    </>}
  </section>
}

function ProductStockDetail({ id }: { id: string }) {
  const query = useAvailability({ ids: [id] }, true)
  if (query.isError) return <ApiErrorState error={query.error} retry={() => void query.refetch()} />
  if (query.isPending) return <p role="status">Consultando existencias por sucursal…</p>
  const product = query.data?.[0]
  if (!product) return <p>Existencias sin verificar.</p>
  return <DataTable label="Existencias por sucursal">
    <thead><tr><th scope="col">Sucursal</th><th scope="col" className="table-number">Físico (base)</th>
      <th scope="col" className="table-number">Vendible (base)</th></tr></thead>
    <tbody>{product.branches.map(branch => <tr key={branch.branchId}><th scope="row">{branch.branchName}</th>
      <td className="table-number">{decimalLabel(branch.physicalStockBase)}</td><td className="table-number">{decimalLabel(branch.sellableStockBase)}</td>
    </tr>)}</tbody>
    <tfoot><tr><th scope="row">Todas las sucursales</th><td className="table-number">{decimalLabel(product.physicalStockBase)}</td>
      <td className="table-number">{decimalLabel(product.sellableStockBase)}</td></tr></tfoot>
  </DataTable>
}
function displayUnitPrice(kind: 'retail' | 'wholesale', unit: ProductUnit, legacy: JsonNumber | null) {
  const price = priceFor(kind, unit.presentationPrice, unit.conversionToBase, legacy)
  if (!price) return 'No disponible'
  if (!isCommercialMoney(price.amount)) return 'Precio por revisar'
  return 'S/ ' + decimalLabel(price.review ? price.amount : roundEven2(multiply(price.amount, unit.conversionToBase)), 2)
}

export function EditPrices({ detail, write }: { detail: ProductDetail; write: CatalogWrite }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime(); const p = detail.product
  const [value, setValue] = useState({ retail: decimalLabel(p.retailPrice), wholesale: p.wholesalePrice ? decimalLabel(p.wholesalePrice) : '' })
  const input = prices(value)
  const requiresReview = !isCommercialMoney(p.retailPrice) || Boolean(p.wholesalePrice && !isCommercialMoney(p.wholesalePrice))
  return <form id={form} className="task-form" aria-label="Actualizar precios" onSubmit={event => { event.preventDefault(); if (http && input && !write.locked) void write.run('prices', p.id, async signal => (await catalogApi(http).prices(w, p.id, input, signal)).id) }}>
    <ReadOnlyFields columns={2} entries={[[ 'Minorista vigente', `S/ ${decimalLabel(p.retailPrice)}` ],
      [ 'Mayorista vigente', p.wholesalePrice ? `S/ ${decimalLabel(p.wholesalePrice)}` : 'Sin configurar' ]]} />
    <FormSection title="Nuevos precios base" columns={2}><PriceInputs value={value} change={setValue} disabled={write.locked} /></FormSection>
    {requiresReview && <Notice tone="warning">El precio vigente tiene fracciones de céntimo. Elige y guarda el nuevo importe con hasta dos decimales para habilitar nuevas ventas.</Notice>}
    <p className="form-support">Los nuevos precios se aplican a operaciones futuras.</p>
    <FormFooter docked><Button form={form} type="submit" disabled={write.locked || !input}>Guardar precios</Button></FormFooter>
  </form>
}
export function EditStatus({ detail, write }: { detail: ProductDetail; write: CatalogWrite }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime(); const p = detail.product
  return <form id={form} aria-label="Cambiar estado" onSubmit={event => { event.preventDefault(); if (http && !write.locked) void write.run('status', p.id, async signal => (await catalogApi(http).status(w, p.id, !p.isActive, signal)).id) }}>
    <p>Desactivar retira el producto de nuevas operaciones; no elimina su historial.</p>
    <p>{p.name} · {p.isActive ? 'Actualmente activo' : 'Actualmente inactivo'}</p>
    <FormFooter docked><Button form={form} type="submit" variant={p.isActive ? 'danger' : 'primary'} disabled={write.locked}>{p.isActive ? 'Desactivar producto' : 'Activar producto'}</Button></FormFooter>
  </form>
}
export function UnitEditor({ detail, write }: { detail: ProductDetail; write: CatalogWrite }) {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const [revisionInUse, setRevisionInUse] = useState<UnitConfiguration | null>(null)
  const configuration = useQuery({ queryKey: tenantKey(w, 'unit-configuration', w.session.userId, w.access.membershipId, detail.product.id),
    queryFn: ({ signal }) => { if (!http) throw new ApiError(0, 'client.https_required'); return catalogApi(http).unitConfiguration(w, detail.product.id, signal) },
    enabled: Boolean(http), retry: false, staleTime: 15_000, refetchOnWindowFocus: true })
  // A recovery GET must not replace the user's original intent or its optimistic version.
  // The parent remounts this editor only after confirmed save/reconciliation.
  const baseline = revisionInUse ?? configuration.data
  return <section aria-label="Configuración de presentaciones" className="task-form">
    <p className="form-support">Para usar otro factor, añade una presentación. Desactiva las que deban salir de la venta.</p>
    {configuration.isPending && <p role="status">Consultando configuración vigente…</p>}
    {configuration.isError && <ApiErrorState error={configuration.error} title="No pudimos consultar la configuración de presentaciones" retry={() => void configuration.refetch()} />}
    {baseline && <UnitConfigurationForm key={baseline.version} productId={detail.product.id} configuration={baseline} write={write} onEdit={() => setRevisionInUse(baseline)} />}
  </section>
}
interface PriceFields { retail: string; mode: WholesalePriceMode; wholesale: string }
function UnitConfigurationForm({ productId, configuration, write, onEdit }: { productId: string; configuration: UnitConfiguration; write: CatalogWrite; onEdit: () => void }) {
  const form = useId()
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const [rows, setRows] = useState<UnitFields[]>(() => configuration.units.length ? configuration.units.map(unit => ({ id: unit.id, name: unit.name, conversion: decimalLabel(unit.conversionToBase), base: unit.isBaseUnit, active: unit.isActive })) : [{ name: '', conversion: '1', base: true, active: true }])
  const [originalPrices] = useState(() => Object.fromEntries(configuration.units.map(unit => [unit.id, {
    retail: unit.presentationPrice?.retail ? decimalLabel(unit.presentationPrice.retail) : '',
    mode: unit.presentationPrice?.wholesaleMode ?? 'legacy',
    wholesale: unit.presentationPrice?.wholesale ? decimalLabel(unit.presentationPrice.wholesale) : '',
  } satisfies PriceFields])))
  const [unitPrices, setUnitPrices] = useState(originalPrices)
  const input = unitInputs(rows)
  const presentationPrices: UnitPriceChange[] = []
  let pricesValid = true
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
  function change(index: number, patch: Partial<UnitFields>) {
    onEdit()
    setRows(rows.map((row, position) => position === index ? { ...row, ...patch } : patch.base ? { ...row, base: false } : row))
  }
  return <form id={form} className="task-form" aria-label="Guardar configuración de presentaciones" onSubmit={event => { event.preventDefault(); if (http && input && pricesValid && !write.locked) void write.run('units', productId, async signal => { await catalogApi(http).configureUnits(w, productId, configuration.version, input.map((unit, index) => ({ ...unit, id: rows[index]?.id ?? null })), signal, presentationPrices); return productId }) }}>
    <fieldset className="task-fieldset task-form" disabled={write.locked}>{rows.map((row, index) => <FormSection key={index} title={`Presentación ${index + 1}`} columns={2}>
      <TextField label={`Nombre de presentación ${index + 1}`} value={row.name} required maxLength={128} onChange={event => change(index, { name: event.target.value })} />
      <QuantityField label={`Conversión a base ${index + 1}`} value={row.conversion} required maxLength={40} disabled={Boolean(row.id) || row.base} onChange={event => change(index, { conversion: event.target.value })} />
      <label className="form-choice"><input type="radio" name="base-unit" checked={row.base} disabled={configuration.units.length > 0} onChange={() => change(index, { base: true, conversion: '1' })} /> Unidad base {index + 1}</label>
      <label className="form-choice"><input type="checkbox" checked={row.active} onChange={event => change(index, { active: event.target.checked })} /> Presentación activa {index + 1}</label>
      {configuration.presentationPricingEnabled && row.id && row.active && <fieldset className="form-span">
        <legend>Precios de {row.name}</legend>
        <FormGrid columns={3}>
        <MoneyField allowZero label={`Precio minorista por presentación ${index + 1}`}
          hint="Vacío aplica el precio base por factor." value={unitPrices[row.id]!.retail}
          onChange={event => changePrice(row.id!, { retail: event.target.value })} />
        <label>Precio mayorista<select aria-label={`Modalidad mayorista ${index + 1}`} value={unitPrices[row.id]!.mode}
          onChange={event => changePrice(row.id!, { mode: event.target.value === 'override' ? 'override' : event.target.value === 'unavailable' ? 'unavailable' : 'legacy', wholesale: '' })}>
          <option value="legacy">Usar precio base</option><option value="override">Precio por presentación</option>
          <option value="unavailable">Mayorista no disponible</option>
        </select></label>
        {unitPrices[row.id]!.mode === 'override' && <MoneyField allowZero label={`Precio mayorista por presentación ${index + 1}`}
          value={unitPrices[row.id]!.wholesale} onChange={event => changePrice(row.id!, { wholesale: event.target.value })} />}
      </FormGrid></fieldset>}
      {!row.id && !row.base && <Button variant="quiet" onClick={() => { onEdit(); setRows(rows.filter((_, position) => position !== index)) }}>Quitar presentación nueva {index + 1}</Button>}
    </FormSection>)}<div><Button variant="secondary" disabled={rows.length >= 100} onClick={() => { onEdit(); setRows([...rows, { name: '', conversion: '', base: false, active: true }]) }}>Agregar presentación</Button></div></fieldset>
    {!input && <p role="status">Revisa nombres únicos, exactamente una base con factor uno y conversiones positivas de hasta doce decimales.</p>}
    {!pricesValid && <p role="status">Revisa los precios vigentes y guarda importes con hasta dos decimales.</p>}
    <FormFooter docked><Button form={form} type="submit" disabled={write.locked || !input || !pricesValid}>Guardar presentaciones</Button></FormFooter>
  </form>
}
