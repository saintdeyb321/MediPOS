import type { Branch } from '../access'
import { Button } from '../../shared/ui/Button'
import { SelectField } from '../../shared/ui/TextField'
import { FormSection } from '../../shared/ui/FormLayout'
import { ScheduleEditor } from './ScheduleEditor'
import { newShift, readBranchSchedules } from './schedule'
import type { BranchSchedule } from './schedule'

export function BranchSchedulesEditor({ branches, value, onChange, requireShifts = false, showErrors }: {
  branches: readonly Branch[]
  value: BranchSchedule[]
  onChange: (value: BranchSchedule[]) => void
  requireShifts?: boolean
  showErrors: boolean
}) {
  const remaining = branches.filter(branch => !value.some(row => row.branchId === branch.id))
  const { error } = readBranchSchedules(value, branches.map(branch => branch.id), requireShifts)
  function update(id: number, next: Partial<BranchSchedule>) {
    onChange(value.map(row => row.id === id ? { ...row, ...next } : row))
  }
  return <FormSection title="Sucursales y horarios">
    {value.map((row, index) => {
      const current = branches.find(branch => branch.id === row.branchId)
      const options = branches.filter(branch => branch.id === row.branchId || remaining.includes(branch))
      return <div className="employee-onboarding-shift" key={row.id}>
        <div className="employee-shift-heading">
          <SelectField label={`Sucursal ${index + 1}`} value={row.branchId} required
            error={showErrors && !current ? 'Selecciona una sucursal activa.' : undefined}
            onChange={event => update(row.id, { branchId: event.target.value })}>
            <option value="">Selecciona una sucursal</option>
            {row.branchId && !current && <option value={row.branchId}>Sucursal no disponible</option>}
            {options.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
          </SelectField>
          {(!requireShifts || value.length > 1) && <Button variant="quiet" aria-label={`Quitar sucursal ${index + 1}`}
            onClick={() => onChange(value.filter(item => item.id !== row.id))}>Quitar</Button>}
        </div>
        <ScheduleEditor shifts={row.shifts} onChange={shifts => update(row.id, { shifts })} showErrors={showErrors} allowEmpty={!requireShifts} />
      </div>
    })}
    {error && <p tabIndex={-1} data-schedule-error className="field-error" role="alert">{error}</p>}
    {value.length < 5 && remaining.length > 0 && value.every(row => row.branchId) && <Button className="employee-add-branch" variant="quiet"
      onClick={() => onChange([...value, { id: Math.max(-1, ...value.map(row => row.id)) + 1, branchId: '', shifts: [newShift()] }])}>Agregar sucursal</Button>}
  </FormSection>
}
