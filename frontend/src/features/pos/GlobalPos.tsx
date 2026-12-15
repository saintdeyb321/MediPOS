import { useState } from 'react'
import { ShoppingBasket } from 'lucide-react'
import { ApiErrorState } from '../access'
import { useAvailability } from '../catalog'
import { decimalLabel } from '../../shared/api/decimal'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { Notice } from '../../shared/ui/Notice'
import { PageControls } from '../../shared/ui/PageControls'
import { PageHeader } from '../../shared/ui/PageHeader'
import { SmartSearch } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'

export function GlobalPos() {
  const [input, setInput] = useState('')
  const [search, setSearch] = useState('')
  const [offset, setOffset] = useState(0)
  useDebouncedCommit(input.trim(), search, () => { setSearch(input.trim()); setOffset(0) })
  const products = useAvailability({ q: search, offset, limit: 20, activeOnly: true })
  return <section className="operations">
    <PageHeader icon={ShoppingBasket} title="Punto de venta" />
    <Notice tone="error">Vista global de las sucursales. Selecciona una sucursal para empezar a vender</Notice>
    <DataSection toolbar={<SmartSearch label="Buscar producto" placeholder="Nombre o código" maxLength={128}
      value={input} onChange={event => setInput(event.target.value)} onClear={() => setInput('')} />}
      footer={<PageControls size={20} offset={offset} count={products.data?.length} busy={products.isFetching} change={setOffset} />}>
      {products.isError && <ApiErrorState title="No pudimos verificar el catálogo y sus existencias" error={products.error} retry={() => void products.refetch()} />}
      {products.isPending && <p role="status">Consultando catálogo…</p>}
      {products.isSuccess && products.data.length === 0 && <p>No hay productos en esta consulta.</p>}
      {products.isSuccess && products.data.length > 0 && <DataTable label="Catálogo de la botica">
        <thead><tr><th scope="col">Producto</th><th scope="col">SKU</th><th scope="col" className="table-number">Vendible (base)</th></tr></thead>
        <tbody>{products.data.map(product => <tr key={product.businessProductId}><th scope="row">{product.productName}</th>
          <td>{product.internalCode}</td><td className="table-number">{decimalLabel(product.sellableStockBase)}</td></tr>)}</tbody>
      </DataTable>}
    </DataSection>
  </section>
}
