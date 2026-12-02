import { useState } from 'react'
import type { Branch } from '../access'
import { TextField } from '../../shared/ui/TextField'
import { dimensions, periodKinds, sorts } from './contracts'
import type { Dimension, PeriodKind, ReportKind, SalesSort } from './contracts'
import { allowedSort, reportLabels, usesDates, validFilters } from './filters'
import type { ReportFilters as Filters } from './filters'
import { ReportSelectors } from './ReportSelectors'

const periodLabels = { day: 'Hoy', week: 'Semana actual (lunes–domingo)', month: 'Mes actual', year: 'Año actual', custom: 'Rango personalizado' }
const dimensionLabels = { branch: 'Sucursal', employee: 'Empleado', product: 'Producto', category: 'Categoría' }
const sortLabels = { sales_amount_desc: 'Importe: mayor a menor', sales_amount_asc: 'Importe: menor a mayor', sale_count_desc: 'Ventas: mayor a menor', sale_count_asc: 'Ventas: menor a mayor', product_name_asc: 'Nombre de producto', employee_name_asc: 'Nombre de empleado', branch_name_asc: 'Nombre de sucursal' }
export function ReportFilters({ value: f, branches, activeBranch, complete, disabled, change }: { value: Filters; branches: readonly Branch[]; activeBranch: Branch; complete: boolean; disabled: boolean; change: (value: Partial<Filters>) => void }) {
  const [additionalOpen, setAdditionalOpen] = useState(false)
  const options = branches.some(branch => branch.id === activeBranch.id) ? branches : [activeBranch, ...branches]
  return <section aria-label="Filtros de reportes"><fieldset disabled={disabled}><legend className="sr-only">Consulta y alcance</legend>
    <div className="report-filter-fields"><div className="form-field"><label htmlFor="report-kind">Reporte</label><select id="report-kind" value={f.kind} onChange={event => change({ kind: event.target.value as ReportKind, offset: 0 })}>{Object.entries(reportLabels).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</select></div><div className="form-field">
    <label htmlFor="report-branch">Sucursal del reporte</label><select id="report-branch" value={f.branchId} onChange={event => change({ branchId: event.target.value })}><option value="" disabled={!complete}>Todas las sucursales autorizadas</option>{options.map(branch => <option key={branch.id} value={branch.id} disabled={!complete && branch.id !== activeBranch.id}>{branch.name}</option>)}</select>
    </div>
    {['dashboard', 'sales', 'product-rotation'].includes(f.kind) && <div className="form-field"><label htmlFor="report-period">Periodo Lima</label><select id="report-period" value={f.period} onChange={event => change({ period: event.target.value as PeriodKind })}>{periodKinds.map(period => <option key={period} value={period}>{periodLabels[period]}</option>)}</select></div>}
    {usesDates(f) && <><TextField type="date" label={f.kind === 'expirations' ? 'Vencimiento desde' : 'Desde (Lima)'} value={f.from} onChange={event => change({ from: event.target.value })} /><TextField type="date" label={f.kind === 'expirations' ? 'Vencimiento hasta' : 'Hasta (Lima)'} value={f.to} onChange={event => change({ to: event.target.value })} /></>}
    </div>{['sales', 'stock-risk', 'product-rotation', 'commissions'].includes(f.kind) && <details className="inline-help" open={additionalOpen} onToggle={event => setAdditionalOpen(event.currentTarget.open)}><summary>Filtros adicionales y agrupación</summary><div className="form-section-fields">
    {f.kind === 'sales' && <><label htmlFor="report-dimension">Agrupar ventas por</label><select id="report-dimension" value={f.dimension} onChange={event => change({ dimension: event.target.value as Dimension, sort: 'sales_amount_desc' })}>{dimensions.map(dimension => <option key={dimension} value={dimension}>{dimensionLabels[dimension]}</option>)}</select><label htmlFor="report-sort">Orden de ventas</label><select id="report-sort" value={f.sort} onChange={event => change({ sort: event.target.value as SalesSort })}>{sorts.filter(sort => allowedSort(f.dimension, sort)).map(sort => <option key={sort} value={sort}>{sortLabels[sort]}</option>)}</select></>}
    {f.kind === 'stock-risk' && <label><input type="checkbox" checked={f.criticalOnly} onChange={event => change({ criticalOnly: event.target.checked })} /> Solo críticos con mínimo configurado</label>}
    {f.kind === 'product-rotation' && <><label htmlFor="report-rotation">Rotación</label><select id="report-rotation" value={f.rotation} onChange={event => change({ rotation: event.target.value as Filters['rotation'] })}><option value="top">Mayor importe de ventas</option><option value="low_activity">Baja actividad (incluye cero)</option></select></>}
    {additionalOpen && <ReportSelectors filters={f} change={change} />}
    </div></details>}
    {!validFilters(f) && <p role="alert">Revisa el rango de fechas y los filtros admitidos. Máximo {f.kind === 'overview' || f.kind === 'commissions' ? '31' : '366'} días inclusivos.</p>}{!complete && <p>Directorio de sucursales no disponible o incompleto; no se aplica un alcance sin verificar.</p>}
  </fieldset></section>
}
