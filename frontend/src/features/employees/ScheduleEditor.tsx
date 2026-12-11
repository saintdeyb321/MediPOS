import { useId } from 'react'
import { Button } from '../../shared/ui/Button'
import { TimePicker } from '../../shared/ui/TemporalFields'
import { TextField } from '../../shared/ui/TextField'
import { dayLabels, days, newShift, readSchedule } from './schedule'
import type { Shift } from './schedule'
import './employee-onboarding.css'

const workDays = days.slice(1, 6)
const week = [...days.slice(1), days[0]]
export function ScheduleEditor({ shifts, onChange, showErrors, maximumWindows, allowEmpty = false }: {
  shifts: Shift[]; onChange: (value: Shift[]) => void; showErrors: boolean; maximumWindows?: number; allowEmpty?: boolean
}) {
  const id = useId()
  const { rows: shiftsRead, error: scheduleError } = readSchedule(shifts, maximumWindows)
  const errorText = (message?: string) => showErrors ? message : undefined
  function setShift(shiftId: number, values: Partial<Omit<Shift, 'id'>>) {
    onChange(shifts.map(shift => shift.id === shiftId ? { ...shift, ...values } : shift))
  }
  return (
      <fieldset className="employee-onboarding-section task-fieldset">
        <legend className="form-section-heading">Horario de trabajo · Lima</legend>
        {!shifts.length && <p>Sin horario, el trabajador no puede operar.</p>}
        <div className="employee-onboarding-shifts">
          {shifts.map((shift, index) => {
            const shiftRead = shiftsRead[index]!
            const dayErrorId = `${id}-days-${shift.id}`
            return <div className="employee-onboarding-shift" key={shift.id}>
              {(allowEmpty || shifts.length > 1) && <div className="employee-shift-heading">
                <strong>Horario {index + 1}</strong>
                <Button variant="quiet" aria-label={`Quitar horario ${index + 1}`}
                  onClick={() => onChange(shifts.filter(row => row.id !== shift.id))}>Quitar</Button>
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
                <TimePicker label="Hora de inicio" required value={shift.from} error={errorText(shiftRead.startError)}
                  onChange={event => setShift(shift.id, { from: event.target.value })} />
                <TimePicker label="Hora de fin" required value={shift.to} error={errorText(shiftRead.endError)}
                  onChange={event => setShift(shift.id, { to: event.target.value })} />
              </div>
              {shiftRead.duration && <p className="employee-shift-note" role="status">{shiftRead.duration}{shiftRead.endsNextDay && <> · <span>El turno termina al día siguiente.</span></>}</p>}
              <details className="employee-shift-note">
                <summary>Segundos y precisión</summary>
                <div className="employee-shift-time">
                  <TextField label="Inicio con segundos" placeholder="08:00:00" value={shift.from}
                    onChange={event => setShift(shift.id, { from: event.target.value })} />
                  <TextField label="Fin con segundos" placeholder="18:00:00" value={shift.to}
                    onChange={event => setShift(shift.id, { to: event.target.value })} />
                </div>
              </details>
            </div>
          })}
        </div>
        {errorText(scheduleError) && <p tabIndex={-1} data-schedule-error className="field-error" role="alert">{scheduleError}</p>}
        <Button className="employee-add-shift" variant="quiet" onClick={() => {
          const shiftId = Math.max(-1, ...shifts.map(shift => shift.id)) + 1
          onChange([...shifts, newShift(shiftId)])
        }}>{shifts.length ? 'Añadir otro horario' : 'Añadir horario'}</Button>
      </fieldset>
  )
}
