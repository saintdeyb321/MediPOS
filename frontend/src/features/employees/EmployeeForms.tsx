import { useId, useLayoutEffect, useRef, useState } from 'react'
import type { Branch } from '../access'
import { Button } from '../../shared/ui/Button'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { FormFooter, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { Notice } from '../../shared/ui/Notice'
import type { Employee, WorkerProfile } from './api'
import { canDeactivate, sameId } from './api'
import { groupWindows, readSchedule } from './schedule'
import { ScheduleEditor } from './ScheduleEditor'
import type { WorkWindow } from './schedule'
import type { EmployeeWrite } from './useEmployeeWrite'
import { BranchMultiSelect } from './BranchMultiSelect'

export function EmployeeProfileForm({ employee, write, reactivate, onSaved }: { employee: Employee; write: EmployeeWrite; reactivate: boolean; onSaved: () => void }) {
  const form = useId()
  const [givenNames, setGivenNames] = useState(employee.givenNames ?? '')
  const [familyNames, setFamilyNames] = useState(employee.familyNames ?? '')
  const [role, setRole] = useState<WorkerProfile['role']>(employee.role === 'pharmacist' ? 'pharmacist' : 'cashier')
  const profile: WorkerProfile = { givenNames: givenNames.trim(), familyNames: familyNames.trim(), role, reactivate }
  const changed = reactivate || profile.givenNames !== employee.givenNames || profile.familyNames !== employee.familyNames || role !== employee.role
  const canSave = changed && profile.givenNames && profile.familyNames && !write.locked
  return <form id={form} className="task-form" onSubmit={event => { event.preventDefault(); if (canSave) void write.profile(employee, profile).then(saved => { if (saved) onSaved() }) }}>
    <fieldset className="task-fieldset" disabled={write.locked}><FormSection title="Datos del integrante" columns={2}>
      <TextField label="Nombres" required maxLength={100} value={givenNames} onChange={event => setGivenNames(event.target.value)} />
      <TextField label="Apellidos" required maxLength={100} value={familyNames} onChange={event => setFamilyNames(event.target.value)} />
      <SelectField label="Rol" value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
        <option value="cashier">Cajero</option><option value="pharmacist">Químico Farmacéutico</option>
      </SelectField>
    </FormSection></fieldset>
    {reactivate && <p>Se restablecerá el acceso con las sucursales y horarios guardados.</p>}
    <FormFooter docked><Button form={form} type="submit" disabled={!canSave} pending={write.busy}>{reactivate ? 'Confirmar reactivación' : 'Guardar perfil'}</Button></FormFooter>
  </form>
}

export function EmployeeBranchesForm({ employee, branches, complete, write, onSaved }: { employee: Employee; branches: readonly Branch[]; complete: boolean; write: EmployeeWrite; onSaved?: () => void }) {
  const form = useId()
  const [ids, setIds] = useState([...employee.branchIds])
  const unresolved = employee.branchIds.some(id => !branches.some(branch => sameId(branch.id, id)))
  const changed = ids.length !== employee.branchIds.length || ids.some(id => !employee.branchIds.some(previous => sameId(id, previous)))
  const disabled = write.locked || !employee.isActive || !complete || unresolved
  return <form id={form} className="task-form" aria-label="Asignar sucursales" onSubmit={event => { event.preventDefault(); if (!disabled && changed) void write.branches(employee, ids, branches.map(row => row.id)).then(saved => { if (saved) onSaved?.() }) }}>
    {(!complete || unresolved) && <p role="alert">No se pudo cargar la lista completa de sucursales. Reintenta antes de guardar.</p>}
    <BranchMultiSelect label="Sucursales autorizadas" branches={branches} selected={ids} onChange={setIds} disabled={disabled} />
      <p>{employee.displayName} · {ids.length} {ids.length === 1 ? 'sucursal seleccionada' : 'sucursales seleccionadas'}.{!ids.length && employee.role !== 'owner' ? ' Sin asignación, el trabajador perderá el acceso a estas sucursales.' : ''}</p>
      <FormFooter docked><Button form={form} type="submit" disabled={disabled || !changed} pending={write.busy}>Guardar sucursales</Button></FormFooter>
  </form>
}
export function EmployeeScheduleForm({ employee, write, onSaved }: { employee: Employee; write: EmployeeWrite; onSaved?: () => void }) {
  const formId = useId()
  const [shifts, setShifts] = useState(() => groupWindows(employee.schedule))
  const [attempt, setAttempt] = useState(0)
  const form = useRef<HTMLFormElement>(null)
  const schedule = readSchedule(shifts)
  const key = (rows: readonly WorkWindow[]) => rows.map(row => `${row.dayOfWeek}/${row.startTime}/${row.endTime}`).sort().join('|')
  const disabled = write.locked || !employee.isActive
  useLayoutEffect(() => {
    if (attempt) form.current?.querySelector<HTMLElement>('[aria-invalid="true"], [data-schedule-error]')?.focus()
  }, [attempt])
  return <form id={formId} ref={form} className="employee-onboarding" aria-label="Configurar horario" noValidate onSubmit={event => {
    event.preventDefault()
    if (disabled) return
    if (!schedule.valid) { setAttempt(current => current + 1); return }
    if (key(schedule.windows) === key(employee.schedule)) { onSaved?.(); return }
    void write.schedule(employee, schedule.windows).then(saved => { if (saved) onSaved?.() })
  }}>
    <fieldset className="employee-onboarding-fields task-fieldset" disabled={disabled}>
      <ScheduleEditor shifts={shifts} onChange={setShifts} showErrors={attempt > 0} allowEmpty />
    </fieldset>
    <FormFooter docked><Button form={formId} type="submit" disabled={disabled} pending={write.busy}>Guardar horario</Button></FormFooter>
  </form>
}
export function EmployeeDeactivation({ employee, write, onSaved }: { employee: Employee; write: EmployeeWrite; onSaved?: () => void }) {
  const form = useId()
  if (!employee.isActive) return <p>Esta membresía está inactiva y conserva su historial.</p>
  return <form id={form} className="task-form" aria-label="Desactivar empleado" onSubmit={event => { event.preventDefault(); if (!write.locked && canDeactivate(employee)) void write.deactivate(employee).then(saved => { if (saved) onSaved?.() }) }}>
    <FormSection title="Acceso operativo">
      <ReadOnlyFields columns={1} entries={[[ 'Empleado', employee.displayName ]]} />
      <Notice tone="warning">El empleado perderá el acceso operativo. Su historial quedará disponible.</Notice>
    </FormSection>
    <FormFooter docked><Button form={form} type="submit" variant="danger" disabled={write.locked || !canDeactivate(employee)} pending={write.busy}>Desactivar empleado una vez</Button></FormFooter>
  </form>
}

export function EmployeeArchive({ employee, write, onSaved }: { employee: Employee; write: EmployeeWrite; onSaved: () => void }) {
  const form = useId()
  return <form id={form} className="task-form" onSubmit={event => {
    event.preventDefault()
    if (!write.locked) void write.archive(employee).then(saved => { if (saved) onSaved() })
  }}>
    <ReadOnlyFields columns={1} entries={[[ 'Empleado', employee.displayName ]]} />
    <Notice tone="warning">Se retirará su acceso a esta botica y dejará de aparecer en Personal. Se conservarán su cuenta de Google y su historial.</Notice>
    <FormFooter docked><Button form={form} type="submit" variant="danger" disabled={write.locked} pending={write.busy}>Retirar del directorio</Button></FormFooter>
  </form>
}
