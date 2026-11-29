import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { scopedKey } from '../../shared/api/contracts'
import { decimalInput, decimalLabel, maximumMoney, maximumQuantity } from '../../shared/api/decimal'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { Button } from '../../shared/ui/Button'
import { TextField } from '../../shared/ui/TextField'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { inventoryApi } from './api'
import type { OpeningRow } from './api'

const emptyRow = { productCode: '', quantity: '', cost: '', batch: '', expiration: '' }

export function InventoryOpeningPanel({ blocked }: { blocked: boolean }) {
  const workspace = useWorkspace()
  const { http } = useRuntime()
  const api = http && inventoryApi(http)
  const queries = useQueryClient()
  const [rows, setRows] = useState<OpeningRow[]>([])
  const [reference, setReference] = useState('')
  const [manual, setManual] = useState(emptyRow)
  const [reading, setReading] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  const read = useRef<AbortController | null>(null)
  useEffect(() => () => read.current?.abort(), [])
  const posting = usePostedDocument(
    `medipos-inventory-opening/${workspace.session.userId}/${workspace.access.membershipId}/${workspace.tenantId}/${workspace.branchId}`,
    (id, signal) => api!.recoverOpening(workspace, id, signal), Boolean(api))
  const disabled = !api || blocked || reading || posting.busy || Boolean(posting.pending)
  const quantity = decimalInput(manual.quantity, maximumQuantity, 12)
  const cost = decimalInput(manual.cost, maximumMoney, 4, true)
  const manualDirty = Object.values(manual).some(Boolean)
  const countReady = !!manual.productCode.trim() && !!quantity && !!cost && rows.length < 200
  useNavigationProtection({ busy: reading || posting.busy, pending: Boolean(posting.pending), dirty: (rows.length > 0 || manualDirty) && !posting.pending })

  async function readFile(file?: File) {
    if (!api || disabled || read.current) return
    const controller = new AbortController()
    read.current = controller
    setReading(true)
    setError(null)
    try {
      if (file) {
        setRows([])
        const reviewed = await api.previewOpening(workspace, file, controller.signal)
        if (!controller.signal.aborted) setRows(reviewed)
      } else {
        const blob = await api.openingTemplate(workspace, controller.signal)
        if (controller.signal.aborted) return
        const url = URL.createObjectURL(blob)
        const link = document.createElement('a')
        link.href = url
        link.download = 'medipos-existencias-iniciales.xlsx'
        link.click()
        URL.revokeObjectURL(url)
      }
    } catch (failure) { if (!controller.signal.aborted) setError(failure) }
    finally {
      read.current = null
      if (!controller.signal.aborted) setReading(false)
    }
  }

  function finish() {
    setRows([])
    setReference('')
    setManual(emptyRow)
    setNotice('Existencias iniciales registradas.')
    for (const resource of ['stock', 'inventory-lots', 'inventory-expiring', 'product-search']) {
      void queries.invalidateQueries({ queryKey: scopedKey(workspace, resource) })
    }
  }

  return <details open={posting.pending ? true : undefined}>
    <summary>Registrar existencias iniciales</summary>
    <p>Registra el conteo por código del negocio y expresa cantidades y costos en unidades base.</p>
    <details><summary>Agregar filas manualmente</summary>
      <p>Para medicamentos, indica el lote y el vencimiento.</p>
      <form onSubmit={event => {
        event.preventDefault()
        if (disabled || !countReady || !quantity || !cost) return
        setRows(current => [...current, { productCode: manual.productCode.trim(), quantityBase: quantity, unitCostBase: cost,
          batchNumber: manual.batch.trim() || null, expirationDate: manual.expiration || null }])
        setManual(emptyRow)
      }}>
        <fieldset disabled={disabled}><legend>Fila de apertura</legend>
          <TextField label="Código del producto" value={manual.productCode} maxLength={64} required onChange={event => setManual({ ...manual, productCode: event.target.value })} />
          <TextField label="Cantidad inicial en unidades base" inputMode="decimal" value={manual.quantity} maxLength={40} required onChange={event => setManual({ ...manual, quantity: event.target.value })} />
          <TextField label="Costo por unidad base" inputMode="decimal" value={manual.cost} maxLength={24} required onChange={event => setManual({ ...manual, cost: event.target.value })} />
          <TextField label="Lote de apertura" value={manual.batch} maxLength={128} onChange={event => setManual({ ...manual, batch: event.target.value })} />
          <TextField label="Vencimiento del lote de apertura" type="date" min="0001-01-02" max="9999-12-30" value={manual.expiration} onChange={event => setManual({ ...manual, expiration: event.target.value })} />
          <Button type="submit" disabled={!countReady}>Agregar al conteo</Button>
        </fieldset>
      </form>
    </details>
    <Button disabled={disabled} onClick={() => void readFile()}>Descargar plantilla de existencias</Button>
    <input type="file" aria-label="Archivo de existencias iniciales" accept=".xlsx" disabled={disabled || manualDirty || rows.length > 0}
      onChange={event => { const file = event.currentTarget.files?.[0]; if (file) void readFile(file); event.currentTarget.value = '' }} />
    {reading && <p role="status">Procesando la plantilla…</p>}
    {notice && <p role="status">{notice}</p>}
    {(error != null || posting.error != null) && <ApiErrorState error={error ?? posting.error} title="Revisa el archivo o la operación pendiente" />}
    {posting.pending && (posting.verified
      ? <Button onClick={() => void posting.open(finish)}>Actualizar inventario con la apertura confirmada</Button>
      : <Button disabled={!api || posting.busy} onClick={() => void posting.recover()}>Consultar constancia de apertura</Button>)}
    {!posting.pending && rows.length > 0 && <>
      <table><caption>Filas revisadas antes de registrar existencias</caption>
        <thead><tr><th>Código</th><th>Cantidad base</th><th>Costo base</th><th>Lote</th><th>Vence</th><th>Acción</th></tr></thead>
        <tbody>{rows.map((row, index) => <tr key={JSON.stringify([index, row.productCode, row.batchNumber, row.expirationDate])}>
          <td>{row.productCode}</td><td>{decimalLabel(row.quantityBase)}</td><td>{decimalLabel(row.unitCostBase, 2)}</td>
          <td>{row.batchNumber ?? '—'}</td><td>{row.expirationDate ?? '—'}</td><td><Button variant="quiet" disabled={disabled}
            onClick={() => setRows(current => current.filter((_, position) => position !== index))}>Quitar fila {index + 1}</Button></td>
        </tr>)}</tbody>
      </table>
      <TextField label="Referencia del conteo o documento de apertura" disabled={disabled} maxLength={256}
        value={reference} onChange={event => setReference(event.target.value)} />
      <Button disabled={disabled || !reference.trim() || manualDirty} onClick={() => {
        if (api && !disabled) void posting.submit((id, signal) => api.receiveOpening(workspace, reference.trim(), rows, id, signal))
      }}>Confirmar ingreso de existencias iniciales</Button>
    </>}
  </details>
}
