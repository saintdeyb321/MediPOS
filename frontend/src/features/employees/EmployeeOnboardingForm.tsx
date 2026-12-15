import { useLayoutEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import type { Branch } from '../access'
import { roleLabels } from '../access'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { EmailField } from '../../shared/ui/IdentityFields'
import { FormSection } from '../../shared/ui/FormLayout'
import { isGmail } from '../../shared/ui/identityInput'
import { groupWindows, newShift, readSchedule } from './schedule'
import { BranchMultiSelect } from './BranchMultiSelect'
import { ScheduleEditor } from './ScheduleEditor'
import type { Designation, DesignationInput } from './gmail.api'
import './employee-onboarding.css'

export type EmployeeOnboardingInput = Omit<DesignationInput, 'intentionId'>

export function EmployeeOnboardingForm({ id, branches, branchId, disabled, initial, onSubmit }: {
  id: string
  branches: readonly Branch[]
  branchId: string | null
  disabled: boolean
  initial?: Designation
  onSubmit: (input: EmployeeOnboardingInput) => void
}) {
  const [name, setName] = useState(initial?.givenNames ?? '')
  const [surname, setSurname] = useState(initial?.familyNames ?? '')
  const [email, setEmail] = useState(initial?.email ?? '')
  const [role, setRole] = useState<EmployeeOnboardingInput['role']>(initial?.role ?? 'cashier')
  const [selected, setSelected] = useState(initial?.branches ?? (branchId ? [branchId] : []))
  const [shifts, setShifts] = useState(() => initial?.windows.length ? groupWindows(initial.windows) : [newShift()])
  const [attempt, setAttempt] = useState(0)
  const form = useRef<HTMLFormElement>(null)
  const schedule = readSchedule(shifts, 50)
  const branchIds = branches.filter(branch => selected.includes(branch.id)).map(branch => branch.id)
  const nameError = name.trim() ? undefined : 'Escribe los nombres.'
  const surnameError = surname.trim() ? undefined : 'Escribe los apellidos.'
  const emailError = isGmail(email) ? undefined : 'Ingresa un correo @gmail.com.'
  const branchError = !branchIds.length ? 'Selecciona al menos una sucursal.'
    : branchIds.length > 5 ? 'Selecciona hasta cinco sucursales.' : undefined
  const showErrors = attempt > 0
  const errorText = (message?: string) => showErrors ? message : undefined

  useLayoutEffect(() => {
    if (attempt) form.current?.querySelector<HTMLElement>('[aria-invalid="true"], [data-schedule-error]')?.focus()
  }, [attempt])

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (disabled) return
    if (nameError || surnameError || emailError || branchError || !schedule.valid) {
      setAttempt(current => current + 1)
      return
    }
    onSubmit({ givenNames: name.trim(), familyNames: surname.trim(), email: email.trim(), role, branches: branchIds, windows: schedule.windows })
  }

  return <form id={id} ref={form} className="employee-onboarding" noValidate onSubmit={submit}>
    <fieldset className="employee-onboarding-fields task-fieldset" disabled={disabled}>
      <FormSection title="Datos personales" columns={3}>
          <TextField label="Nombres" required maxLength={100} autoComplete="off" value={name} error={errorText(nameError)} onChange={event => setName(event.target.value)} />
          <TextField label="Apellidos" required maxLength={100} autoComplete="off" value={surname} error={errorText(surnameError)} onChange={event => setSurname(event.target.value)} />
          <EmailField label="Gmail del integrante" gmail required autoComplete="off" value={email} error={errorText(emailError)} onChange={event => setEmail(event.target.value)} placeholder="nombre@gmail.com" />
      </FormSection>
      <FormSection title="Acceso y permisos" columns={2}>
        <SelectField label="Rol" value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
          <option value="cashier">{roleLabels.cashier}</option>
          <option value="pharmacist">{roleLabels.pharmacist}</option>
        </SelectField>
        <BranchMultiSelect label="Sucursales autorizadas" branches={branches} selected={selected}
          onChange={setSelected} error={errorText(branchError)} disabled={disabled} />
      </FormSection>
      <ScheduleEditor shifts={shifts} onChange={setShifts} showErrors={showErrors} maximumWindows={50} />
    </fieldset>
  </form>
}
