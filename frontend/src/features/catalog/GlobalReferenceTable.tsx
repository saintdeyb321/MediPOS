import type { ReactNode } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import type { GlobalProduct } from './api'

export function GlobalReferenceTable({ rows, category, action }: { rows: readonly GlobalProduct[]; category: (id: string) => string; action?: (row: GlobalProduct) => ReactNode }) {
  return <DataTable label="Productos globales" density="compact" layout="directory">
    <thead><tr><th scope="col">Producto</th><th scope="col">Categoría</th><th scope="col">Marca o laboratorio</th>
      <th scope="col">Registro sanitario</th>{action && <th scope="col" className="table-action">Acción</th>}</tr></thead>
    <tbody>{rows.map(row => <tr key={row.id}><th scope="row">{row.name}
      {row.medicine && <div className="data-caption">{row.medicine.activeIngredients.join(' · ')} · {row.medicine.normalizedStrength}</div>}
    </th><td>{category(row.categoryId)}</td><td>{row.brandOrLaboratory}</td><td>{row.medicine?.sanitaryRegistration ?? 'Sin dato'}</td>
      {action && <td className="table-action">{action(row)}</td>}</tr>)}</tbody>
  </DataTable>
}
