import { useId, useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { inventoryApi } from '../inventory'
import { ProductLabel } from '../catalog'
import { ApiError } from '../../shared/api/http'
import { scopedKey } from '../../shared/api/contracts'
import { compare, decimalInput, decimalLabel, maximumQuantity, zero } from '../../shared/api/decimal'
import { Button } from '../../shared/ui/Button'
import { FormFooter, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { SelectField } from '../../shared/ui/TextField'
import { QuantityField } from '../../shared/ui/NumericFields'
import { PageControls } from '../../shared/ui/PageControls'
import type { DispatchSelection, Transfer, TransferLine } from './api'
import { equalId, transfersApi } from './api'
import { total, validLotSelections } from './model'
import type { LotSelection } from './model'

export function DispatchGoods({ transfer, active, disabled, dispatch }: { transfer: Transfer; active: boolean; disabled: boolean; dispatch: (selections: DispatchSelection[]) => void }) {
  if (transfer.reservedAllocations?.length) return <section className="task-form" aria-label="Despachar lotes reservados">
    <h3>Lotes reservados para {transfer.destinationBranchName}</h3>
    <DataTable label="Asignaciones reservadas" density="compact" contained>
      <thead><tr><th scope="col">Producto</th><th scope="col">Cantidad en unidades base</th></tr></thead>
      <tbody>{transfer.reservedAllocations.map(row => {
        const line = transfer.lines.find(item => equalId(item.id, row.transferLineId))
        return <tr key={`${row.transferLineId}/${row.inventoryLotId}`}>
          <th scope="row">{line ? <ProductLabel id={line.businessProductId} /> : 'Producto reservado'}</th>
          <td>{decimalLabel(row.quantityBase)}</td>
        </tr>
      })}</tbody>
    </DataTable>
    <p>Confirma cuando entregues físicamente los lotes reservados. El destino los tendrá disponibles al registrar la recepción.</p>
    <FormFooter docked={active}><Button disabled={disabled} onClick={() => dispatch(transfer.reservedAllocations!)}>Confirmar despacho</Button></FormFooter>
  </section>
  return <TransferLotPicker lines={transfer.lines} sourceId={transfer.sourceBranchId} sourceName={transfer.sourceBranchName}
    destinationName={transfer.destinationBranchName} active={active} disabled={disabled} dispatch={dispatch} />
}

type PickLine = Pick<TransferLine, 'id' | 'businessProductId' | 'unitNameSnapshot' | 'requestedBaseQuantity'>
export function TransferLotPicker({ lines, sourceId, sourceName, destinationName, active, disabled, dispatch }: {
  lines: PickLine[]; sourceId: string; sourceName: string; destinationName: string; active: boolean
  disabled: boolean; dispatch: (selections: DispatchSelection[]) => void
}) {
  const w = useWorkspace(); const { http } = useRuntime(); const [lineId, setLineId] = useState(lines[0]?.id ?? '')
  const [offset, setOffset] = useState(0); const [lotId, setLotId] = useState(''); const [text, setText] = useState(''); const [rows, setRows] = useState<LotSelection[]>([])
  const control = useId(); const line = lines.find(row => equalId(row.id, lineId)); const scope = { tenantId: w.tenantId, branchId: sourceId }
  const lots = useQuery({ queryKey: scopedKey(scope, 'inventory-lots', w.session.userId, w.access.membershipId, 'transfer', line?.businessProductId, offset),
    queryFn: ({ signal }) => { if (!http || !line) throw new ApiError(0, 'client.https_required'); return inventoryApi(http).lots(scope, line.businessProductId, offset, 20, signal) },
    enabled: Boolean(http && line && active), retry: false, staleTime: 0, refetchOnWindowFocus: false })
  const lot = !lots.isError ? lots.data?.find(row => equalId(row.inventoryLotId, lotId) && Boolean(line && equalId(row.businessProductId, line.businessProductId))) : undefined
  const quantity = decimalInput(text, maximumQuantity, 12)
  const already = lot ? total(rows.filter(row => equalId(row.lot.inventoryLotId, lot.inventoryLotId)).map(row => row.input.quantityBase)) : zero
  const assigned = total(rows.filter(row => equalId(row.input.transferLineId, lineId)).map(row => row.input.quantityBase))
  const canAdd = Boolean(line && lot && quantity && compare(total([already, quantity]), lot.sellableQuantityBase ?? lot.quantityAvailableBase) <= 0 && compare(total([assigned, quantity]), line.requestedBaseQuantity) <= 0 && rows.length < 1000 && !rows.some(row => equalId(row.input.transferLineId, line.id) && equalId(row.input.inventoryLotId, lot.inventoryLotId)))
  const [planning, setPlanning] = useState(false)
  const [notice, setNotice] = useState('')
  const valid = validLotSelections(lines, rows)
  async function suggest() {
    if (!http || !line || compare(assigned, zero) !== 0) return
    setPlanning(true)
    setNotice('')
    try {
      const plan = await transfersApi(http).fefo(scope, line.businessProductId, line.requestedBaseQuantity)
      if (!plan.length || compare(total(plan.map(item => item.quantityBase)), line.requestedBaseQuantity) !== 0 ||
        plan.length + rows.length > 1000) throw new Error('invalid lot plan')
      const suggestions: LotSelection[] = []
      for (let offset = 0; offset < 1000 && suggestions.length < plan.length; offset += 50) {
        const page = await inventoryApi(http).lots(scope, line.businessProductId, offset, 50)
        for (const lot of page) {
          const selection = plan.find(item => equalId(item.inventoryLotId, lot.inventoryLotId))
          if (!selection) continue
          const allocated = total(rows.filter(row => equalId(row.lot.inventoryLotId, lot.inventoryLotId)).map(row => row.input.quantityBase))
          if (compare(total([allocated, selection.quantityBase]), lot.sellableQuantityBase ?? lot.quantityAvailableBase) > 0)
            throw new Error('lot already allocated')
          suggestions.push({ lot, input: { ...selection, transferLineId: line.id } })
        }
        if (page.length < 50) break
      }
      if (suggestions.length !== plan.length) throw new Error('lot no longer available')
      setRows(current => [...current, ...suggestions])
      setLotId('')
      setText('')
    } catch {
      setNotice('No se pudo aplicar la sugerencia por vencimiento. Puedes elegir los lotes disponibles.')
    } finally {
      setPlanning(false)
    }
  }
  return <section className="task-form" aria-label="Despachar por lotes"><h3>Despacho desde {sourceName}</h3>
    <fieldset className="task-fieldset task-form" disabled={disabled || planning}><legend className="sr-only">Asignaciones del despacho</legend>
      <SelectField id={control} label="Partida" value={lineId} onChange={event => { setLineId(event.target.value); setOffset(0); setLotId(''); setText('') }}>{lines.map((row, index) => <option key={row.id} value={row.id}>Línea {index + 1} · {row.unitNameSnapshot} · {decimalLabel(row.requestedBaseQuantity)} base</option>)}</SelectField>
      {line && <ReadOnlyFields entries={[[ 'Producto', <ProductLabel id={line.businessProductId} /> ], [ 'Cantidad solicitada (base)', decimalLabel(line.requestedBaseQuantity) ],
        [ 'Cantidad asignada (base)', decimalLabel(assigned) ]]} />}
      <div><Button variant="secondary" disabled={!line || compare(assigned, zero) !== 0 || !http}
        onClick={() => void suggest()}>Sugerir lotes por vencimiento</Button></div>
      {planning && <p role="status">Buscando los primeros lotes por vencer…</p>}
      {notice && <p role="status">{notice}</p>}
      {lots.isFetching && <p>Consultando lotes del origen…</p>}{lots.isError && <ApiErrorState error={lots.error} title="No pudimos consultar los lotes del origen" retry={() => void lots.refetch()} />}
      {lots.data && !lots.isError && <DataTable label="Lotes de origen" footer={!lots.data.length && <p>No hay lotes en esta página. No es evidencia de stock en otra página.</p>}><caption>Lotes del producto en la sucursal origen</caption><thead><tr><th>Lote</th><th>Vencimiento</th><th>Disponible base</th><th>Selección</th></tr></thead><tbody>{lots.data.filter(row => line && equalId(row.businessProductId, line.businessProductId)).map(row => <tr key={row.inventoryLotId}><td>{row.batchNumber ?? 'Sin número'}</td><td>{row.expirationDate ?? 'No informado'}</td><td>{decimalLabel(row.sellableQuantityBase ?? row.quantityAvailableBase)}</td><td><Button variant="quiet" disabled={compare(row.sellableQuantityBase ?? row.quantityAvailableBase, zero) <= 0} onClick={() => { setLotId(row.inventoryLotId); setText('') }}>Elegir lote {row.batchNumber ?? 'sin número'}</Button></td></tr>)}</tbody></DataTable>}
      <PageControls offset={offset} count={lots.isError ? undefined : lots.data?.length} busy={lots.isFetching} change={value => { setOffset(value); setLotId('') }} />
      {lot && <p>Lote elegido: {lot.batchNumber ?? 'Sin número'} · Disponible {decimalLabel(lot.sellableQuantityBase ?? lot.quantityAvailableBase)} base</p>}
      <QuantityField label="Cantidad del lote (unidades base)" restrictCharacters value={text} maxLength={60} onChange={event => setText(event.target.value)} />
      <div><Button variant="secondary" disabled={!canAdd || lots.isFetching} onClick={() => { if (canAdd && line && lot && quantity) { setRows(current => [...current, { lot, input: { transferLineId: line.id, inventoryLotId: lot.inventoryLotId, quantityBase: quantity } }]); setText(''); setLotId('') } }}>Agregar asignación de lote</Button></div>
      <ul>{rows.map((row, index) => <li key={row.input.transferLineId + '/' + row.input.inventoryLotId}>Línea {lines.findIndex(line => equalId(line.id, row.input.transferLineId)) + 1} · Lote {row.lot.batchNumber ?? 'Sin número'} · {row.lot.expirationDate ?? 'Sin vencimiento'} · {decimalLabel(row.input.quantityBase)} base <Button variant="quiet" onClick={() => { setRows(current => current.filter((_, position) => position !== index)) }}>Quitar asignación {index + 1}</Button></li>)}</ul>
      {!valid && <p className="form-support">Cubre toda la cantidad de cada línea sin superar el saldo de los lotes elegidos.</p>}
      <p>Confirma al entregar estos lotes desde {sourceName} hacia {destinationName}; el traslado quedará en tránsito.</p>
    </fieldset>
    <FormFooter docked={active}><Button disabled={disabled || planning || !valid || Boolean(text.trim())} onClick={() => dispatch(rows.map(row => row.input))}>Confirmar despacho</Button></FormFooter>
  </section>
}
