import type { ProductMatch, ProductUnit } from '../catalog'
import type { JsonNumber } from '../../shared/api/exactJson'
import { compare, multiply, zero, fits, maximumQuantity } from '../../shared/api/decimal'
export { decimalLabel } from '../../shared/api/decimal'

export interface ProductSelection { product: ProductMatch; unit: ProductUnit; quantity?: JsonNumber; priceKind?: 'retail' | 'wholesale' }

export function stockState(product: ProductMatch) {
  if (!product.units.some(unit => unit.isActive)) return 'Sin presentación activa'
  if (compare(product.quantityAvailableBase, zero) <= 0) return 'Sin stock'
  if (!product.units.some(unit => unit.isActive && packageIsVerifiable(product, unit))) return 'Empaque sin verificar'
  return product.units.some(unit => canSelectUnit(product, unit)) ? 'Disponible' : 'Stock insuficiente para la presentación'
}

export function packageIsVerifiable(product: ProductMatch, unit: ProductUnit) {
  return product.productType !== 'medicine' || unit.isBaseUnit
}

// Only exact decimal coefficients are compared; prices/quantities never pass through Number.
export function canSelectUnit(product: ProductMatch, unit: ProductUnit): boolean {
  if (!unit.isActive || !packageIsVerifiable(product, unit) || !product.units.some(candidate => candidate.id === unit.id)) return false
  try { return compare(unit.conversionToBase, zero) > 0 && compare(product.quantityAvailableBase, unit.conversionToBase) >= 0 }
  catch { return false }
}

export function canSelectQuantity(product: ProductMatch, unit: ProductUnit, quantity: JsonNumber): boolean {
  try {
    const base = multiply(quantity, unit.conversionToBase)
    return unit.isActive && packageIsVerifiable(product, unit) && product.units.some(item => item.id === unit.id) && fits(quantity, maximumQuantity, 12) &&
      fits(base, maximumQuantity, 12) && compare(base, product.quantityAvailableBase) <= 0
  } catch { return false }
}
