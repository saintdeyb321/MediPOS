import { useLayoutEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import type { Branch } from '../access'
import { roleLabels } from '../access'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { EmailField } from '../../shared/ui/IdentityFields'
import { FormGrid } from '../../shared/ui/FormLayout'
import { isGmail } from '../../shared/ui/identityInput'
import { newShift, readSchedule } from './schedule'
import { ScheduleEditor } from './ScheduleEditor'
import type { DesignationInput } from './gmail.api'
import './employee-onboarding.css'

export type EmployeeOnboardingInput = Omit<DesignationInput, 'intentionId'>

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
  const [shifts, setShifts] = useState([newShift()])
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
      <fieldset className="employee-onboarding-section task-fieldset">
        <legend className="form-section-heading">Datos personales</legend>
        <FormGrid columns={3}>
          <TextField label="Nombres" required maxLength={100} autoComplete="off" value={name} error={errorText(nameError)} onChange={event => setName(event.target.value)} />
          <TextField label="Apellidos" required maxLength={100} autoComplete="off" value={surname} error={errorText(surnameError)} onChange={event => setSurname(event.target.value)} />
          <EmailField label="Gmail del integrante" gmail required autoComplete="off" value={email} error={errorText(emailError)} onChange={event => setEmail(event.target.value)} placeholder="nombre@gmail.com" />
        </FormGrid>
      </fieldset>
      <fieldset className="employee-onboarding-section task-fieldset">
        <legend className="form-section-heading">Acceso y permisos</legend>
        <FormGrid>
        <SelectField label="Rol" value={role} onChange={event => setRole(event.target.value === 'pharmacist' ? 'pharmacist' : 'cashier')}>
          <option value="cashier">{roleLabels.cashier}</option>
          <option value="pharmacist">{roleLabels.pharmacist}</option>
        </SelectField>
        <div>
        <h3 className="employee-shift-note">Sucursales autorizadas</h3>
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
        </div>
        </FormGrid>
      </fieldset>
      <ScheduleEditor shifts={shifts} onChange={setShifts} showErrors={showErrors} maximumWindows={50} />
    </fieldset>
  </form>
}
