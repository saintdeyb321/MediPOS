import { useId } from 'react'
import type { InputHTMLAttributes, ReactNode, SelectHTMLAttributes } from 'react'
import { Search } from 'lucide-react'

export function FormField({ id, label, hint, error, children }: { id: string; label: string; hint?: string; error?: string; children: ReactNode }) {
  return (
    <div className="form-field">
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

type TextFieldProps = Omit<InputHTMLAttributes<HTMLInputElement>, 'size'> & { label: string; hint?: string; error?: string; leading?: ReactNode }

export function TextField({ label, hint, error, leading, id: providedId, ...props }: TextFieldProps) {
  const generatedId = useId()
  const id = providedId ?? generatedId
  const describedBy = descriptionIds(id, props['aria-describedby'], hint, error)
  return (
    <FormField id={id} label={label} hint={hint} error={error}>
      <div className={`input-shell${error ? ' invalid' : ''}`}>
        {leading && <span aria-hidden="true">{leading}</span>}
        <input {...props} id={id} aria-describedby={describedBy} aria-invalid={error ? true : props['aria-invalid']} />
      </div>
    </FormField>
  )
}

export function SearchField(props: Omit<TextFieldProps, 'leading' | 'type'>) {
  return <TextField {...props} type="search" leading={<Search size={20} />} />
}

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
