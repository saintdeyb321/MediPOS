import { useId, useState } from 'react'
import type { Branch } from '../access'
import { Button } from '../../shared/ui/Button'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { FormFooter, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { Notice } from '../../shared/ui/Notice'
import type { Employee, WorkerProfile } from './api'
import { canDeactivate } from './api'
import { branchScheduleDraft, readBranchSchedules, windowKey } from './schedule'
import { BranchSchedulesEditor } from './BranchSchedulesEditor'
import type { EmployeeWrite } from './useEmployeeWrite'

export function EmployeeProfileForm({ employee, write, reactivate = false, docked = true, onSaved }: {
  employee: Employee; write: EmployeeWrite; reactivate?: boolean; docked?: boolean; onSaved?: () => void
}) {
  const form = useId()
  const [givenNames, setGivenNames] = useState(employee.givenNames ?? '')
  const [familyNames, setFamilyNames] = useState(employee.familyNames ?? '')
  const [role, setRole] = useState<WorkerProfile['role']>(employee.role === 'pharmacist' ? 'pharmacist' : 'cashier')
  const profile: WorkerProfile = { givenNames: givenNames.trim(), familyNames: familyNames.trim(), role, reactivate }
  const changed = reactivate || profile.givenNames !== (employee.givenNames ?? '') || profile.familyNames !== (employee.familyNames ?? '') || role !== employee.role
  const canSave = changed && profile.givenNames && profile.familyNames && !write.locked
  return <form id={form} className="task-form" onSubmit={event => { event.preventDefault(); if (canSave) void write.profile(employee, profile).then(saved => { if (saved) onSaved?.() }) }}>
    <fieldset className="task-fieldset" disabled={write.locked}><FormSection title="Datos del integrante" columns={2}>
      <TextField label="Nombres" required maxLength={100} value={givenNames} onChange={event => setGivenNames(event.target.value)} />
      <TextField label="Apellidos" required maxLength={100} value={familyNames} onChange={event => setFamilyNames(event.target.value)} />
      <SelectField label="Rol" value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
        <option value="cashier">Cajero</option><option value="pharmacist">Químico Farmacéutico</option>
      </SelectField>
      <TextField label={employee.googleEmailVerified
        ? employee.email?.toLowerCase().endsWith('@gmail.com') ? 'Gmail verificado' : 'Correo de Google verificado'
        : 'Correo registrado'} value={employee.email ?? ''} readOnly />
    </FormSection></fieldset>
    {reactivate && <p>Se restablecerá el acceso con las sucursales y horarios guardados.</p>}
    <FormFooter docked={docked}><Button form={form} type="submit" disabled={!canSave} pending={write.busy}>{reactivate ? 'Confirmar reactivación' : 'Guardar perfil'}</Button></FormFooter>
  </form>
}

export function EmployeeBranchSchedulesForm({ employee, branches, complete, write, docked = true }: {
  employee: Employee; branches: readonly Branch[]; complete: boolean; write: EmployeeWrite; docked?: boolean
}) {
  const form = useId()
  const [draft, setDraft] = useState(() => branchScheduleDraft(employee.branchIds, employee.schedule, false))
  const schedule = readBranchSchedules(draft, branches.map(branch => branch.id), false)
  const disabled = write.locked || !employee.isActive || !complete
  const changed = schedule.branchIds.length !== employee.branchIds.length ||
    schedule.branchIds.some(id => !employee.branchIds.includes(id)) || windowKey(schedule.windows) !== windowKey(employee.schedule)
  return <form id={form} className="employee-onboarding" aria-label="Configurar sucursales y horarios" noValidate onSubmit={event => {
    event.preventDefault()
    if (disabled || !schedule.valid || !changed) return
    void write.branchSchedules(employee, schedule.branchIds, schedule.windows)
  }}>
    <fieldset className="employee-onboarding-fields task-fieldset" disabled={disabled}>
      {!complete && <p role="alert">No se pudo cargar la lista completa de sucursales. Reintenta antes de guardar.</p>}
      <BranchSchedulesEditor branches={branches} value={draft} onChange={setDraft} showErrors />
    </fieldset>
    <FormFooter docked={docked}><Button form={form} type="submit" disabled={disabled || !schedule.valid || !changed} pending={write.busy}>Guardar cambios</Button></FormFooter>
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
