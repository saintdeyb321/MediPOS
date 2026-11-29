import { ApiError } from './http'
import { decimal, nullable, object, oneOf, uint } from './contracts'
import type { JsonNumber } from './exactJson'

export type WholesalePriceMode = 'legacy' | 'override' | 'unavailable'
export interface PresentationPrices { retail: JsonNumber | null; wholesaleMode: WholesalePriceMode; wholesale: JsonNumber | null }
export interface PresentationPrice extends PresentationPrices { version: number }
export interface PriceReview { version: number; amount: JsonNumber; conversion: JsonNumber }

export function optionalPresentationPrice(value: unknown): PresentationPrice | undefined {
  if (value == null) return undefined
  const price = object<PresentationPrice>({ version: uint, retail: nullable(decimal),
    wholesaleMode: oneOf('legacy', 'override', 'unavailable'), wholesale: nullable(decimal) })(value)
  if (!price.version || (price.wholesaleMode === 'override') !== (price.wholesale !== null))
    throw new ApiError(0, 'client.unexpected_response')
  return price
}

export function reviewedPrice(kind: 'retail' | 'wholesale', price: PresentationPrice | undefined, conversion: JsonNumber): PriceReview | undefined {
  const amount = kind === 'retail' ? price?.retail : price?.wholesale
  return price && amount !== null && amount !== undefined ? { amount, version: price.version, conversion } : undefined
}

export function priceFor(kind: 'retail' | 'wholesale', price: PresentationPrice | undefined,
  conversion: JsonNumber, legacy: JsonNumber | null) {
  if (kind === 'wholesale' && price?.wholesaleMode === 'unavailable') return null
  const review = reviewedPrice(kind, price, conversion)
  return review ? { amount: review.amount, review } : legacy ? { amount: legacy, review: undefined } : null
}
