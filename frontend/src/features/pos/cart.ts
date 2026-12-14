import type { ProductUnit } from '../catalog'
import { JsonNumber } from '../../shared/api/exactJson'
import { add, commercialLine, compare, decimalInput, decimalLabel, isCommercialMoney, maximumQuantity, zero } from '../../shared/api/decimal'
import { priceFor } from '../../shared/api/presentationPricing'
import type { PriceReview } from '../../shared/api/presentationPricing'
import type { ProductSelection } from './productSelection'
import type { SaleLineInput, SaleState } from './sales.api'

export interface CartLine {
  productId: string; name: string; unitId: string; units: ProductUnit[]; quantity: string
  priceKind: 'retail' | 'wholesale'; basePrice: JsonNumber; stock: JsonNumber | null; presentationPrice?: PriceReview; legacyUnavailable?: boolean; priceUnavailable?: boolean
}
export const lineKey = (line: CartLine) => `${line.productId}/${line.unitId}/${line.priceKind}`
export const quantityValue = (line: CartLine) => decimalInput(line.quantity, maximumQuantity, 12)
export function lineAmounts(line: CartLine) {
  const quantity = quantityValue(line); const unit = line.units.find(item => item.id === line.unitId && item.isActive)
  if (!quantity || !unit || line.priceUnavailable) return null
  return commercialLine(quantity, unit.conversionToBase, line.presentationPrice?.amount ?? line.basePrice, Boolean(line.presentationPrice))
}
export function cartError(lines: CartLine[]): string | null {
  if (lines.length > 200) return 'El borrador admite hasta 200 líneas.'
  if (new Set(lines.map(lineKey)).size !== lines.length) return 'Esta presentación ya está en el carrito. Ajusta su cantidad.'
  const used = new Map<string, JsonNumber>(); const stock = new Map<string, JsonNumber>()
  let total = zero
  for (const line of lines) {
    if (!isCommercialMoney(line.presentationPrice?.amount ?? line.basePrice)) return 'Pide al propietario que revise el precio en Productos. Quita la línea y vuelve a agregarla con el precio vigente.'
    const amounts = lineAmounts(line)
    if (!amounts) return 'Revisa cantidades, presentaciones e importes: deben ser positivos y representables exactamente.'
    used.set(line.productId, add(used.get(line.productId) ?? zero, amounts.base))
    if (line.stock && (!stock.has(line.productId) || compare(line.stock, stock.get(line.productId)!) < 0)) stock.set(line.productId, line.stock)
    total = add(total, amounts.total)
  }
  for (const [id, available] of stock) if (compare(used.get(id)!, available) > 0) return 'La cantidad acumulada de un producto supera el stock consultado en unidades base.'
  return isCommercialMoney(total) ? null : 'El total supera el importe admitido.'
}
export function addSelection(lines: CartLine[], selection: ProductSelection): CartLine[] {
  const { product, unit } = selection
  const priceKind = selection.priceKind ?? 'retail'
  const legacy = priceKind === 'wholesale' ? product.wholesalePrice : product.retailPrice
  const price = priceFor(priceKind, unit.presentationPrice, unit.conversionToBase, legacy)
  if (!price) throw new Error('Esta presentación no tiene precio mayorista disponible.')
  const next = lines.map(line => {
    if (line.productId !== product.businessProductId) return line
    if (line.presentationPrice || product.units.some(value => value.presentationPrice))
      return { ...line, stock: product.quantityAvailableBase }
    return { ...line, units: product.units, stock: product.quantityAvailableBase,
      basePrice: line.priceKind === 'retail' ? product.retailPrice : product.wholesalePrice ?? line.basePrice }
  })
  const existing = next.find(line => line.productId === product.businessProductId && line.unitId === unit.id && line.priceKind === priceKind)
  const quantity = selection.quantity ?? new JsonNumber('1')
  if (existing) {
    if (existing.presentationPrice?.version !== price.review?.version ||
      compare(existing.presentationPrice?.amount ?? existing.basePrice, price.amount) !== 0)
      throw new Error('El precio cambió. Quita la línea y agrégala de nuevo para revisar el precio vigente.')
    const previous = quantityValue(existing)
    if (!previous) throw new Error('Corrige la cantidad de esta línea antes de agregar más unidades.')
    existing.quantity = add(previous, quantity).literal
  } else next.push({ productId: product.businessProductId, name: product.name, unitId: unit.id, units: product.units,
    quantity: quantity.literal, priceKind, basePrice: legacy ?? price.amount, stock: product.quantityAvailableBase,
    presentationPrice: price.review, legacyUnavailable: legacy === null })
  const error = cartError(next)
  if (error) throw new Error(error)
  return next
}
export function changeCartUnit(line: CartLine, unitId: string): CartLine {
  const unit = line.units.find(value => value.id === unitId)
  if (!unit || unit.id === line.unitId) return line
  const price = priceFor(line.priceKind, unit.presentationPrice, unit.conversionToBase, line.legacyUnavailable ? null : line.basePrice)
  return { ...line, unitId, presentationPrice: price?.review, priceUnavailable: price === null }
}
export const estimateTotal = (lines: CartLine[]) => lines.reduce((total, line) => add(total, lineAmounts(line)?.total ?? zero), zero)
export function saleInputs(lines: CartLine[]): SaleLineInput[] {
  if (cartError(lines)) throw new Error('Invalid cart')
  return lines.map(line => ({ businessProductId: line.productId, productUnitId: line.unitId, quantity: quantityValue(line)!, priceKind: line.priceKind, ...(line.presentationPrice ? { presentationPrice: line.presentationPrice } : {}) }))
}
export function restoreCart(sale: SaleState): CartLine[] {
  return sale.lines.map(line => ({ productId: line.businessProductId, name: line.productNameSnapshot,
    unitId: line.productUnitIdSnapshot, quantity: decimalLabel(line.quantity), basePrice: line.unitPriceSnapshot, priceKind: line.priceKind, stock: null,
    presentationPrice: line.presentationPriceVersion ? { version: line.presentationPriceVersion, amount: line.unitPriceSnapshot, conversion: line.conversionToBaseSnapshot } : undefined,
    units: [{ id: line.productUnitIdSnapshot, name: line.unitNameSnapshot, conversionToBase: line.conversionToBaseSnapshot, isActive: true, isBaseUnit: compare(line.conversionToBaseSnapshot, new JsonNumber('1')) === 0 }] }))
}
export function matchesSaved(lines: CartLine[], sale: SaleState): boolean {
  if (cartError(lines) || lines.length !== sale.lines.length) return false
  return lines.every(line => {
    const saved = sale.lines.find(row => row.businessProductId === line.productId &&
      row.productUnitIdSnapshot === line.unitId && row.priceKind === line.priceKind)
    const amounts = lineAmounts(line)
    return saved && amounts && compare(saved.quantity, amounts.quantity) === 0 &&
      saved.presentationPriceVersion === line.presentationPrice?.version &&
      compare(saved.unitPriceSnapshot, line.presentationPrice?.amount ?? line.basePrice) === 0 && compare(saved.baseQuantity, amounts.base) === 0 &&
      compare(saved.lineTotal, amounts.total) === 0
  })
}
