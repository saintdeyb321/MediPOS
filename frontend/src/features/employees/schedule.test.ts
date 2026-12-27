import { expect, it } from 'vitest'
import { readSchedule, timeInput, validSchedule, weekday, wireTime } from './schedule'
import type { Weekday } from './schedule'

it('uses named weekdays and exact microseconds with no time-zone/Date conversions', () => {
  expect(weekday('sunday')).toBe('sunday'); expect(weekday('wednesday')).toBe('wednesday')
  for (const invalid of [0, 'Monday', '1', 'lunes']) expect(() => weekday(invalid)).toThrow()
  expect(timeInput('09:00')).toBe('09:00:00')
  expect(wireTime('09:00:00.0000010')).toBe('09:00:00.000001')
  expect(wireTime('23:59:59.999999')).toBe('23:59:59.999999')
  expect(timeInput('09:00:00.0000001')).toBeNull()
  expect(timeInput('24:00')).toBeNull(); expect(timeInput('09:60')).toBeNull()
  expect(() => wireTime('09:00')).toThrow()
})
it('rejects duplicates, equal bounds and implicit midnight crossings', () => {
  for (const [startTime, endTime] of [['18:00', '09:00'], ['09:00', '09:00'], ['23:00', '01:00'], ['09:00:00.000001', '09:00:00.000000']]) expect(validSchedule([{ dayOfWeek: 'monday', startTime: startTime!, endTime: endTime! }])).toBe(false)
  expect(validSchedule([{ dayOfWeek: 'monday', startTime: '09:00', endTime: '18:00' }, { dayOfWeek: 'monday', startTime: '09:00:00.0000000', endTime: '18:00:00' }])).toBe(false)
})
it('reads historical schedules including overlapping windows', () => {
  expect(validSchedule([])).toBe(true)
  expect(validSchedule([{ dayOfWeek: 'monday', startTime: '09:00', endTime: '12:00' }, { dayOfWeek: 'monday', startTime: '11:00', endTime: '18:00' }, { dayOfWeek: 'tuesday', startTime: '09:00:00.000001', endTime: '09:00:00.000002' }])).toBe(true)
})

it.each([
  ['monday', '08:00', '14:00', 'monday', '12:00', '20:00', false],
  ['monday', '08:00', '14:00', 'monday', '14:00', '20:00', true],
  ['monday', '22:00', '06:00', 'tuesday', '04:00', '08:00', false],
  ['sunday', '22:00', '06:00', 'monday', '04:00', '08:00', false],
  ['saturday', '22:00', '06:00', 'sunday', '06:00', '08:00', true],
  ['monday', '08:00', '08:00', 'tuesday', '04:00', '08:00', false],
] as const)('validates weekly windows %s %s–%s with %s %s–%s', (first: Weekday, from, to, second: Weekday, from2, to2, valid) => {
  expect(readSchedule([{ id: 0, days: [first], from, to }, { id: 1, days: [second], from: from2, to: to2 }]).valid).toBe(valid)
})

it('requires explicit overnight intent and refuses windows of 24 hours or more', () => {
  const night = { dayOfWeek: 'sunday' as const, startTime: '22:00', endTime: '02:00', endsNextDay: true }
  expect(validSchedule([night])).toBe(true)
  expect(validSchedule([{ ...night, endTime: '22:00' }])).toBe(false)
  expect(validSchedule([{ ...night, endTime: '23:00' }])).toBe(false)
})
