import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { scopedKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { Button } from '../../shared/ui/Button'
import { TextField } from '../../shared/ui/TextField'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { inventoryApi } from './api'
import type { OpeningRow } from './api'

export function InventoryOpeningPanel({ blocked }: { blocked: boolean }) {
  const workspace = useWorkspace()
  const { http } = useRuntime()
  const api = http && inventoryApi(http)
  const queries = useQueryClient()
  const [rows, setRows] = useState<OpeningRow[]>([])
  const [reference, setReference] = useState('')
  const [reading, setReading] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  const read = useRef<AbortController | null>(null)
  useEffect(() => () => read.current?.abort(), [])
  const posting = usePostedDocument(
    `medipos-inventory-opening/${workspace.session.userId}/${workspace.access.membershipId}/${workspace.tenantId}/${workspace.branchId}`,
    (id, signal) => api!.recoverOpening(workspace, id, signal), Boolean(api))
  const disabled = !api || blocked || reading || posting.busy || Boolean(posting.pending)
  useNavigationProtection({ busy: reading || posting.busy, pending: Boolean(posting.pending), dirty: rows.length > 0 && !posting.pending })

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
    setNotice('Existencias iniciales registradas.')
    for (const resource of ['stock', 'inventory-lots', 'inventory-expiring', 'product-search']) {
      void queries.invalidateQueries({ queryKey: scopedKey(workspace, resource) })
    }
  }

  return <details open={posting.pending ? true : undefined}>
    <summary>Registrar existencias iniciales</summary>
    <p>Usa la plantilla de conteo. Escribe cantidad y costo por unidad base como texto con punto decimal.</p>
    <Button disabled={disabled} onClick={() => void readFile()}>Descargar plantilla de existencias</Button>
    <input type="file" aria-label="Archivo de existencias iniciales" accept=".xlsx" disabled={disabled}
      onChange={event => { const file = event.currentTarget.files?.[0]; if (file) void readFile(file); event.currentTarget.value = '' }} />
    {reading && <p role="status">Procesando la plantilla…</p>}
    {notice && <p role="status">{notice}</p>}
    {(error != null || posting.error != null) && <ApiErrorState error={error ?? posting.error} title="Revisa el archivo o la operación pendiente" />}
    {posting.pending && (posting.verified
      ? <Button onClick={() => void posting.open(finish)}>Actualizar inventario con la apertura confirmada</Button>
      : <Button disabled={!api || posting.busy} onClick={() => void posting.recover()}>Consultar constancia de apertura</Button>)}
    {!posting.pending && rows.length > 0 && <>
      <table><caption>Filas revisadas antes de registrar existencias</caption>
        <thead><tr><th>Código</th><th>Cantidad base</th><th>Costo base</th><th>Lote</th><th>Vence</th></tr></thead>
        <tbody>{rows.map(row => <tr key={JSON.stringify([row.productCode, row.batchNumber, row.expirationDate])}>
          <td>{row.productCode}</td><td>{decimalLabel(row.quantityBase)}</td><td>{decimalLabel(row.unitCostBase, 2)}</td>
          <td>{row.batchNumber ?? '—'}</td><td>{row.expirationDate ?? '—'}</td>
        </tr>)}</tbody>
      </table>
      <TextField label="Referencia del conteo o documento de apertura" disabled={disabled} maxLength={256}
        value={reference} onChange={event => setReference(event.target.value)} />
      <Button disabled={disabled || !reference.trim()} onClick={() => {
        if (api && !disabled) void posting.submit((id, signal) => api.receiveOpening(workspace, reference.trim(), rows, id, signal))
      }}>Confirmar ingreso de existencias iniciales</Button>
    </>}
  </details>
}
