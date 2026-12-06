import { useLayoutEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import type { Branch } from '../access'
import { roleLabels } from '../access'
import { Button } from '../../shared/ui/Button'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { dayLabels, days, timeInput, validSchedule } from './schedule'
import type { Weekday, WorkWindow } from './schedule'
import type { DesignationInput } from './gmail.api'
import './employee-onboarding.css'

export type EmployeeOnboardingInput = Omit<DesignationInput, 'intentionId'>

const workDays = days.slice(1, 6)
const week = [...days.slice(1), days[0]]
type Shift = { id: number; days: Weekday[]; from: string; to: string }

function readShift(shift: Shift) {
  const startTime = timeInput(shift.from)
  const endTime = timeInput(shift.to)
  const endsNextDay = Boolean(startTime && endTime && endTime < startTime)
  const windows: WorkWindow[] = startTime && endTime && startTime !== endTime
    ? shift.days.map(dayOfWeek => ({ dayOfWeek, startTime, endTime, endsNextDay }))
    : []
  return {
    windows, endsNextDay,
    daysError: shift.days.length ? undefined : 'Selecciona al menos un día.',
    startError: startTime ? undefined : 'Escribe la hora de inicio, por ejemplo 8:00.',
    endError: !endTime ? 'Escribe la hora de fin, por ejemplo 18:00.'
      : endTime === startTime ? 'La hora de fin debe ser distinta del inicio.' : undefined,
  }
}

export function EmployeeOnboardingForm({ id, branches, branchId, disabled, onSubmit }: {
  id: string
  branches: readonly Branch[]
  branchId: string
  disabled: boolean
  onSubmit: (input: EmployeeOnboardingInput) => void
}) {
  const [name, setName] = useState('')
  const [surname, setSurname] = useState('')
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<EmployeeOnboardingInput['role']>('cashier')
  const [selected, setSelected] = useState([branchId])
  const [shifts, setShifts] = useState<Shift[]>([{ id: 0, days: [], from: '', to: '' }])
  const [attempt, setAttempt] = useState(0)
  const form = useRef<HTMLFormElement>(null)
  const nextShift = useRef(1)
  const shiftsRead = shifts.map(readShift)
  const windows = shiftsRead.flatMap(row => row.windows)
  const branchIds = branches.filter(branch => selected.includes(branch.id)).map(branch => branch.id)
  const nameError = name.trim() ? undefined : 'Escribe los nombres.'
  const surnameError = surname.trim() ? undefined : 'Escribe los apellidos.'
  const emailError = /^[^\s@]+@gmail\.com$/i.test(email.trim()) ? undefined : 'Ingresa un correo @gmail.com.'
  const branchError = !branchIds.length ? 'Selecciona al menos una sucursal.'
    : branchIds.length > 5 ? 'Selecciona hasta cinco sucursales.' : undefined
  const scheduleError = windows.length > 50 ? 'El horario admite hasta 50 ventanas.'
    : !validSchedule(windows) ? 'Hay días y horas repetidos entre los horarios.' : undefined
  const showErrors = attempt > 0
  const errorText = (message?: string) => showErrors ? message : undefined

  useLayoutEffect(() => {
    if (attempt) form.current?.querySelector<HTMLElement>('[aria-invalid="true"], [data-schedule-error]')?.focus()
  }, [attempt])

  function setShift(shiftId: number, values: Partial<Omit<Shift, 'id'>>) {
    setShifts(current => current.map(shift => shift.id === shiftId ? { ...shift, ...values } : shift))
  }

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (disabled) return
    if (nameError || surnameError || emailError || branchError || scheduleError ||
      shiftsRead.some(row => row.daysError || row.startError || row.endError)) {
      setAttempt(current => current + 1)
      return
    }
    onSubmit({ givenNames: name.trim(), familyNames: surname.trim(), email: email.trim(), role, branches: branchIds, windows })
  }

  return <form id={id} ref={form} className="employee-onboarding" noValidate onSubmit={submit}>
    <fieldset className="employee-onboarding-fields" disabled={disabled}>
      <fieldset className="employee-onboarding-section">
        <legend>Datos personales</legend>
        <div className="employee-onboarding-grid">
          <TextField label="Nombres" required maxLength={100} autoComplete="off" value={name} error={errorText(nameError)} onChange={event => setName(event.target.value)} />
          <TextField label="Apellidos" required maxLength={100} autoComplete="off" value={surname} error={errorText(surnameError)} onChange={event => setSurname(event.target.value)} />
          <TextField label="Gmail del integrante" type="email" required autoComplete="off" value={email} error={errorText(emailError)} onChange={event => setEmail(event.target.value)} placeholder="nombre@gmail.com" />
          <SelectField label="Rol" value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
            <option value="cashier">{roleLabels.cashier}</option>
            <option value="pharmacist">{roleLabels.pharmacist}</option>
          </SelectField>
        </div>
      </fieldset>
      <fieldset className="employee-onboarding-section">
        <legend>Sucursales autorizadas</legend>
        <div className="employee-onboarding-branches">
          {branches.map((branch, index) => <label key={branch.id} className="employee-branch-option">
            <input type="checkbox" checked={selected.includes(branch.id)} aria-invalid={index === 0 && Boolean(errorText(branchError)) || undefined}
              aria-describedby={errorText(branchError) ? `${id}-branches` : undefined} onChange={event => {
                const checked = event.target.checked
                setSelected(current => checked ? [...current, branch.id] : current.filter(value => value !== branch.id))
              }} />
            <span>{branch.name}{branch.id === branchId && <small aria-hidden="true">Sucursal actual</small>}</span>
          </label>)}
        </div>
        {errorText(branchError) && <p className="field-error" id={`${id}-branches`} role="alert">{branchError}</p>}
      </fieldset>
      <fieldset className="employee-onboarding-section">
        <legend>Horario de trabajo · Lima</legend>
        <div className="employee-onboarding-shifts">
          {shifts.map((shift, index) => {
            const shiftRead = shiftsRead[index]!
            const dayErrorId = `${id}-days-${shift.id}`
            return <div className="employee-onboarding-shift" key={shift.id}>
              {shifts.length > 1 && <div className="employee-shift-heading">
                <strong>Horario {index + 1}</strong>
                <Button variant="quiet" aria-label={`Quitar horario ${index + 1}`}
                  onClick={() => setShifts(current => current.filter(row => row.id !== shift.id))}>Quitar</Button>
              </div>}
              <div className="employee-shift-days" role="group" aria-labelledby={`${dayErrorId}-label`}>
                <div className="employee-shift-heading">
                  <strong id={`${dayErrorId}-label`}>Días del turno</strong>
                  <div className="employee-shift-shortcuts" role="group" aria-label="Selección rápida de días">
                    <Button variant="quiet" size="sm" onClick={() => setShift(shift.id, { days: workDays })}>Lun a vie</Button>
                    <Button variant="quiet" size="sm" onClick={() => setShift(shift.id, { days: week })}>Todos</Button>
                  </div>
                </div>
                <div className="employee-shift-week">
                  {week.map((day, dayIndex) => <label key={day}>
                    <input type="checkbox" aria-label={dayLabels[day]} checked={shift.days.includes(day)}
                      aria-invalid={dayIndex === 0 && Boolean(errorText(shiftRead.daysError)) || undefined}
                      aria-describedby={errorText(shiftRead.daysError) ? dayErrorId : undefined}
                      onChange={event => setShift(shift.id, { days: event.target.checked ? [...shift.days, day] : shift.days.filter(value => value !== day) })} />
                    <span aria-hidden="true">{dayLabels[day].slice(0, 3)}</span>
                  </label>)}
                </div>
                {errorText(shiftRead.daysError) && <p id={dayErrorId} className="field-error" role="alert">{shiftRead.daysError}</p>}
              </div>
              <div className="employee-shift-time">
                <TextField label="Hora de inicio" required placeholder="8:00" value={shift.from} error={errorText(shiftRead.startError)}
                  onChange={event => setShift(shift.id, { from: event.target.value })} />
                <TextField label="Hora de fin" required placeholder="18:00" value={shift.to} error={errorText(shiftRead.endError)}
                  onChange={event => setShift(shift.id, { to: event.target.value })} />
              </div>
              {shiftRead.endsNextDay && <p className="employee-shift-note" role="status">El turno termina al día siguiente.</p>}
            </div>
          })}
        </div>
        {errorText(scheduleError) && <p tabIndex={-1} data-schedule-error className="field-error" role="alert">{scheduleError}</p>}
        <Button className="employee-add-shift" variant="quiet" onClick={() => {
          const shiftId = nextShift.current++
          setShifts(current => [...current, { id: shiftId, days: [], from: '', to: '' }])
        }}>Añadir otro horario</Button>
      </fieldset>
    </fieldset>
  </form>
}
