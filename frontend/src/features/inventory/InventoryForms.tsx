import { DecimalField, QuantityField } from '../../shared/ui/NumericFields'
import { useId, useState } from 'react'
import { ProductLabel } from '../catalog'
import { useTenantWorkspace, useWorkspace } from '../access'
import { Button } from '../../shared/ui/Button'
import { TextField } from '../../shared/ui/TextField'
import { FormFooter, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { add, compare, decimalInput, decimalLabel, isSystemDecimal, maximumQuantity, systemDecimalInput, zero } from '../../shared/api/decimal'
import type { LotStock } from './api'
import type { InventoryWrite } from './useInventoryWrite'

export function AdjustmentForm({ lot, write, onSaved, branchName, productName }: {
  lot: LotStock; write: InventoryWrite; onSaved: () => void; branchName?: string; productName?: string
}) {
  const { branch } = useTenantWorkspace()
  const [quantity, setQuantity] = useState(''); const [reason, setReason] = useState('')
  const delta = systemDecimalInput(quantity, false, true)
  const after = delta ? add(lot.quantityAvailableBase, delta) : null
  const valid = after && isSystemDecimal(after) && compare(after, zero) >= 0 && Boolean(reason.trim()) && reason.trim().length <= 512
  return <form className="task-form" aria-label="Ajustar lote" onSubmit={event => event.preventDefault()}>
    <ReadOnlyFields entries={[[ 'Producto', productName ?? <ProductLabel id={lot.businessProductId} /> ], [ 'Lote', lot.internalLotCode ?? lot.batchNumber ?? 'Sin número' ],
      [ 'Vencimiento', lot.expirationDate ?? 'No informado' ], [ 'Saldo consultado', `${decimalLabel(lot.quantityAvailableBase)} unidades base` ]]} />
    <fieldset className="task-fieldset" disabled={write.locked}><FormSection title="Movimiento" columns={2}>
      <DecimalField signed label="Variación en unidades base (+ entrada, - salida)" value={quantity} maxLength={90} onChange={event => { setQuantity(event.target.value) }} />
      <TextField label="Motivo del ajuste" value={reason} maxLength={512} required onChange={event => { setReason(event.target.value) }} />
    </FormSection></fieldset>
    {valid && after ? <ReadOnlyFields columns={1} entries={[[ 'Saldo estimado después del ajuste', decimalLabel(after) ]]} />
      : <p className="form-support">Ingresa una variación distinta de cero que mantenga el saldo en cero o más.</p>}
    <p className="form-support">El movimiento quedará registrado en {branchName ?? branch?.name}.</p>
    <FormFooter docked><Button disabled={!valid || write.locked} pending={write.busy} onClick={() => { if (valid && delta && !write.locked) void write.adjust(lot.inventoryLotId, delta, reason.trim()).then(saved => { if (saved) { setQuantity(''); setReason(''); onSaved() } }) }}>Registrar ajuste una vez</Button></FormFooter>
  </form>
}
export function MinimumForm({ productId, write, onSaved }: { productId: string; write: InventoryWrite; onSaved?: () => void }) {
  const form = useId()
  const { branch } = useWorkspace()
  const [text, setText] = useState('')
  const minimum = decimalInput(text, maximumQuantity, 12, true)
  return <form id={form} className="task-form" aria-label="Configurar stock mínimo" onSubmit={event => { event.preventDefault(); if (minimum && !write.locked) void write.minimum(productId, minimum).then(saved => { if (saved) { setText(''); onSaved?.() } }) }}>
    <ReadOnlyFields columns={2} entries={[[ 'Producto', <ProductLabel id={productId} /> ], [ 'Sucursal', branch.name ]]} />
    <p className="form-support">Ingresa el nuevo valor. El mínimo vigente no aparece en esta consulta.</p>
    <fieldset className="task-fieldset" disabled={write.locked}><FormSection title="Límite de reposición">
      <QuantityField allowZero label="Mínimo de stock base" value={text} maxLength={60} onChange={event => { setText(event.target.value) }} />
    </FormSection></fieldset>
    <FormFooter docked><Button form={form} type="submit" disabled={!minimum || write.locked} pending={write.busy}>Guardar mínimo</Button></FormFooter>
  </form>
}
