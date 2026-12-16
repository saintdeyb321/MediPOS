import type { ReactNode } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { Panel } from '../../shared/ui/Panel'
import type { GlobalProduct } from './api'

export function GlobalReferenceTable({ rows, category, action }: { rows: readonly GlobalProduct[]; category: (id: string) => string; action?: (row: GlobalProduct) => ReactNode }) {
  const hasCodes = rows.some(row => row.digemidCode)
  return <DataTable label="Productos globales" density="compact" layout="directory">
    <thead><tr>{hasCodes && <th scope="col">Código DIGEMID</th>}<th scope="col">Producto</th><th scope="col">Principio activo</th><th scope="col">Concentración</th><th scope="col">Forma farmacéutica</th>
      <th scope="col">Registro sanitario</th><th scope="col">Marca o laboratorio</th><th scope="col">Categoría</th>
      {action && <th scope="col" className="table-action">Acción</th>}</tr></thead>
    <tbody>{rows.map(row => <tr key={row.id}>{hasCodes && <td>{row.digemidCode ?? '—'}</td>}<th scope="row">{row.name}</th>
      <td>{row.medicine?.activeIngredients.join(' · ') || '—'}</td><td>{row.medicine?.normalizedStrength || '—'}</td>
      <td>{row.medicine?.dosageForm || '—'}</td><td>{row.medicine?.sanitaryRegistration ?? '—'}</td><td>{row.brandOrLaboratory || '—'}</td>
      <td>{category(row.categoryId)}</td>
      {action && <td className="table-action">{action(row)}</td>}</tr>)}</tbody>
  </DataTable>
}

export function GlobalReferenceCards({ rows, select }: { rows: readonly GlobalProduct[]; select: (row: GlobalProduct) => ReactNode }) {
  return <ul className="catalog-reference-grid" aria-label="Referencias DIGEMID">{rows.map(row => <li key={row.id}>
    <Panel className="catalog-reference-card">
      <div><h3>{row.name}</h3>
        {row.medicine && <p>{[row.medicine.activeIngredients.join(' · '), row.medicine.normalizedStrength, row.medicine.dosageForm].filter(Boolean).join(' · ')}</p>}
        {row.brandOrLaboratory && <p>{row.brandOrLaboratory}</p>}
        {(row.digemidCode || row.medicine?.sanitaryRegistration) && <p className="data-caption">
          {[row.digemidCode && `DIGEMID ${row.digemidCode}`, row.medicine?.sanitaryRegistration].filter(Boolean).join(' · ')}
        </p>}
      </div>
      {select(row)}
    </Panel>
  </li>)}</ul>
}
