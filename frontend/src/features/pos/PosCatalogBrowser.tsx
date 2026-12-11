import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { catalogApi } from '../catalog'
import type { ProductMatch } from '../catalog'
import { scopedKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { PageControls } from '../../shared/ui/PageControls'
import { EmptyState } from '../../shared/ui/States'
import { PosProductCard } from './PosProductCard'

export function PosCatalogBrowser({ select, disabled }: { select: (product: ProductMatch) => void; disabled?: boolean }) {
  const w = useWorkspace(); const { http } = useRuntime()
  const [category, setCategory] = useState(''); const [offset, setOffset] = useState(0); const [categoryOffset, setCategoryOffset] = useState(0)
  const enabled = Boolean(http)
  const categories = useQuery({ queryKey: scopedKey(w, 'pos-categories', w.session.userId, w.access.membershipId, categoryOffset), queryFn: ({ signal }) => catalogApi(http!).operationalCategories(w, categoryOffset, 100, signal), enabled, retry: false, staleTime: 60_000, refetchOnWindowFocus: false })
  const products = useQuery({
    queryKey: scopedKey(w, 'product-search', w.session.userId, w.access.membershipId, 'browse', offset, category),
    queryFn: ({ signal }) => catalogApi(http!).posProducts(w, category, offset, 50, signal),
    enabled, retry: false, staleTime: 30_000, refetchOnWindowFocus: false,
  })

  const rows = products.data
  return <section className="pos-browse" aria-label="Explorar catálogo por categoría">
    <div className="category-chips" role="group" aria-label="Categorías disponibles"><Button variant="quiet" aria-pressed={!category} onClick={() => { setCategory(''); setOffset(0) }}>Todas</Button>{!categories.isError && categories.data?.filter(row => row.isActive).map(row => <Button key={row.id} variant="quiet" aria-pressed={category === row.id} onClick={() => { setCategory(row.id); setOffset(0) }}>{row.name}</Button>)}</div>
    {categories.isError && <ApiErrorState error={categories.error} title="No pudimos consultar categorías" retry={() => void categories.refetch()} />}
    {categories.data?.length === 100 && <p className="data-caption">Se muestran las primeras 100 categorías del directorio.</p>}
    {products.isFetching && <p className="loading-strip" role="status">Consultando catálogo…</p>}
    {products.isError && <ApiErrorState error={products.error} title="No pudimos consultar productos" retry={() => void products.refetch()} />}
    {!products.isError && !products.isFetching && rows && (rows.length === 0
      ? <EmptyState title="Sin productos en esta página" description="Prueba otra categoría, cambia de página o utiliza el buscador." />
      : <ul className="pos-product-grid">{rows.map(product => <PosProductCard key={product.businessProductId}
        product={product} disabled={disabled} select={select} />)}</ul>)}
    <PageControls size={100} offset={categoryOffset} count={categories.data?.length} busy={categories.isFetching} change={setCategoryOffset} />
    <PageControls size={50} offset={offset} count={products.isError ? undefined : products.data?.length} busy={products.isFetching} change={setOffset} />
  </section>
}
