import { useLayoutEffect, useRef, useState } from 'react'
import type { Branch } from '../access'
import { Button } from '../../shared/ui/Button'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { FormFooter } from '../../shared/ui/FormLayout'
import type { Employee, WorkerProfile } from './api'
import { canDeactivate, sameId } from './api'
import { groupWindows, readSchedule } from './schedule'
import { ScheduleEditor } from './ScheduleEditor'
import type { WorkWindow } from './schedule'
import type { EmployeeWrite } from './useEmployeeWrite'

export function EmployeeProfileForm({ employee, write, reactivate, onSaved }: { employee: Employee; write: EmployeeWrite; reactivate: boolean; onSaved: () => void }) {
  const [givenNames, setGivenNames] = useState(employee.givenNames ?? '')
  const [familyNames, setFamilyNames] = useState(employee.familyNames ?? '')
  const [role, setRole] = useState<WorkerProfile['role']>(employee.role === 'pharmacist' ? 'pharmacist' : 'cashier')
  const profile: WorkerProfile = { givenNames: givenNames.trim(), familyNames: familyNames.trim(), role, reactivate }
  const changed = reactivate || profile.givenNames !== employee.givenNames || profile.familyNames !== employee.familyNames || role !== employee.role
  const canSave = changed && profile.givenNames && profile.familyNames && !write.locked
  return <form onSubmit={event => { event.preventDefault(); if (canSave) void write.profile(employee, profile).then(saved => { if (saved) onSaved() }) }}>
    <fieldset disabled={write.locked}>
      <legend>Perfil en esta botica</legend>
      <TextField label="Nombres" required maxLength={100} value={givenNames} onChange={event => setGivenNames(event.target.value)} />
      <TextField label="Apellidos" required maxLength={100} value={familyNames} onChange={event => setFamilyNames(event.target.value)} />
      <SelectField label="Rol" value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
        <option value="cashier">Cajero</option><option value="pharmacist">Químico Farmacéutico</option>
      </SelectField>
      {reactivate && <p>Se restablecerá el acceso con las sucursales y horarios guardados.</p>}
      <FormFooter><Button type="submit" disabled={!canSave} pending={write.busy}>{reactivate ? 'Confirmar reactivación' : 'Guardar perfil'}</Button></FormFooter>
    </fieldset>
  </form>
}

export function EmployeeBranchesForm({ employee, branches, complete, write, onSaved }: { employee: Employee; branches: readonly Branch[]; complete: boolean; write: EmployeeWrite; onSaved?: () => void }) {
  const [ids, setIds] = useState([...employee.branchIds])
  const unresolved = employee.branchIds.some(id => !branches.some(branch => sameId(branch.id, id)))
  const changed = ids.length !== employee.branchIds.length || ids.some(id => !employee.branchIds.some(previous => sameId(id, previous)))
  return <form aria-label="Asignar sucursales" onSubmit={event => { event.preventDefault(); if (complete && !unresolved && changed && !write.locked) void write.branches(employee, ids, branches.map(row => row.id)).then(saved => { if (saved) onSaved?.() }) }}>
    <h3>Sucursales asignadas</h3><p>Selecciona las sedes en las que puede operar.</p>
    {(!complete || unresolved) && <p role="alert">No se pudo cargar la lista completa de sucursales. Reintenta antes de guardar.</p>}
    <fieldset disabled={write.locked || !employee.isActive || !complete || unresolved}><legend>Sucursales consultables de esta botica</legend>
      {!branches.length && <p>No hay sucursales consultables.</p>}
      {branches.map(branch => <label key={branch.id}><input type="checkbox" checked={ids.some(id => sameId(id, branch.id))} onChange={event => { setIds(current => event.target.checked ? [...current, branch.id] : current.filter(id => !sameId(id, branch.id))) }} /> {branch.name}</label>)}
      <p>{employee.displayName} · {ids.length} {ids.length === 1 ? 'sucursal seleccionada' : 'sucursales seleccionadas'}.{!ids.length && employee.role !== 'owner' ? ' Sin asignación, el trabajador perderá el acceso a estas sucursales.' : ''}</p>
      <FormFooter><Button type="submit" disabled={!changed} pending={write.busy}>Guardar sucursales</Button></FormFooter>
    </fieldset>
  </form>
}
export function EmployeeScheduleForm({ employee, write, onSaved }: { employee: Employee; write: EmployeeWrite; onSaved?: () => void }) {
  const [shifts, setShifts] = useState(() => groupWindows(employee.schedule))
  const [attempt, setAttempt] = useState(0)
  const form = useRef<HTMLFormElement>(null)
  const schedule = readSchedule(shifts)
  const key = (rows: readonly WorkWindow[]) => rows.map(row => `${row.dayOfWeek}/${row.startTime}/${row.endTime}`).sort().join('|')
  const disabled = write.locked || !employee.isActive
  useLayoutEffect(() => {
    if (attempt) form.current?.querySelector<HTMLElement>('[aria-invalid="true"], [data-schedule-error]')?.focus()
  }, [attempt])
  return <form ref={form} className="employee-onboarding" aria-label="Configurar horario" noValidate onSubmit={event => {
    event.preventDefault()
    if (disabled) return
    if (!schedule.valid) { setAttempt(current => current + 1); return }
    if (key(schedule.windows) === key(employee.schedule)) { onSaved?.(); return }
    void write.schedule(employee, schedule.windows).then(saved => { if (saved) onSaved?.() })
  }}>
    <fieldset className="employee-onboarding-fields" disabled={disabled}>
      <ScheduleEditor shifts={shifts} onChange={setShifts} showErrors={attempt > 0} allowEmpty />
      <FormFooter><Button type="submit" pending={write.busy}>Guardar horario</Button></FormFooter>
    </fieldset>
  </form>
}
export function EmployeeDeactivation({ employee, write, onSaved }: { employee: Employee; write: EmployeeWrite; onSaved?: () => void }) {
  if (!employee.isActive) return <p>Esta membresía está inactiva y conserva su historial.</p>
  return <form aria-label="Desactivar empleado" onSubmit={event => { event.preventDefault(); if (!write.locked && canDeactivate(employee)) void write.deactivate(employee).then(saved => { if (saved) onSaved?.() }) }}><h3>Desactivación segura de trabajador</h3>
    <p>Empleado: {employee.displayName}. El empleado perderá el acceso operativo. Su historial quedará disponible.</p>
    <FormFooter><Button type="submit" variant="danger" disabled={write.locked || !canDeactivate(employee)} pending={write.busy}>Desactivar empleado una vez</Button></FormFooter>
  </form>
}
