import { useEffect, useId, useRef } from 'react'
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
  const menu = useRef<HTMLDetailsElement>(null)
  const summary = useRef<HTMLElement>(null)
  useEffect(() => {
    function dismiss(event: PointerEvent) {
      const details = menu.current
      if (details?.open && event.target instanceof Node && !details.contains(event.target)) {
        if (details.contains(document.activeElement)) summary.current?.focus()
        details.open = false
      }
    }
    document.addEventListener('pointerdown', dismiss)
    return () => document.removeEventListener('pointerdown', dismiss)
  }, [])
  const chosen = (id: string) => selected.some(value => sameId(value, id))
  const names = branches.filter(branch => chosen(branch.id)).map(branch => branch.name)
  return <div className="employee-branch-field">
    <span id={id}>{label}</span>
    <details ref={menu} className="action-menu employee-branch-menu" onKeyDown={event => {
      if (event.key !== 'Escape' || !event.currentTarget.open) return
      event.preventDefault()
      event.stopPropagation()
      event.currentTarget.open = false
      summary.current?.focus()
    }}>
      <summary ref={summary} aria-labelledby={id + ' ' + id + '-value'} aria-invalid={Boolean(error) || undefined}
        aria-describedby={error ? id + '-error' : undefined} aria-disabled={disabled || undefined}
        onClick={event => { if (disabled) event.preventDefault() }}>
        <span id={id + '-value'} title={names.join(', ') || undefined}>{names.length > 2
          ? `${names.length} sucursales seleccionadas` : names.join(', ') || 'Elegir sucursales'}</span><ChevronDown size={16} aria-hidden="true" />
      </summary>
      <div className="employee-branch-options" role="group" aria-labelledby={id}>
        {branches.map(branch => <button key={branch.id} type="button" aria-pressed={chosen(branch.id)} disabled={disabled}
          onClick={() => {
            onChange(chosen(branch.id) ? selected.filter(value => !sameId(value, branch.id)) : [...selected, branch.id])
            if (menu.current) menu.current.open = false
            summary.current?.focus()
          }}>
          <span>{branch.name}</span>{chosen(branch.id) && <Check size={16} aria-hidden="true" />}
        </button>)}
        {!branches.length && <p>No hay sucursales disponibles.</p>}
      </div>
    </details>
    {error && <p className="field-error" id={id + '-error'} role="alert">{error}</p>}
  </div>
}
