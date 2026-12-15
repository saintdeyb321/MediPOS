import { invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { DatePicker } from '../../shared/ui/TemporalFields'
import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { useEffect, useRef, useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { scopedKey } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import { decimalInput, decimalLabel, maximumMoney, maximumQuantity } from '../../shared/api/decimal'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid } from '../../shared/ui/FormLayout'
import { Modal } from '../../shared/ui/Modal'
import { TextField } from '../../shared/ui/TextField'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { inventoryApi } from './api'
import type { OpeningRow } from './api'

const emptyRow = { productCode: '', quantity: '', cost: '', batch: '', expiration: '' }

export function InventoryOpeningPanel({ blocked, productCode, completed, pendingChange, requirements }: {
  blocked: boolean; productCode?: string; completed?: () => void; pendingChange?: (pending: boolean) => void;
  requirements?: { batch: boolean; expiration: boolean }
}) {
  const workspace = useWorkspace()
  const { http } = useRuntime()
  const api = http && inventoryApi(http)
  const queries = useQueryClient()
  const [open, setOpen] = useState(false)
  const [rows, setRows] = useState<OpeningRow[]>([])
  const [workbook, setWorkbook] = useState(false)
  const [reference, setReference] = useState('')
  const [manual, setManual] = useState(() => ({ ...emptyRow, productCode: productCode ?? '' }))
  const [reading, setReading] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  const read = useRef<AbortController | null>(null)
  useEffect(() => () => read.current?.abort(), [])
  const posting = usePostedDocument(
    `medipos-inventory-opening/${workspace.session.userId}/${workspace.access.membershipId}/${workspace.tenantId}/${workspace.branchId}`,
    (id, signal) => api!.recoverOpening(workspace, id, signal), Boolean(api))
  const denied = [error, posting.error].some(failure => failure instanceof ApiError && [401, 403].includes(failure.status))
  const disabled = !api || denied || blocked || reading || posting.busy || Boolean(posting.pending)
  const quantity = decimalInput(manual.quantity, maximumQuantity, 12)
  const cost = decimalInput(manual.cost, maximumMoney, 4, true)
  const manualDirty = Object.entries(manual).some(([key, value]) => Boolean(value) && !(productCode && key === 'productCode'))
  const countReady = !workbook && !!manual.productCode.trim() && !!quantity && !!cost && rows.length < 200 &&
    (!requirements?.batch || Boolean(manual.batch.trim())) && (!requirements?.expiration || Boolean(manual.expiration))
  useNavigationProtection({ busy: reading || posting.busy, pending: Boolean(posting.pending) })
  useEffect(() => { pendingChange?.(Boolean(posting.pending)) }, [pendingChange, posting.pending])

  function close() {
    setOpen(false)
    setRows([])
    setWorkbook(false)
    setReference('')
    setManual({ ...emptyRow, productCode: productCode ?? '' })
    if (!denied) setError(null)
  }

  function removeRow(index: number) {
    setRows(rows.filter((_, position) => position !== index))
    if (rows.length === 1) setWorkbook(false)
  }

  async function readFile(file?: File) {
    if (!api || disabled || read.current || file && (manualDirty || rows.length > 0)) return
    const controller = new AbortController()
    read.current = controller
    setReading(true)
    setError(null)
    try {
      if (file) {
        const reviewed = await api.previewOpening(workspace, file, controller.signal)
        if (!controller.signal.aborted) {
          setRows(reviewed)
          setWorkbook(reviewed.length > 0)
        }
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
    close()
    setNotice('Existencias iniciales registradas.')
    void invalidateWorkspaceReads(queries, workspace.tenantId, [workspace.branchId], ['stock-availability', 'home-dashboard', 'branch-overview'])
    for (const resource of ['stock', 'inventory-lots', 'inventory-expiring', 'product-search']) {
      void queries.invalidateQueries({ queryKey: scopedKey(workspace, resource) })
    }
    completed?.()
  }

  const fields = <div className="operation-body">
    <p>Registra el conteo por código del negocio y expresa cantidades y costos en unidades base.</p>
    {!posting.pending && !workbook && <details open={productCode ? true : undefined}><summary>Agregar filas manualmente</summary>
      <p>Para medicamentos, indica el lote y el vencimiento.</p>
      <form onSubmit={event => {
        event.preventDefault()
        if (disabled || !countReady || !quantity || !cost) return
        setRows(current => [...current, { productCode: manual.productCode.trim(), quantityBase: quantity, unitCostBase: cost,
          batchNumber: manual.batch.trim() || null, expirationDate: manual.expiration || null }])
        setManual({ ...emptyRow, productCode: productCode ?? '' })
      }}>
        <fieldset disabled={disabled}><legend>Fila de apertura</legend><FormGrid columns={3}>
          <TextField label="Código del producto" value={manual.productCode} readOnly={Boolean(productCode)} maxLength={64} required onChange={event => setManual({ ...manual, productCode: event.target.value })} />
          <QuantityField label="Cantidad inicial en unidades base" value={manual.quantity} maxLength={40} required onChange={event => setManual({ ...manual, quantity: event.target.value })} />
          <MoneyField allowZero internal label="Costo por unidad base" value={manual.cost} maxLength={24} required onChange={event => setManual({ ...manual, cost: event.target.value })} />
          <TextField label="Lote de apertura" required={requirements?.batch} value={manual.batch} maxLength={128} onChange={event => setManual({ ...manual, batch: event.target.value })} />
          <DatePicker label="Vencimiento del lote de apertura" required={requirements?.expiration} min="0001-01-02" max="9999-12-30" value={manual.expiration} onChange={event => setManual({ ...manual, expiration: event.target.value })} />
          <Button type="submit" disabled={!countReady}>Agregar al conteo</Button>
        </FormGrid></fieldset>
      </form>
    </details>}
    {!productCode && !posting.pending && <div className="operation-actions">
      <TextField type="file" label="Archivo de existencias iniciales" accept=".xlsx" disabled={disabled || manualDirty || rows.length > 0}
        onChange={event => { const file = event.currentTarget.files?.[0]; if (file) void readFile(file); event.currentTarget.value = '' }} />
      <Button variant="secondary" disabled={disabled} onClick={() => void readFile()}>Descargar plantilla de existencias</Button>
    </div>}
    {workbook && !posting.pending && <p className="data-caption">Retira las filas del Excel antes de cambiar a captura manual.</p>}
    {reading && <p role="status">Procesando la plantilla…</p>}
    {(error != null || posting.error != null) && <ApiErrorState error={error ?? posting.error} title="Revisa el archivo o la operación pendiente" />}
    {posting.pending && (posting.verified
      ? <Button onClick={() => void posting.open(finish)}>Actualizar inventario con la apertura confirmada</Button>
      : <Button disabled={!api || posting.busy} onClick={() => void posting.recover()}>Consultar constancia de apertura</Button>)}
    {rows.length > 0 && <>
      <DataTable label="Filas de apertura para revisar"><caption>Filas revisadas antes de registrar existencias</caption>
        <thead><tr><th scope="col">Código</th><th scope="col" className="table-number">Cantidad base</th><th scope="col" className="table-number">Costo base</th><th scope="col">Lote</th><th scope="col">Vence</th><th scope="col">Acción</th></tr></thead>
        <tbody>{rows.map((row, index) => <tr key={JSON.stringify([index, row.productCode, row.batchNumber, row.expirationDate])}>
          <td>{row.productCode}</td><td className="table-number">{decimalLabel(row.quantityBase)}</td><td className="table-number">{decimalLabel(row.unitCostBase, 4)}</td>
          <td>{row.batchNumber ?? '—'}</td><td>{row.expirationDate ?? '—'}</td><td><Button variant="quiet" disabled={disabled}
            onClick={() => removeRow(index)}>Quitar fila {index + 1}</Button></td>
        </tr>)}</tbody>
      </DataTable>
      <TextField label="Referencia del conteo o documento de apertura" disabled={disabled} maxLength={256}
        value={reference} onChange={event => setReference(event.target.value)} />
      <FormFooter docked><Button disabled={disabled || !reference.trim() || manualDirty} onClick={() => {
        if (api && !disabled) void posting.submit((id, signal) => api.receiveOpening(workspace, reference.trim(), rows, id, signal))
      }}>Confirmar ingreso de existencias iniciales</Button></FormFooter>
    </>}
    </div>
  if (productCode) return fields
  return <>
    <Button variant={posting.pending ? 'primary' : 'secondary'} disabled={!api || (blocked || denied) && !posting.pending}
      data-recovery-focus={posting.pending ? true : undefined} onClick={() => { setNotice(''); setOpen(true) }}>
      {posting.pending ? 'Revisar apertura pendiente' : 'Registrar existencias iniciales'}
    </Button>
    {!open && notice && <p role="status">{notice}</p>}
    <Modal open={open} title="Apertura de existencias" size="lg" dockedActions onClose={close} onRecoveryClose={() => setOpen(false)}
      busy={reading || posting.busy} recovery={Boolean(posting.pending)} trackNavigation={false}>{fields}</Modal>
  </>
}
