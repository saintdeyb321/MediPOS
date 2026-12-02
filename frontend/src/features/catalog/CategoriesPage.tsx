import { Link } from 'react-router'
import { LayoutGrid } from 'lucide-react'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { PageHeader } from '../../shared/ui/PageHeader'
import { DataSection } from '../../shared/ui/DataSection'
import { EmptyState } from '../../shared/ui/States'
import { Panel } from '../../shared/ui/Panel'
import { useCategories } from './useCategories'
import './catalog.css'

export function CategoriesPage() {
  const w = useWorkspace()
  if (w.access.role !== 'owner') return <Panel role="alert">Categorías requiere acceso de propietario.</Panel>
  return <CategoryDirectory />
}

function CategoryDirectory() {
  const w = useWorkspace()
  const { http } = useRuntime()
  const categories = useCategories()
  return <section className="catalog-page"><PageHeader icon={LayoutGrid} title="Categorías" />
    <DataSection>{!http ? <p>Se requiere una conexión HTTPS con MediPOS.</p>
      : categories.isError ? <ApiErrorState error={categories.error} retry={() => void categories.refetch()} />
      : categories.isPending ? <p role="status">Consultando categorías…</p>
      : categories.data.length === 0 ? <EmptyState title="No hay categorías disponibles" description="Puedes abrir tus productos sin aplicar un filtro de categoría."
          action={<Link className="button secondary" to={w.base + '/productos'}>Ir a mis productos</Link>} />
      : <ul className="catalog-card-grid">{categories.data.map(category => <li key={category.id}><Panel>
        <h2>{category.name}</h2><Link className="button secondary" to={w.base + '/productos?categoria=' + category.id}>Ver productos de {category.name}</Link>
      </Panel></li>)}</ul>}</DataSection>
  </section>
}
