import type { ComponentProps } from 'react'
import { TextField } from './TextField'

type FieldProps = Omit<ComponentProps<typeof TextField>, 'type'>

export function DatePicker(props: FieldProps) {
  return <TextField type="date" min="0001-01-01" max="9999-12-31" {...props} />
}

export function DateTimePicker(props: FieldProps) {
  return <TextField type="datetime-local" {...props} />
}

export function TimePicker({ value, hint, ...props }: FieldProps & { value: string }) {
  // Browsers accept at most millisecond precision. Keep the exact value in the
  // caller and only replace it when the operator edits this time.
  const hasSeconds = value.length > 5 && value.slice(6) !== '00'
  return <TextField type="time" step={hasSeconds ? 1 : 60} value={value.slice(0, hasSeconds ? 8 : 5)}
    hint={value.length > 8 ? `Hora guardada: ${value}. Editarla ajusta esa precisión.` : hint} {...props} />
}

export function DateRangePicker({ from, to, changeFrom, changeTo, fromLabel, toLabel, required, disabled, error }: {
  from: string; to: string; changeFrom: (value: string) => void; changeTo: (value: string) => void
  fromLabel: string; toLabel: string; required?: boolean; disabled?: boolean; error?: string
}) {
  return <>
    <DatePicker label={fromLabel} value={from} required={required} disabled={disabled}
      onChange={event => changeFrom(event.target.value)} />
    <DatePicker label={toLabel} min={from || '0001-01-01'} value={to} required={required} disabled={disabled}
      error={error ?? (from && to && to < from ? 'El fin debe ser igual o posterior al inicio.' : undefined)}
      onChange={event => changeTo(event.target.value)} />
  </>
}
