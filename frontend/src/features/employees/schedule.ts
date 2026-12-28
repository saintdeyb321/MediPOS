import { ApiError } from '../../shared/api/http'
import { oneOf, text } from '../../shared/api/contracts'

// TenantHttp: JsonStringEnumConverter(SnakeCaseLower, allowIntegerValues: false).
export const days = ['sunday', 'monday', 'tuesday', 'wednesday', 'thursday', 'friday', 'saturday'] as const
export type Weekday = typeof days[number]
export const weekday = oneOf(...days)
export const dayLabels: Record<Weekday, string> = { sunday: 'Domingo', monday: 'Lunes', tuesday: 'Martes', wednesday: 'Miércoles', thursday: 'Jueves', friday: 'Viernes', saturday: 'Sábado' }
export interface WorkWindow { dayOfWeek: Weekday; startTime: string; endTime: string; endsNextDay?: boolean; branchId?: string }

// PostgreSQL time and WorkSchedule permit microseconds. A seventh zero emitted by TimeOnly is lossless.
export function timeInput(value: string): string | null {
  const match = /^([01]?\d|2[0-3]):([0-5]\d)(?::([0-5]\d)(?:\.(\d{1,7}))?)?$/.exec(value.trim())
  if (!match || match[4]?.length === 7 && !match[4].endsWith('0')) return null
  const fraction = (match[4] ?? '').replace(/0+$/, '')
  return `${match[1]!.padStart(2, '0')}:${match[2]}:${match[3] ?? '00'}${fraction ? '.' + fraction : ''}`
}
export function wireTime(value: unknown): string {
  const input = text(value)
  if (!/^\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?$/.test(input)) throw new ApiError(0, 'client.unexpected_response')
  return timeInput(input) ?? (() => { throw new ApiError(0, 'client.unexpected_response') })()
}
function timeKey(value: string) { const [seconds, fraction = ''] = value.split('.'); return seconds! + '.' + fraction.padEnd(6, '0') }
export function validSchedule(windows: readonly WorkWindow[]): boolean {
  const keys = new Set<string>()
  for (const window of windows) {
    if (!days.includes(window.dayOfWeek)) return false
    const start = timeInput(window.startTime); const end = timeInput(window.endTime)
    if (!start || !end) return false
    if (window.endsNextDay ? timeKey(start) <= timeKey(end) : timeKey(start) >= timeKey(end)) return false
    const key = window.dayOfWeek + '/' + timeKey(start) + '/' + timeKey(end)
    if (keys.has(key)) return false
    keys.add(key)
  }
  return true // Empty is representable; it does not grant permanent operational access.
}
export const windowLabel = (window: WorkWindow) => `${dayLabels[window.dayOfWeek]} ${window.startTime}–${window.endTime}${window.endsNextDay ? ' del día siguiente' : ''}`

export type Shift = { id: number; days: Weekday[]; from: string; to: string }

export function newShift(id = 0): Shift {
  return { id, days: [], from: '08:00', to: '20:00' }
}

export function groupWindows(windows: readonly WorkWindow[]): Shift[] {
  const byTime = new Map<string, Shift>()
  for (const window of windows) {
    const key = window.startTime + '/' + window.endTime
    const existing = byTime.get(key)
    if (existing) existing.days.push(window.dayOfWeek)
    else byTime.set(key, { id: byTime.size, days: [window.dayOfWeek], from: window.startTime, to: window.endTime })
  }
  return [...byTime.values()]
}

function shiftDuration(start: string, end: string, overnight: boolean) {
  const seconds = (time: string) => Number(time.slice(0, 2)) * 3600 + Number(time.slice(3, 5)) * 60 + Number(time.slice(6))
  const minutes = Math.floor((seconds(end) - seconds(start) + (overnight ? 86_400 : 0)) / 60)
  if (!minutes) return 'menos de 1 min'
  const hours = Math.floor(minutes / 60)
  const remainder = minutes % 60
  return [hours ? hours + ' h' : '', remainder ? remainder + ' min' : ''].filter(Boolean).join(' ')
}

