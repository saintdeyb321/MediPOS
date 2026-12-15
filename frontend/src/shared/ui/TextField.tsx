import { useId } from 'react'
import type { InputHTMLAttributes, ReactNode, SelectHTMLAttributes } from 'react'
import { Search, X } from 'lucide-react'

export function FormField({ id, label, hint, error, children, fieldWidth }: {
  id: string; label: string; hint?: string; error?: string; children: ReactNode; fieldWidth?: 'compact'
}) {
  return (
    <div className="form-field" data-field-width={fieldWidth}>
      <label htmlFor={id}>{label}</label>
      {children}
      {hint && <p id={`${id}-hint`}>{hint}</p>}
      {error && <p id={`${id}-error`} className="field-error" role="alert">{error}</p>}
    </div>
  )
}

function descriptionIds(id: string, existing: string | undefined, hint?: string, error?: string) {
  return [existing, hint && id + '-hint', error && id + '-error'].filter(Boolean).join(' ') || undefined
}

type TextFieldProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'size'> & { label: string; hint?: string; error?: string; leading?: ReactNode; trailing?: ReactNode; fieldWidth?: 'compact' }

export function TextField({ label, hint, error, leading, trailing, fieldWidth, id: providedId, ...props }: TextFieldProps) {
  const generatedId = useId()
  const id = providedId ?? generatedId
  const describedBy = descriptionIds(id, props['aria-describedby'], hint, error)
  return (
    <FormField id={id} label={label} hint={hint} error={error} fieldWidth={fieldWidth}>
      <div className={`input-shell${error ? ' invalid' : ''}`}>
        {leading && <span aria-hidden="true">{leading}</span>}
        <input {...props} id={id} aria-describedby={describedBy} aria-invalid={error ? true : props['aria-invalid']} />
        {trailing}
      </div>
    </FormField>
  )
}

type SmartSearchProps = Omit<TextFieldProps, 'leading' | 'trailing' | 'type'> & { onClear?: () => void }

export function SmartSearch({ onClear, ...props }: SmartSearchProps) {
  return <TextField {...props} type="search" leading={<Search size={19} aria-hidden="true" />}
    trailing={onClear && props.value && <button type="button" className="search-clear" aria-label="Limpiar búsqueda"
      disabled={props.disabled} onClick={event => {
        event.currentTarget.parentElement?.querySelector('input')?.focus()
        onClear()
      }}><X size={17} aria-hidden="true" /></button>} />
}

export const SearchField = SmartSearch

type SelectFieldProps = SelectHTMLAttributes<HTMLSelectElement> & { label: string; hint?: string; error?: string }

export function SelectField({ label, hint, error, id: providedId, className, ...props }: SelectFieldProps) {
  const generatedId = useId()
  const id = providedId ?? generatedId
  return <FormField id={id} label={label} hint={hint} error={error}>
    <select {...props} id={id} className={className ? 'select-field ' + className : 'select-field'}
      aria-describedby={descriptionIds(id, props['aria-describedby'], hint, error)}
      aria-invalid={error ? true : props['aria-invalid']} />
  </FormField>
}
