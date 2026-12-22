import { Package, Pill } from 'lucide-react'
import type { ProductMatch } from '../catalog'
import { Badge } from '../../shared/ui/Badge'
import { decimalLabel, isCommercialMoney } from '../../shared/api/decimal'
import { stockState } from './productSelection'

export function PosProductIdentity({ product }: { product: ProductMatch }) {
  const Icon = product.productType === 'medicine' ? Pill : Package
  const medicine = product.medicine
  return <span className="pos-product-identity">
    <span className="pos-product-icon"><Icon size={17} aria-hidden="true" /></span>
    <span>
      <strong>{product.name}</strong>
      {medicine && <span className="pos-product-meta">{[medicine.activeIngredients.join(' · '), medicine.normalizedStrength, medicine.dosageForm].filter(Boolean).join(' • ')}</span>}
      {product.brandOrLaboratory && <span className="pos-product-meta">{product.brandOrLaboratory}</span>}
    </span>
  </span>
}

export function PosProductCard({ product, actionId, disabled, select }: {
  product: ProductMatch; actionId?: string; disabled?: boolean; select: (product: ProductMatch) => void
}) {
  const state = stockState(product)
  return <li>
    <button className="pos-product-card" id={actionId} type="button" disabled={disabled || state !== 'Disponible'} aria-label={`Agregar ${product.name}`}
      onClick={() => select(product)}>
      <PosProductIdentity product={product} />
      <span className="pos-product-stock">
        <Badge tone={state === 'Disponible' ? 'success' : 'warning'}>{state}</Badge>
        <span className="data-caption">Stock vendible: {decimalLabel(product.quantityAvailableBase)} base</span>
      </span>
      <span className="pos-product-action">
        {isCommercialMoney(product.retailPrice)
          ? <strong>S/ {decimalLabel(product.retailPrice, 2)} <small>/ base</small></strong>
          : <Badge tone="warning">Precio base por revisar</Badge>}
      </span>
    </button>
  </li>
}
