import { useState } from 'react'
import type { Branch } from '../access'
import { SelectField } from '../../shared/ui/TextField'
import { DateRangePicker } from '../../shared/ui/TemporalFields'
import { FormGrid } from '../../shared/ui/FormLayout'
import { dimensions, periodKinds, sorts } from './contracts'
import type { Dimension, PeriodKind, ReportKind, SalesSort } from './contracts'
import { allowedSort, reportLabels, usesDates, validFilters } from './filters'
import type { ReportFilters as Filters } from './filters'
import { ReportSelectors } from './ReportSelectors'

const periodLabels = { day: 'Hoy', week: 'Semana actual (lunes–domingo)', month: 'Mes actual', year: 'Año actual', custom: 'Rango personalizado' }
const dimensionLabels = { branch: 'Sucursal', employee: 'Empleado', product: 'Producto', category: 'Categoría' }
const sortLabels = { sales_amount_desc: 'Importe: mayor a menor', sales_amount_asc: 'Importe: menor a mayor', sale_count_desc: 'Ventas: mayor a menor', sale_count_asc: 'Ventas: menor a mayor', product_name_asc: 'Nombre de producto', employee_name_asc: 'Nombre de empleado', branch_name_asc: 'Nombre de sucursal' }
export function ReportFilters({ value: f, branches, activeBranch, complete, disabled, change }: { value: Filters; branches: readonly Branch[]; activeBranch: Branch | null; complete: boolean; disabled: boolean; change: (value: Partial<Filters>) => void }) {
  const [additionalOpen, setAdditionalOpen] = useState(false)
  const options = activeBranch && !branches.some(branch => branch.id === activeBranch.id) ? [activeBranch, ...branches] : branches
  return <section aria-label="Filtros de reportes"><fieldset disabled={disabled}><legend className="sr-only">Consulta y alcance</legend>
    <div className="report-filter-fields"><SelectField id="report-kind" label="Reporte" value={f.kind} onChange={event => change({ kind: event.target.value as ReportKind, offset: 0 })}>{Object.entries(reportLabels).map(([key, label]) => <option key={key} value={key}>{label}</option>)}</SelectField><SelectField id="report-branch" label="Sucursal del reporte" value={f.branchId} onChange={event => change({ branchId: event.target.value })}><option value="" disabled={!complete}>Todas las sucursales autorizadas</option>{options.map(branch => <option key={branch.id} value={branch.id} disabled={!complete && branch.id !== activeBranch?.id}>{branch.name}</option>)}</SelectField>
    {['dashboard', 'sales', 'product-rotation'].includes(f.kind) && <SelectField id="report-period" label="Periodo Lima" value={f.period} onChange={event => change({ period: event.target.value as PeriodKind })}>{periodKinds.map(period => <option key={period} value={period}>{periodLabels[period]}</option>)}</SelectField>}
    {usesDates(f) && <DateRangePicker fromLabel={f.kind === 'expirations' ? 'Vencimiento desde' : 'Desde (Lima)'}
      toLabel={f.kind === 'expirations' ? 'Vencimiento hasta' : 'Hasta (Lima)'} from={f.from} to={f.to}
      changeFrom={from => change({ from })} changeTo={to => change({ to })} />}
    </div>{['sales', 'stock-risk', 'product-rotation', 'commissions'].includes(f.kind) && <details className="inline-help" open={additionalOpen} onToggle={event => setAdditionalOpen(event.currentTarget.open)}><summary>Filtros adicionales y agrupación</summary><FormGrid columns={3}>
    {f.kind === 'sales' && <><SelectField id="report-dimension" label="Agrupar ventas por" value={f.dimension} onChange={event => change({ dimension: event.target.value as Dimension, sort: 'sales_amount_desc' })}>{dimensions.map(dimension => <option key={dimension} value={dimension}>{dimensionLabels[dimension]}</option>)}</SelectField><SelectField id="report-sort" label="Orden de ventas" value={f.sort} onChange={event => change({ sort: event.target.value as SalesSort })}>{sorts.filter(sort => allowedSort(f.dimension, sort)).map(sort => <option key={sort} value={sort}>{sortLabels[sort]}</option>)}</SelectField></>}
    {f.kind === 'stock-risk' && <label><input type="checkbox" checked={f.criticalOnly} onChange={event => change({ criticalOnly: event.target.checked })} /> Solo críticos con mínimo configurado</label>}
    {f.kind === 'product-rotation' && <><SelectField id="report-rotation" label="Rotación" value={f.rotation} onChange={event => change({ rotation: event.target.value as Filters['rotation'] })}><option value="top">Mayor importe de ventas</option><option value="low_activity">Baja actividad (incluye cero)</option></SelectField></>}
    {additionalOpen && <ReportSelectors filters={f} change={change} />}
    </FormGrid></details>}
    {!validFilters(f) && <p role="alert">Revisa el rango de fechas y los filtros admitidos. Máximo {f.kind === 'overview' || f.kind === 'commissions' ? '31' : '366'} días inclusivos.</p>}{!complete && <p>Directorio de sucursales no disponible o incompleto; no se aplica un alcance sin verificar.</p>}
  </fieldset></section>
}
