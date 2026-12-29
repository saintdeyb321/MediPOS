import { useState } from 'react'
import { decimalInput, decimalLabel, maximumQuantity } from '../../shared/api/decimal'
import { QuantityField } from '../../shared/ui/NumericFields'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { TextField } from '../../shared/ui/TextField'
import type { ReceiptSelection, Transfer } from './api'
import { difference, total, validReceipt } from './model'
import { equalId } from './api'

export function ReceiveGoods({ transfer, disabled, active, ownerException, receive }: { transfer: Transfer; disabled: boolean; active: boolean; ownerException: boolean; receive: (rows: ReceiptSelection[], observation?: string, ownerExceptionReason?: string) => void }) {
  const [inputs, setInputs] = useState<Record<string, string>>({})
  const [observation, setObservation] = useState('')
  const [exceptionReason, setExceptionReason] = useState('')
  const rows = transfer.allocations.flatMap(row => { const quantityBase = decimalInput(inputs[row.id] ?? '', maximumQuantity, 12, true); return quantityBase ? [{ allocationId: row.id, quantityBase }] : [] })
  const valid = validReceipt(transfer, rows)
  return <section className="task-form" aria-label="Recibir mercadería"><h3>Recepción en {transfer.destinationBranchName}</h3><p>Registra la cantidad física, incluso si es cero. El faltante quedará registrado.</p>
    <fieldset className="task-fieldset task-form" disabled={disabled}><legend className="sr-only">Cantidades recibidas por lote despachado</legend>
      {transfer.allocations.map((allocation, index) => <FormGrid key={allocation.id}><ReadOnlyFields columns={2} entries={[
        [ 'Lote', allocation.batchNumber ?? 'Sin número' ], [ 'Vencimiento', (allocation.hasEffectiveExpiration ? allocation.effectiveExpirationDate : allocation.expirationDate) ?? 'No informado' ],
        [ 'Despachado (base)', decimalLabel(allocation.dispatchedQuantityBase) ]]} />
        <QuantityField allowZero restrictCharacters label={`Cantidad recibida del lote ${index + 1} (unidades base)`} maxLength={60} value={inputs[allocation.id] ?? ''} onChange={event => { setInputs(current => ({ ...current, [allocation.id]: event.target.value })) }} />
      </FormGrid>)}
      {valid ? transfer.lines.map((line, index) => {
        const allocations = transfer.allocations.filter(row => equalId(row.transferLineId, line.id))
        const sent = total(allocations.map(row => row.dispatchedQuantityBase)); const received = total(rows.filter(row => allocations.some(allocation => equalId(allocation.id, row.allocationId))).map(row => row.quantityBase))
        return <p key={line.id}>Línea {index + 1}: despachado {decimalLabel(sent)} · Recibido {decimalLabel(received)} · Diferencia {decimalLabel(difference(sent, received))} base.</p>
      }) : <p>Completa el conteo de cada lote. La cantidad recibida no puede superar la enviada.</p>}
      <TextField label="Observación" value={observation} maxLength={512} onChange={event => setObservation(event.target.value)} />
      {ownerException && <TextField label="Motivo para recibir tu propio envío" value={exceptionReason} maxLength={512}
        onChange={event => setExceptionReason(event.target.value)} />}
    </fieldset>
    <FormFooter docked={active}><Button disabled={disabled || !valid || ownerException && !exceptionReason.trim()}
      onClick={() => receive(rows, observation.trim() || undefined, ownerException ? exceptionReason.trim() : undefined)}>Confirmar recepción</Button></FormFooter>
  </section>
}
