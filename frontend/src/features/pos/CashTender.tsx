import { decimalLabel } from '../../shared/api/decimal'
import { MoneyField } from '../../shared/ui/NumericFields'
import type { cashChange } from './payments'

export function CashTender({ value, onChange, result, disabled }: {
  value: string; onChange: (value: string) => void; result: ReturnType<typeof cashChange>; disabled: boolean
}) {
  return <div>
    <MoneyField label="Efectivo recibido (S/, opcional)" value={value} disabled={disabled} maxLength={32}
      error={result.error} onChange={event => onChange(event.target.value)} />
    {result.change && <output aria-live="polite">Vuelto: S/ {decimalLabel(result.change, 2)}</output>}
  </div>
}
