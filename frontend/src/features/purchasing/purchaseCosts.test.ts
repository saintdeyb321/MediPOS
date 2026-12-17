import { expect, it } from 'vitest'
import { JsonNumber } from '../../shared/api/exactJson'
import { decimalLabel } from '../../shared/api/decimal'
import { compareCosts } from './purchaseCosts'

const n = (value: string) => new JsonNumber(value)
const box = (cost: string, units: string) => ({ unitCost: n(cost), conversionToBase: n(units) })

it('compares different presentations on base units and prices up to the next cent', () => {
  const result = compareCosts(box('100', '50'), box('201', '100'), n('3.01'), true)
  expect(result.direction).toBe(1)
  expect(decimalLabel(result.variation!)).toBe('0.5')
  expect(decimalLabel(result.suggested!)).toBe('3.03')
  expect(decimalLabel(result.margin!)).toBe('33.22')
  expect(decimalLabel(result.markup!)).toBe('49.75')
  expect(compareCosts(box('100', '50'), box('199', '100'), n('3.01'), true).direction).toBe(-1)
  expect(compareCosts(box('100', '50'), box('200', '100'), n('3.01'), true).direction).toBe(0)
})

it('keeps zero, unknown tax basis and negative margin explicit', () => {
  expect(compareCosts(box('0', '1'), box('1', '1'), n('2'), true).variation).toBeNull()
  expect(compareCosts(undefined, box('1', '1'), n('2'), true).suggested).toBeNull()
  expect(compareCosts(box('1', '1'), box('1', '1'), n('2'), false).margin).toBeNull()
  const negative = compareCosts(box('2', '1'), box('2', '1'), n('1'), true)
  expect(decimalLabel(negative.margin!)).toBe('-100')
  expect(negative.suggested).toBeNull()
})
