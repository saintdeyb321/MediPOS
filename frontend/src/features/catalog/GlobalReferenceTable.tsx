import type { ReactNode } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import type { GlobalProduct } from './api'

export function GlobalReferenceTable({ rows, category, action }: { rows: readonly GlobalProduct[]; category: (id: string) => string; action?: (row: GlobalProduct) => ReactNode }) {
  return <DataTable label="Productos globales" density="compact" layout="directory">
    <thead><tr><th scope="col">Producto</th><th scope="col">Principio activo</th><th scope="col">Concentración</th><th scope="col">Forma farmacéutica</th>
      <th scope="col">Registro sanitario</th><th scope="col">Marca o laboratorio</th><th scope="col">Categoría</th>
      {action && <th scope="col" className="table-action">Acción</th>}</tr></thead>
    <tbody>{rows.map(row => <tr key={row.id}><th scope="row">{row.name}</th>
      <td>{row.medicine?.activeIngredients.join(' · ') || '—'}</td><td>{row.medicine?.normalizedStrength || '—'}</td>
      <td>{row.medicine?.dosageForm || '—'}</td><td>{row.medicine?.sanitaryRegistration ?? '—'}</td><td>{row.brandOrLaboratory || '—'}</td>
      <td>{category(row.categoryId)}</td>
      {action && <td className="table-action">{action(row)}</td>}</tr>)}</tbody>
  </DataTable>
}
