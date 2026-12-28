import { commercialMoneyInput, compare, decimalInput, decimalLabel, isCommercialMoney, maximumQuantity, multiply, roundEven2 } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'
import { priceFor } from '../../shared/api/presentationPricing'
import type { MedicineInput, PricesInput, ProductUnit, UnitInput } from './api'

export interface PriceFields { retail: string; wholesale: string }
export function prices(fields: PriceFields): PricesInput | null {
  const retailPrice = commercialMoneyInput(fields.retail, true)
  const wholesalePrice = fields.wholesale.trim() ? commercialMoneyInput(fields.wholesale, true) : null
  return retailPrice && (!fields.wholesale.trim() || wholesalePrice) ? { retailPrice, wholesalePrice } : null
}
export interface MedicineFields { components: { ingredient: string; strengthNormalized: string }[]; dosageForm: string; route: string; sanitaryRegistration: string }
export const emptyMedicine = (): MedicineFields => ({ components: [{ ingredient: '', strengthNormalized: '' }], dosageForm: '', route: '', sanitaryRegistration: '' })
export function medicineInput(fields: MedicineFields): MedicineInput | null {
  if (!fields.components.length || !required(fields.dosageForm, 128) || fields.route.trim().length > 128 || fields.sanitaryRegistration.trim().length > 128 ||
    fields.components.some(item => !required(item.ingredient, 200) || !required(item.strengthNormalized, 128))) return null
  return { components: fields.components.map(item => ({ ingredient: item.ingredient.trim(), strengthNormalized: item.strengthNormalized.trim() })),
    dosageForm: fields.dosageForm.trim(), route: fields.route.trim() || null, sanitaryRegistration: fields.sanitaryRegistration.trim() || null }
}
export const required = (value: string, length: number) => value.trim().length > 0 && value.trim().length <= length
export const medicinePackages = ['Blíster', 'Caja']

export function displayUnitPrice(kind: 'retail' | 'wholesale', unit: ProductUnit, legacy: JsonNumber | null) {
  const price = priceFor(kind, unit.presentationPrice, unit.conversionToBase, legacy)
  if (!price) return 'No disponible'
  if (!isCommercialMoney(price.amount)) return 'Precio por revisar'
  return 'S/ ' + decimalLabel(price.review ? price.amount : roundEven2(multiply(price.amount, unit.conversionToBase)), 2)
}

export interface UnitFields { id?: string; name: string; conversion: string; base: boolean; active: boolean }
export function unitInputs(fields: UnitFields[]): UnitInput[] | null {
  if (fields.filter(row => row.base).length !== 1 || new Set(fields.map(row => row.name.trim())).size !== fields.length) return null
  const result: UnitInput[] = []
  for (const row of fields) {
    const conversion = decimalInput(row.conversion, maximumQuantity, 12)
    if (!required(row.name, 128) || !row.id && !/\p{L}/u.test(row.name) ||
      !conversion || row.base && compare(conversion, new JsonNumber('1')) !== 0) return null
    result.push({ name: row.name.trim(), conversionToBase: conversion, isBaseUnit: row.base, isActive: row.active })
  }
  return result
}
