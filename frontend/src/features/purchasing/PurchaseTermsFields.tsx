import { DatePicker } from '../../shared/ui/TemporalFields'
import { MoneyField } from '../../shared/ui/NumericFields'
import { TextField } from '../../shared/ui/TextField'
import type { TermsDraft } from './purchaseTerms'

export function PurchaseTermsFields({ value, change, disabled }: { value: TermsDraft; change: (value: TermsDraft) => void; disabled: boolean }) {
  return <fieldset className="operation-body" disabled={disabled}>
    <label className="form-choice"><input type="checkbox" checked={value.enabled} onChange={event => change({ ...value, enabled: event.target.checked })} /> Registrar datos comerciales</label>
    {value.enabled && <div className="form-grid">
      <DatePicker label="Fecha de compra" value={value.date} onChange={event => change({ ...value, date: event.target.value })} required />
      <label>Condición de pago<select value={value.condition} onChange={event => change({ ...value, condition: event.target.value === 'credit' ? 'credit' : 'cash' })}>
        <option value="cash">Contado</option><option value="credit">Crédito</option>
      </select></label>
      {value.condition === 'credit' && <DatePicker label="Vencimiento del pago" value={value.due} min={value.date || undefined} onChange={event => change({ ...value, due: event.target.value })} required />}
      <MoneyField label="Importe acordado (S/)" allowZero={value.condition === 'cash'} value={value.total} onChange={event => change({ ...value, total: event.target.value })} required />
      <label>Comprobante digitado<select value={value.type} onChange={event => change({ ...value, type: event.target.value, series: '', number: '' })}>
        <option value="">Sin comprobante estructurado</option><option value="01">Factura</option><option value="03">Boleta</option><option value="02">Recibo por honorarios</option>
      </select></label>
      {value.type && <>
        <TextField label="Serie" value={value.series} maxLength={8} onChange={event => change({ ...value, series: event.target.value })} required />
        <TextField label="Número de comprobante" value={value.number} maxLength={20} inputMode="numeric" onChange={event => change({ ...value, number: event.target.value })} required />
      </>}
    </div>}
  </fieldset>
}
