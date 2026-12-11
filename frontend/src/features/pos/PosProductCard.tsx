import { Package, Pill } from 'lucide-react'
import type { ProductMatch } from '../catalog'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { decimalLabel } from '../../shared/api/decimal'
import { stockState } from './productSelection'

export function PosProductIdentity({ product }: { product: ProductMatch }) {
  const Icon = product.productType === 'medicine' ? Pill : Package
  const medicine = product.medicine
  return <div className="pos-product-identity">
    <span className="pos-product-icon"><Icon size={17} aria-hidden="true" /></span>
    <div>
      <h3>{product.name}</h3>
      {medicine && <p>{[medicine.activeIngredients.join(' · '), medicine.normalizedStrength, medicine.dosageForm].filter(Boolean).join(' • ')}</p>}
      {product.brandOrLaboratory && <p>{product.brandOrLaboratory}</p>}
    </div>
  </div>
}

export function PosProductCard({ product, actionId, disabled, select }: {
  product: ProductMatch; actionId?: string; disabled?: boolean; select: (product: ProductMatch) => void
}) {
  const state = stockState(product)
  return <li className="pos-product-card">
    <PosProductIdentity product={product} />
    <div className="pos-product-stock">
      <Badge tone={state === 'Disponible' ? 'success' : 'warning'}>{state}</Badge>
      <span className="data-caption">Stock vendible: {decimalLabel(product.quantityAvailableBase)} base</span>
    </div>
    <div className="pos-product-action">
      <strong>S/ {decimalLabel(product.retailPrice, 2)} <small>/ base</small></strong>
      <Button id={actionId} size="sm" variant="secondary" disabled={disabled} aria-label={`Agregar ${product.name}`}
        onClick={() => select(product)}>Agregar</Button>
    </div>
  </li>
}
