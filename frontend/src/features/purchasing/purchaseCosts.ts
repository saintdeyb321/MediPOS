import { add, compare, divide, isCommercialMoney, multiply, zero } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'

type Cost = { unitCost: JsonNumber; conversionToBase: JsonNumber }
const hundred = new JsonNumber('100')
const minusOne = new JsonNumber('-1')
const difference = (left: JsonNumber, right: JsonNumber) => add(left, multiply(right, minusOne))

export function compareCosts(previous: Cost | undefined, current: Cost, retail: JsonNumber, sameTaxBasis: boolean) {
  const currentBase = divide(current.unitCost, current.conversionToBase, 8)
  const previousBase = previous && divide(previous.unitCost, previous.conversionToBase, 8)
  const priorNumerator = previous && multiply(previous.unitCost, current.conversionToBase)
  const newNumerator = previous && multiply(current.unitCost, previous.conversionToBase)
  const direction = priorNumerator && newNumerator ? compare(newNumerator, priorNumerator) : null
  const variation = priorNumerator && newNumerator && compare(priorNumerator, zero) > 0
    ? divide(multiply(difference(newNumerator, priorNumerator), hundred), priorNumerator, 2) : null
  const retailNumerator = multiply(retail, current.conversionToBase)
  const surplus = difference(retailNumerator, current.unitCost)
  const margin = sameTaxBasis && compare(retail, zero) > 0 ? divide(multiply(surplus, hundred), retailNumerator, 2) : null
  const markup = sameTaxBasis && compare(current.unitCost, zero) > 0 ? divide(multiply(surplus, hundred), current.unitCost, 2) : null
  const compatible = sameTaxBasis && previous && priorNumerator && newNumerator && compare(priorNumerator, zero) > 0 &&
    compare(current.unitCost, zero) > 0 && compare(multiply(retail, previous.conversionToBase), previous.unitCost) >= 0
  const estimate = compatible ? divide(multiply(retail, newNumerator), priorNumerator, 2, 'ceil') : null
  return { currentBase, previousBase, direction, variation, margin, markup, suggested: estimate && isCommercialMoney(estimate) ? estimate : null }
}
