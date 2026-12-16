import { useState } from 'react'
import { LockKeyhole, Package, Pill, ShoppingBasket } from 'lucide-react'
import { ApiErrorState } from '../access'
import { useAvailability } from '../catalog'
import { compare, decimalLabel, isCommercialMoney, zero } from '../../shared/api/decimal'
import { DataSection } from '../../shared/ui/DataSection'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { PageControls } from '../../shared/ui/PageControls'
import { PageHeader } from '../../shared/ui/PageHeader'
import { SmartSearch } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { SaleCartPanel } from './SaleCartPanel'
import './pos.css'

export function GlobalPos() {
  const [input, setInput] = useState('')
  const [search, setSearch] = useState('')
  const [offset, setOffset] = useState(0)
  useDebouncedCommit(input.trim(), search, () => { setSearch(input.trim()); setOffset(0) })
  const products = useAvailability({ q: search, offset, limit: 20, activeOnly: true })
  return <section className="operations">
    <PageHeader icon={ShoppingBasket} eyebrow="" title="Punto de venta" />
    <section className="pos-workbench" aria-label="Punto de venta en vista global">
    <Notice tone="warning">Vista global de las sucursales. Selecciona una sucursal para empezar a vender.</Notice>
    <div className="pos-layout"><div id="buscador-pos" tabIndex={-1}><DataSection toolbar={<SmartSearch label="Buscar producto" placeholder="Nombre, SKU o código de barras" maxLength={128}
      value={input} onChange={event => setInput(event.target.value)} onClear={() => setInput('')} />}
      footer={<PageControls size={20} offset={offset} count={products.data?.length} busy={products.isFetching} change={setOffset} />}>
      {products.isError && <ApiErrorState title="No pudimos verificar el catálogo y sus existencias" error={products.error} retry={() => void products.refetch()} />}
      {products.isPending && <p role="status">Consultando catálogo…</p>}
      {products.isSuccess && products.data.length === 0 && <p>No hay productos en esta consulta.</p>}
      {products.isSuccess && products.data.length > 0 && <ul className="pos-global-cards" aria-label="Catálogo de la botica">{products.data.map(product => {
        const available = compare(product.sellableStockBase, zero) > 0
        const Icon = product.productType === 'medicine' ? Pill : Package
        return <li key={product.businessProductId}><article className="pos-product-card pos-global-card">
          <div className="pos-product-identity"><span className="pos-product-icon"><Icon size={17} aria-hidden="true" /></span><div>
            <strong>{product.productName}</strong><span className="pos-product-meta">{product.internalCode}</span></div></div>
          <div className="pos-product-stock"><Badge tone={available ? 'success' : 'warning'}>{available ? 'Disponible' : 'Sin stock vendible'}</Badge>
            <span className="data-caption">{decimalLabel(product.sellableStockBase)} base</span></div>
          <div className="pos-product-action">{product.retailPrice && isCommercialMoney(product.retailPrice)
            ? <strong>S/ {decimalLabel(product.retailPrice, 2)} <small>/ base</small></strong> : <Badge tone="warning">Precio por revisar</Badge>}</div>
        </article></li>
      })}</ul>}
    </DataSection></div>
    <div className="pos-sale"><SaleCartPanel lines={[]} total={null} error={null} change={() => {}} disabled message="Solo lectura" readOnly />
      <Button disabled><LockKeyhole size={17} aria-hidden="true" />Cobrar</Button></div></div>
    </section>
  </section>
}