function readShift(shift: Shift) {
  const startTime = timeInput(shift.from)
  const endTime = timeInput(shift.to)
  const endsNextDay = Boolean(startTime && endTime && endTime < startTime)
  const validTimes = startTime && endTime && startTime !== endTime
  const windows: WorkWindow[] = validTimes
    ? shift.days.map(dayOfWeek => ({ dayOfWeek, startTime, endTime, endsNextDay }))
    : []
  return {
    windows, endsNextDay,
    duration: validTimes ? shiftDuration(startTime, endTime, endsNextDay) : '',
    daysError: shift.days.length ? undefined : 'Selecciona al menos un día.',
    startError: startTime ? undefined : 'Selecciona la hora de inicio.',
    endError: !endTime ? 'Selecciona la hora de fin.'
      : endTime === startTime ? 'La hora de fin debe ser distinta del inicio.' : undefined,
  }
}

export function readSchedule(shifts: readonly Shift[], maximumWindows?: number) {
  const rows = shifts.map(readShift)
  const windows = rows.flatMap(row => row.windows)
  const error = maximumWindows !== undefined && windows.length > maximumWindows
    ? 'El horario admite hasta ' + maximumWindows + ' ventanas.'
    : !validSchedule(windows) || overlaps(windows) ? 'Hay horarios que se superponen.' : undefined
  return { rows, windows, error, valid: !error && !rows.some(row => row.daysError || row.startError || row.endError) }
}

export function overlaps(windows: readonly WorkWindow[]) {
  const dayLength = 86_400_000_000
  const instant = (value: string) => {
    const [hour, minute, second] = timeKey(value).split(':')
    return (+hour! * 3600 + +minute! * 60) * 1_000_000 + Number(second!.replace('.', ''))
  }
  const intervals = windows.flatMap(window => {
    const day = days.indexOf(window.dayOfWeek)
    const start = instant(window.startTime)
    const end = instant(window.endTime)
    const origin = day * dayLength
    return window.endsNextDay
      ? [[origin + start, origin + dayLength], [((day + 1) % 7) * dayLength, ((day + 1) % 7) * dayLength + end]]
      : [[origin + start, origin + end]]
  }).filter(([start, end]) => start! < end!).sort((a, b) => a[0]! - b[0]!)
  return intervals.some(([start], index) => index > 0 && start! < intervals[index - 1]![1]!)
}

export const windowKey = (windows: readonly WorkWindow[]) => windows.map(row =>
  [row.branchId?.toLowerCase(), row.dayOfWeek, timeInput(row.startTime), timeInput(row.endTime), Boolean(row.endsNextDay)].join('/')).sort().join('|')

export type BranchSchedule = { id: number; branchId: string; shifts: Shift[] }

export function branchScheduleDraft(branchIds: readonly string[], windows: readonly WorkWindow[], requireShifts: boolean): BranchSchedule[] {
  const legacy = windows.filter(window => !window.branchId)
  const draft = branchIds.map((branchId, id) => {
    const current = windows.filter(window => window.branchId === branchId || !window.branchId && branchIds.length === 1)
    return { id, branchId, shifts: current.length || !requireShifts ? groupWindows(current) : [newShift()] }
  })
  if (legacy.length && branchIds.length !== 1)
    draft.push({ id: draft.length, branchId: '', shifts: groupWindows(legacy) })
  if (!draft.length && requireShifts) draft.push({ id: 0, branchId: '', shifts: [newShift()] })
  return draft
}

export function readBranchSchedules(draft: readonly BranchSchedule[], available: readonly string[], requireShifts: boolean) {
  const branchIds = draft.map(row => row.branchId)
  const schedules = draft.map(row => readSchedule(row.shifts))
  const windows = schedules.flatMap((schedule, index) => schedule.windows.map(window => ({ ...window, branchId: branchIds[index]! })))
  const conflict = overlaps(windows)
  const error = conflict ? 'Hay horarios que se superponen, incluso entre sucursales.'
    : windows.length > 50 ? 'El conjunto admite hasta 50 ventanas.' : undefined
  const valid = !error && branchIds.length <= 5 && new Set(branchIds).size === branchIds.length &&
    branchIds.every(id => available.includes(id)) && schedules.every(schedule => schedule.valid) &&
    (!requireShifts || schedules.length > 0 && schedules.every(schedule => schedule.windows.length > 0))
  return { branchIds, windows, error, valid }
}
