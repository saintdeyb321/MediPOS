import type { ComponentProps } from 'react'
import { TextField } from './TextField'
import { isEmail, isGmail, isRuc } from './identityInput'

type IdentityProps = Omit<ComponentProps<typeof TextField>, 'value' | 'type' | 'inputMode'> & { value: string }

export function RucField({ value, error, ...props }: IdentityProps) {
  return <TextField fieldWidth="compact" {...props} type="text" inputMode="numeric" autoComplete="off" spellCheck={false}
    value={value} error={error ?? (value.trim() && !isRuc(value) ? 'Ingresa los 11 dígitos del RUC.' : undefined)} />
}

export function EmailField({ value, error, gmail, ...props }: IdentityProps & { gmail?: boolean }) {
  const email = value.trim()
  const invalid = email && !(gmail ? isGmail(email) : isEmail(email))
  return <TextField {...props} type="email" autoCapitalize="none" spellCheck={false} value={value}
    error={error ?? (invalid ? (gmail ? 'Ingresa un correo @gmail.com.' : 'Ingresa un correo válido.') : undefined)} />
}

export function BarcodeField(props: IdentityProps) {
  // The catalog supports private codes as well as manufacturer barcodes.
  return <TextField {...props} type="text" autoComplete="off" autoCapitalize="none" spellCheck={false} />
}
