import { JsonNumber } from './exactJson'

// Exact coefficients only. Number is used for bounded scales, never monetary values.
function parts(value: JsonNumber) {
  const [mantissa, exponentText = '0'] = value.literal.toLowerCase().split('e')
  const exponent = Number(exponentText)
  if (!Number.isSafeInteger(exponent) || Math.abs(exponent) > 28) throw new RangeError('Unsupported decimal scale')
  const [whole, fraction = ''] = mantissa!.split('.')
  return { coefficient: BigInt(whole! + fraction), scale: fraction.length - exponent }
}
function value(coefficient: bigint, scale: number): JsonNumber {
  const sign = coefficient < 0n ? '-' : ''
  const digits = (coefficient < 0n ? -coefficient : coefficient).toString()
  if (scale <= 0) return new JsonNumber(sign + digits + '0'.repeat(-scale))
  const padded = digits.padStart(scale + 1, '0')
  return new JsonNumber(sign + padded.slice(0, -scale) + '.' + padded.slice(-scale))
}
export function decimalLabel(input: JsonNumber, minimumFractionDigits = 0): string {
  const { coefficient, scale } = parts(input)
  const literal = value(coefficient, scale).literal
  const [whole, fraction = ''] = literal.split('.')
  const padded = fraction.replace(/0+$/, '').padEnd(minimumFractionDigits, '0')
  return whole + (padded ? '.' + padded : '')
}
export function compare(a: JsonNumber, b: JsonNumber): number {
  const left = parts(a); const right = parts(b); const scale = Math.max(left.scale, right.scale)
  const delta = left.coefficient * 10n ** BigInt(scale - left.scale) - right.coefficient * 10n ** BigInt(scale - right.scale)
  return delta < 0n ? -1 : delta > 0n ? 1 : 0
}
export function add(a: JsonNumber, b: JsonNumber): JsonNumber {
  const left = parts(a); const right = parts(b); const scale = Math.max(left.scale, right.scale)
  return value(left.coefficient * 10n ** BigInt(scale - left.scale) + right.coefficient * 10n ** BigInt(scale - right.scale), scale)
}
export function multiply(a: JsonNumber, b: JsonNumber): JsonNumber {
  const left = parts(a); const right = parts(b)
  return value(left.coefficient * right.coefficient, left.scale + right.scale)
}
export function divide(a: JsonNumber, b: JsonNumber, scale: number, rounding: 'nearest' | 'ceil' = 'nearest'): JsonNumber {
  const left = parts(a); const right = parts(b)
  if (right.coefficient <= 0n || !Number.isInteger(scale) || scale < 0 || scale > 12) throw new RangeError('Invalid decimal divisor or scale')
  const shift = right.scale + scale - left.scale
  const numerator = left.coefficient * 10n ** BigInt(Math.max(0, shift))
  const denominator = right.coefficient * 10n ** BigInt(Math.max(0, -shift))
  const quotient = numerator / denominator; const remainder = numerator % denominator
  if (rounding === 'ceil') return value(quotient + (remainder > 0n ? 1n : 0n), scale)
  const magnitude = remainder < 0n ? -remainder : remainder
  const adjust = magnitude * 2n > denominator || magnitude * 2n === denominator && quotient % 2n !== 0n
  return value(quotient + (adjust ? remainder < 0n ? -1n : 1n : 0n), scale)
}
export function roundEven4(input: JsonNumber): JsonNumber {
  return roundEven(input, 4)
}
export function roundEven2(input: JsonNumber): JsonNumber {
  return roundEven(input, 2)
}
function roundEven(input: JsonNumber, places: number): JsonNumber {
  const { coefficient, scale } = parts(input)
  if (scale <= places) return value(coefficient, scale)
  const sign = coefficient < 0n ? -1n : 1n
  const magnitude = coefficient * sign; const divisor = 10n ** BigInt(scale - places)
  const quotient = magnitude / divisor; const remainder = magnitude % divisor
  const increment = remainder * 2n > divisor || remainder * 2n === divisor && quotient % 2n !== 0n
  return value(sign * (quotient + (increment ? 1n : 0n)), places)
}
export const zero = new JsonNumber('0')
export const maximumMoney = new JsonNumber('99999999999999.9999')
export const maximumCashCount = new JsonNumber('999999999999999999999999.99')
export const maximumQuantity = new JsonNumber('9999999999999999.999999999999')
export function fits(input: JsonNumber, maximum: JsonNumber, scale: number, allowZero = false): boolean {
  const parsed = parts(input)
  return compare(input, zero) >= (allowZero ? 0 : 1) && compare(input, maximum) <= 0 &&
    (parsed.scale <= scale || parsed.coefficient % 10n ** BigInt(parsed.scale - scale) === 0n)
}
// Legacy sale snapshots store the base price. Round the extended line once, as ExactMoney does on the server.
export function basePriceLine(quantity: JsonNumber, conversion: JsonNumber, basePrice: JsonNumber) {
  return pricedLine(quantity, conversion, basePrice, false)
}

export function pricedLine(quantity: JsonNumber, conversion: JsonNumber, price: JsonNumber, perPresentation: boolean) {
  const base = multiply(quantity, conversion)
  const total = roundEven4(multiply(perPresentation ? quantity : base, price))
  if (!fits(base, maximumQuantity, 12) || !fits(total, maximumMoney, 4, true)) return null
  return { quantity, base, total, unitPrice: perPresentation ? price : multiply(conversion, price) }
}

export function isCommercialMoney(input: JsonNumber) {
  return fits(input, maximumMoney, 2, true)
}
export function commercialMoneyInput(text: string, allowZero = false, maximum = maximumMoney) {
  if (!/^(?:0|[1-9]\d*)(?:[.,]\d{1,2})?$/.test(text.trim())) return null
  return decimalInput(text, maximum, 2, allowZero)
}
export function commercialLine(quantity: JsonNumber, conversion: JsonNumber, price: JsonNumber, perPresentation: boolean) {
  if (!isCommercialMoney(price)) return null
  const base = multiply(quantity, conversion)
  const total = roundEven2(multiply(perPresentation ? quantity : base, price))
  if (!fits(base, maximumQuantity, 12) || !isCommercialMoney(total)) return null
  return { quantity, base, total, unitPrice: perPresentation ? price : roundEven2(multiply(conversion, price)) }
}

export function decimalInput(text: string, maximum: JsonNumber, scale: number, allowZero = false): JsonNumber | null {
  if (!/^(?:0|[1-9]\d*)(?:[.,]\d+)?$/.test(text.trim()) || text.length > 60) return null
  const parsed = new JsonNumber(text.trim().replace(',', '.'))
  return fits(parsed, maximum, scale, allowZero) ? parsed : null
}

// Unbounded PostgreSQL numeric inputs still have to fit the backend's System.Decimal exactly.
export function isSystemDecimal(input: JsonNumber): boolean {
  const literal = decimalLabel(input).replace(/^-/, '')
  const [whole, fraction = ''] = literal.split('.')
  return fraction.length <= 28 && BigInt(whole! + fraction) <= 79228162514264337593543950335n
}
export function systemDecimalInput(text: string, allowZero = false, signed = false): JsonNumber | null {
  const literal = text.trim().replace(',', '.')
  if (literal.length > 90 || !/^-?(?:0|[1-9]\d*)(?:\.\d+)?$/.test(literal) || !signed && literal.startsWith('-')) return null
  const result = new JsonNumber(literal)
  return isSystemDecimal(result) && (allowZero || compare(result, zero) !== 0) ? result : null
}
