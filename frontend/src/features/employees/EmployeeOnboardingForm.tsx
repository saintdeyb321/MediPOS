import { useLayoutEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import type { Branch } from '../access'
import { roleLabels } from '../access'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { EmailField } from '../../shared/ui/IdentityFields'
import { FormSection } from '../../shared/ui/FormLayout'
import { isGmail } from '../../shared/ui/identityInput'
import { branchScheduleDraft, readBranchSchedules } from './schedule'
import { BranchSchedulesEditor } from './BranchSchedulesEditor'
import type { Designation, DesignationInput } from './gmail.api'
import './employee-onboarding.css'

export type EmployeeOnboardingInput = Omit<DesignationInput, 'intentionId'>

export function EmployeeOnboardingForm({ id, branches, branchId, disabled, initial, onSubmit, onValidityChange }: {
  id: string
  branches: readonly Branch[]
  branchId: string | null
  disabled: boolean
  initial?: Designation
  onSubmit: (input: EmployeeOnboardingInput) => void
  onValidityChange?: (valid: boolean) => void
}) {
  const [name, setName] = useState(initial?.givenNames ?? '')
  const [surname, setSurname] = useState(initial?.familyNames ?? '')
  const [email, setEmail] = useState(initial?.email ?? '')
  const [role, setRole] = useState<EmployeeOnboardingInput['role']>(initial?.role ?? 'cashier')
  const [assignments, setAssignments] = useState(() => branchScheduleDraft(initial?.branches ?? (branchId ? [branchId] : []), initial?.windows ?? [], true))
  const [attempt, setAttempt] = useState(0)
  const form = useRef<HTMLFormElement>(null)
  const schedule = readBranchSchedules(assignments, branches.map(branch => branch.id), true)
  const nameError = name.trim() ? undefined : 'Escribe los nombres.'
  const surnameError = surname.trim() ? undefined : 'Escribe los apellidos.'
  const emailError = isGmail(email) ? undefined : 'Ingresa un correo @gmail.com.'
  const valid = !nameError && !surnameError && !emailError && schedule.valid
  useLayoutEffect(() => { onValidityChange?.(valid) }, [onValidityChange, valid])
  const showErrors = attempt > 0
  const errorText = (message?: string) => showErrors ? message : undefined

  useLayoutEffect(() => {
    if (attempt) form.current?.querySelector<HTMLElement>('[aria-invalid="true"], [data-schedule-error]')?.focus()
  }, [attempt])

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (disabled) return
    if (!valid) {
      setAttempt(current => current + 1)
      return
    }
    onSubmit({ givenNames: name.trim(), familyNames: surname.trim(), email: email.trim(), role, branches: schedule.branchIds, windows: schedule.windows })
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
      </FormSection>
      <BranchSchedulesEditor branches={branches} value={assignments} onChange={setAssignments} showErrors={showErrors} requireShifts />
    </fieldset>
  </form>
}
