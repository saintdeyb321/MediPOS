import { useId } from 'react'
import { Check, ChevronDown } from 'lucide-react'
import type { Branch } from '../access'
import { sameId } from './api'

export function BranchMultiSelect({ label, branches, selected, onChange, error, disabled }: {
  label: string
  branches: readonly Branch[]
  selected: readonly string[]
  onChange: (ids: string[]) => void
  error?: string
  disabled?: boolean
}) {
  const id = useId()
  const chosen = (id: string) => selected.some(value => sameId(value, id))
  const names = branches.filter(branch => chosen(branch.id)).map(branch => branch.name)
  return <div className="employee-branch-field">
    <span id={id}>{label}</span>
    <details className="action-menu employee-branch-menu" onKeyDown={event => {
      if (event.key !== 'Escape' || !event.currentTarget.open) return
      event.stopPropagation()
      event.currentTarget.open = false
      event.currentTarget.querySelector('summary')?.focus()
    }}>
      <summary aria-labelledby={id + ' ' + id + '-value'} aria-invalid={Boolean(error) || undefined}
        aria-describedby={error ? id + '-error' : undefined} aria-disabled={disabled || undefined}
        onClick={event => { if (disabled) event.preventDefault() }}>
        <span id={id + '-value'}>{names.length ? names.join(', ') : 'Elegir sucursales'}</span><ChevronDown size={16} aria-hidden="true" />
      </summary>
      <div className="employee-branch-options" role="group" aria-labelledby={id}>
        {branches.map(branch => <button key={branch.id} type="button" aria-pressed={chosen(branch.id)} disabled={disabled}
          onClick={() => onChange(chosen(branch.id) ? selected.filter(value => !sameId(value, branch.id)) : [...selected, branch.id])}>
          <span>{branch.name}</span>{chosen(branch.id) && <Check size={16} aria-hidden="true" />}
        </button>)}
        {!branches.length && <p>No hay sucursales disponibles.</p>}
      </div>
    </details>
    {error && <p className="field-error" id={id + '-error'} role="alert">{error}</p>}
  </div>
}
