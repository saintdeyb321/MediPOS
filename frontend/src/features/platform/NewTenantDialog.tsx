import { useLayoutEffect, useRef, useState } from 'react'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { EmailField } from '../../shared/ui/IdentityFields'
import { isEmail } from '../../shared/ui/identityInput'
import { FormGrid, InlineHelp } from '../../shared/ui/FormLayout'
import { licensePlanMonths } from './api'
import type { PlanMonths, TenantCreationInput } from './api'

export function NewTenantForm({ id, locked, create }: { id: string; locked: boolean; create: (input: TenantCreationInput) => Promise<boolean | undefined> }) {
  const [name, setName] = useState(''); const [email, setEmail] = useState(''); const [branches, setBranches] = useState(2)
  const [termMonths, setTermMonths] = useState<0 | PlanMonths>(0)
  const [attempt, setAttempt] = useState(0)
  const form = useRef<HTMLFormElement>(null)
  const validName = name.trim().length > 0 && name.trim().length <= 256
  const validEmail = isEmail(email) && email.trim().length <= 320
  useLayoutEffect(() => {
    if (attempt) form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus()
  }, [attempt])

  function save() {
    if (locked) return
    if (!validName || !validEmail) {
      setAttempt(current => current + 1)
      return
    }
    void create({ tradingName: name.trim(), ownerEmail: email.trim(), maxBranches: branches, termMonths })
  }
  return <form id={id} ref={form} noValidate className="operation-body" onSubmit={event => { event.preventDefault(); save() }}>
    <fieldset className="task-fieldset" disabled={locked}>
      <FormGrid>
        <TextField label="Nombre comercial" required value={name} maxLength={256} error={attempt && !validName ? 'Escribe el nombre de la botica.' : undefined} onChange={e => setName(e.target.value)} />
        <EmailField label="Gmail del propietario" required value={email} maxLength={320} autoComplete="off" error={attempt && !email.trim() ? 'Escribe el correo del propietario.' : undefined} onChange={e => setEmail(e.target.value)} />
        <SelectField label="Máximo de sucursales" value={branches} onChange={e => setBranches(Number(e.target.value))}>
          {[1, 2, 3, 4, 5].map(value => <option key={value} value={value}>{value}</option>)}
        </SelectField>
        <SelectField label="Plan de licencia" value={termMonths} onChange={event => {
          const value = Number(event.target.value) as 0 | PlanMonths
          setTermMonths(value)
        }}>
          <option value={0}>Prueba gratuita · 7 días</option>
          {licensePlanMonths.map(months => <option key={months} value={months}>{months} {months === 1 ? 'mes' : 'meses'}</option>)}
        </SelectField>
      </FormGrid>
    </fieldset>
    <InlineHelp title="¿Cómo recibe acceso el propietario?">Podrá reclamar la botica al ingresar en MediPOS con el correo de Google indicado.</InlineHelp>
  </form>
}
