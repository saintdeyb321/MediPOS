import type { ComponentProps } from 'react'
import { commercialMoneyInput, decimalInput, maximumMoney, maximumQuantity, systemDecimalInput } from '../api/decimal'
import { JsonNumber } from '../api/exactJson'
import { TextField } from './TextField'

type NumericProps = Omit<ComponentProps<typeof TextField>, 'type' | 'inputMode' | 'value'> & { value: string; restrictCharacters?: boolean; fullWidth?: boolean }
type DecimalProps = NumericProps & { allowZero?: boolean; signed?: boolean }
const maximumPercent = new JsonNumber('100')

function NumberText({ validate, message, signed, integer, value, error, fullWidth, restrictCharacters, onChange, onPaste, ...props }: NumericProps & {
  validate: (value: string) => unknown; message: string; signed?: boolean; integer?: boolean
}) {
  const allowed = integer ? /^\d*$/ : signed ? /^-?\d*(?:[.,]\d*)?$/ : /^\d*(?:[.,]\d*)?$/
  return <TextField fieldWidth={fullWidth ? undefined : 'compact'} {...props} type="text" inputMode={signed ? 'text' : integer ? 'numeric' : 'decimal'} value={value}
    onChange={event => { if (!restrictCharacters || allowed.test(event.target.value)) onChange?.(event) }}
    onPaste={event => {
      if (restrictCharacters) {
        const input = event.currentTarget
        const pasted = event.clipboardData.getData('text')
        const next = input.value.slice(0, input.selectionStart ?? 0) + pasted + input.value.slice(input.selectionEnd ?? 0)
        if (!allowed.test(next)) event.preventDefault()
      }
      onPaste?.(event)
    }}
    error={error ?? (value.trim() && !validate(value) ? message : undefined)}
    autoCapitalize="none" spellCheck={false} />
}

export function DecimalField({ allowZero = false, signed = false, ...props }: DecimalProps) {
  return <NumberText {...props} signed={signed} validate={value => systemDecimalInput(value, allowZero, signed)}
    message={signed ? 'Escribe una variación distinta de cero en formato decimal.' : 'Escribe un valor decimal válido.'} />
}

export function MoneyField({ allowZero = false, exact = false, internal = false, maximum = maximumMoney, ...props }: NumericProps & {
  allowZero?: boolean; exact?: boolean; internal?: boolean; maximum?: JsonNumber
}) {
  if (exact) return <DecimalField {...props} allowZero={allowZero} />
  return <NumberText {...props} validate={value => internal ? decimalInput(value, maximum, 4, allowZero) : commercialMoneyInput(value, allowZero, maximum)}
    message={`Usa un importe ${allowZero ? 'no negativo' : 'positivo'} con hasta ${internal ? 'cuatro' : 'dos'} decimales.`} />
}

export function QuantityField({ allowZero = false, exact = false, integer = false, ...props }: NumericProps & { allowZero?: boolean; exact?: boolean; integer?: boolean }) {
  if (integer) return <NumberText {...props} integer validate={value => exact
    ? /^\d+$/.test(value.trim()) && systemDecimalInput(value, allowZero)
    : decimalInput(value, maximumQuantity, 0, allowZero)}
    message={allowZero ? 'Usa una cantidad entera no negativa.' : 'Usa una cantidad entera positiva.'} />
  if (exact) return <NumberText {...props} validate={value => systemDecimalInput(value, allowZero)}
    message="Escribe un valor decimal válido." />
  return <NumberText {...props} validate={value => decimalInput(value, maximumQuantity, 12, allowZero)}
    message={allowZero ? 'Usa una cantidad no negativa con hasta doce decimales.' : 'Usa una cantidad positiva con hasta doce decimales.'} />
}

export function PercentField(props: NumericProps) {
  return <NumberText {...props} validate={value => decimalInput(value, maximumPercent, 4)}
    message="Usa un porcentaje mayor que 0 y hasta 100, con hasta cuatro decimales." />
}
