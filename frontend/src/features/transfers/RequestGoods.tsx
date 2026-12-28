import { useState } from 'react'
import { skipToken, useQuery } from '@tanstack/react-query'
import { Pencil, Trash2, Truck } from 'lucide-react'
import { ApiErrorState, isUuid, useRuntime, useWorkspace } from '../access'
import type { Branch } from '../access'
import { catalogApi, InlineProductLookup } from '../catalog'
import { readAvailability } from '../../shared/api/availability'
import { scopedKey, tenantKey } from '../../shared/api/contracts'
import { compare, decimalLabel, zero } from '../../shared/api/decimal'
import { Button, IconButton } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { Modal } from '../../shared/ui/Modal'
import { QuantityField } from '../../shared/ui/NumericFields'
import { SelectField } from '../../shared/ui/TextField'
import { equalId } from './api'
import type { DirectTransferLine, TransferLineInput } from './api'
import { TransferLotPicker } from './DispatchGoods'
import { requestLine, total, usableAccess, validRequest } from './model'
import type { RequestLine } from './model'
import { TransferProgress } from './TransferProgress'

const requestSteps = ['Sucursales', 'Productos', 'Revisión'] as const
const sendSteps = ['Sucursales', 'Productos', 'Lotes y envío'] as const
const lineKey = (line: RequestLine) => line.input.businessProductId + '/' + line.input.productUnitId

export function RequestGoods({ branches, mode, disabled, busy, pending, create, send, cancel, feedback }: {
  branches: readonly Branch[]; mode: 'request' | 'send'; disabled: boolean; busy: boolean; pending: boolean; cancel: () => void
  create: (source: string, lines: TransferLineInput[]) => void; send: (destination: string, lines: DirectTransferLine[]) => void; feedback: React.ReactNode
}) {
  const w = useWorkspace()
  const direct = mode === 'send'
  const steps = direct ? sendSteps : requestSteps
  const { http, service } = useRuntime()
  const [step, setStep] = useState(0)
  const [sourceId, setSource] = useState('')
  const [productId, selectProduct] = useState('')
  const [unitId, setUnitId] = useState('')
  const [quantity, setQuantity] = useState('')
  const [editing, setEditing] = useState('')
  const [lines, setLines] = useState<RequestLine[]>([])
  const sources = branches.filter(branch => !equalId(branch.id, w.branchId) && equalId(branch.legalEntityId, w.branch.legalEntityId))
  const otherBranch = sources.find(branch => equalId(branch.id, sourceId))
  const source = direct ? w.branch : otherBranch
  const destination = direct ? otherBranch : w.branch
  const scope = source && isUuid(source.id) ? { tenantId: w.tenantId, branchId: source.id } : null
  const audience = [w.session.userId, w.access.membershipId]
  const product = useQuery({
    queryKey: scopedKey(w, 'catalog-detail', ...audience, productId),
    queryFn: http && isUuid(productId) && step === 1
      ? ({ signal }) => catalogApi(http).detail(w, productId, signal) : skipToken,
    retry: false,
  })
  const sourceAccess = useQuery({
    queryKey: scope ? scopedKey(scope, 'transfer-access', ...audience) : tenantKey(w, 'transfer-unselected-source-access', ...audience),
    queryFn: scope && step > 0 ? ({ signal }) => service.access(scope.tenantId, scope.branchId, signal) : skipToken,
    retry: false, staleTime: 0,
  })
  const sourceRole = sourceAccess.data?.context?.role
  const canSeeStock = scope !== null && !sourceAccess.isError && !sourceAccess.isFetching && usableAccess(sourceAccess.data, w, scope.branchId) &&
    (sourceRole === 'owner' || sourceRole === 'pharmacist')
  const ids = [...new Set([...lines.map(line => line.input.businessProductId), ...(productId ? [productId] : [])])].sort()
  const stock = useQuery({
    queryKey: scope ? scopedKey(scope, 'stock-availability', ...audience, 'transfer-request', ids)
      : tenantKey(w, 'transfer-unselected-source-stock', ...audience),
    queryFn: http && scope && canSeeStock && ids.length && step > 0
      ? async ({ signal }) => (await Promise.all(Array.from({ length: Math.ceil(ids.length / 50) }, (_, index) =>
        readAvailability(http, scope, scope.branchId, { ids: ids.slice(index * 50, index * 50 + 50), activeOnly: true }, signal)))).flat()
      : skipToken,
    retry: false, staleTime: 0,
  })
  const visibleUnits = !product.isError ? product.data?.units.filter(unit => unit.isActive) ?? [] : []
  const selection = unitId || (visibleUnits.length === 1 ? visibleUnits[0]!.id : '')
  const candidate = product.data && requestLine(product.data, visibleUnits.find(unit => equalId(unit.id, selection)), quantity)
  const candidates = candidate ? (editing ? lines.map(line => lineKey(line) === editing ? candidate : line) : [...lines, candidate]) : []
  function sufficient(rows: readonly RequestLine[]) {
    if (!scope || !sourceAccess.isSuccess || sourceAccess.isFetching) return false
    if (!canSeeStock) return true
    if (!stock.isSuccess || stock.isFetching) return false
    return rows.every(row => {
      const id = row.input.businessProductId
      const available = stock.data.find(item => equalId(item.businessProductId, id))?.sellableStockBase ?? zero
      const requested = total(rows.filter(line => line.input.businessProductId === id).map(line => line.base))
      return compare(available, requested) >= 0
    })
  }
  function resetLine() { selectProduct(''); setUnitId(''); setQuantity(''); setEditing('') }
  const canReview = !disabled && !productId && validRequest(lines) && sufficient(lines)
  return <Modal open size="lg" icon={Truck} title={direct ? 'Enviar productos' : 'Solicitar productos'} onClose={cancel}
    busy={busy} recovery={pending} compactFeedback cancelLabel="Cancelar" dismissOnEscape progress={<TransferProgress steps={steps} active={step} />}
    footer={<>
      {step > 0 && <Button variant="secondary" disabled={disabled} onClick={() => setStep(step - 1)}>Anterior</Button>}
      {step === 0 && <Button disabled={disabled || !scope || !destination} onClick={() => setStep(1)}>Siguiente</Button>}
      {step === 1 && <Button disabled={!canReview} onClick={() => setStep(2)}>{direct ? 'Elegir lotes' : 'Revisar solicitud'}</Button>}
      {step === 2 && !direct && <Button disabled={!canReview || !source} onClick={() => { if (source && canReview) create(source.id, lines.map(row => row.input)) }}>Enviar solicitud</Button>}
    </>}>
    <section className="transfer-lines operation-body" aria-label={steps[step]}>
      {feedback}
      {step === 0 ? <FormGrid>
        <SelectField label={direct ? 'Sucursal de destino' : 'Sucursal de origen'} value={sourceId} disabled={disabled} onChange={event => setSource(event.target.value)}>
          <option value="">{direct ? 'Elige el destino' : 'Elige el origen'}</option>
          {sources.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
        </SelectField>
        <ReadOnlyFields columns={1} entries={[[ direct ? 'Sucursal de origen' : 'Sucursal de destino', w.branch.name ]]} />
        {!sources.length && <p>No hay otra sucursal con la misma razón social.</p>}
      </FormGrid> : <>
        <ReadOnlyFields columns={2} entries={[[ 'Origen', source?.name ?? '—' ], [ 'Destino', destination?.name ?? '—' ]]} />
        {sourceAccess.isError && <ApiErrorState error={sourceAccess.error} title="No pudimos verificar el acceso al origen" retry={() => void sourceAccess.refetch()} />}
        {canSeeStock && stock.isError && <ApiErrorState error={stock.error} title="No pudimos consultar las existencias del origen" retry={() => void stock.refetch()} />}
        {(sourceAccess.isFetching || canSeeStock && stock.isFetching) && <p role="status">Consultando disponibilidad…</p>}
        {sourceAccess.isSuccess && !sourceAccess.isFetching && !canSeeStock && <p>El equipo de origen verificará las existencias al despachar.</p>}
        {step === 1 && <>
          <InlineProductLookup disabled={disabled || Boolean(productId) || lines.length >= 200} onSelect={({ id }) => selectProduct(id)} />
          {productId && <div className="transfer-line-picker operation-body">
            {product.isPending && <p role="status">Consultando producto…</p>}
            {product.isError && <ApiErrorState error={product.error} retry={() => void product.refetch()} />}
            {product.data && !product.isError && <>
              <h3>{product.data.product.name}</h3>
              <FormGrid>
                <SelectField label="Presentación" value={selection} disabled={disabled} onChange={event => setUnitId(event.target.value)}>
                  <option value="">Elige una presentación</option>
                  {visibleUnits.map(unit => <option key={unit.id} value={unit.id}>{unit.name}</option>)}
                </SelectField>
                <QuantityField label="Cantidad" fullWidth restrictCharacters value={quantity} disabled={disabled} maxLength={60}
                  onChange={event => setQuantity(event.target.value)} />
              </FormGrid>
              {candidate && <p>Equivale a {decimalLabel(candidate.base)} unidades base.</p>}
              {candidate && !validRequest(candidates) && <p className="field-error">Esta presentación ya figura en la solicitud.</p>}
              {candidate && canSeeStock && stock.isSuccess && !stock.isFetching && !sufficient(candidates) &&
                <p className="field-error">La cantidad supera el stock vendible del origen.</p>}
            </>}
            <div className="operation-actions">
              <Button variant="secondary" disabled={disabled} onClick={resetLine}>Descartar edición</Button>
              <Button disabled={disabled || !candidate || !validRequest(candidates) || !sufficient(candidates)}
                onClick={() => { setLines(candidates); resetLine() }}>{editing ? 'Guardar partida' : 'Agregar partida'}</Button>
            </div>
          </div>}
        </>}
        <DataTable label="Partidas de la transferencia" density="compact" contained>
          <thead><tr><th scope="col">Producto</th><th scope="col">Presentación</th><th scope="col" className="table-number">Cantidad</th>
            {canSeeStock && <th scope="col" className="table-number">Disponible en origen (base)</th>}
            {step === 1 && <th scope="col" className="table-action">Acciones</th>}</tr></thead>
          <tbody>
            {!lines.length && <tr><td colSpan={5}>Busca un producto para agregar la primera partida.</td></tr>}
            {lines.map(line => <tr key={lineKey(line)}><th scope="row">{line.name}</th><td>{line.unit}</td><td className="table-number">{decimalLabel(line.input.quantity)}</td>
              {canSeeStock && <td className="table-number">{stock.isSuccess && !stock.isFetching
                ? decimalLabel(stock.data.find(row => equalId(row.businessProductId, line.input.businessProductId))?.sellableStockBase ?? zero)
                : '—'}</td>}
              {step === 1 && <td className="table-action"><div className="operation-actions">
                <IconButton label={'Editar ' + line.name} disabled={disabled || Boolean(productId)}
                  onClick={() => { setEditing(lineKey(line)); selectProduct(line.input.businessProductId); setUnitId(line.input.productUnitId); setQuantity(decimalLabel(line.input.quantity)) }}><Pencil size={16} /></IconButton>
                <IconButton label={'Quitar ' + line.name} disabled={disabled || Boolean(productId)}
                  onClick={() => setLines(lines.filter(other => other !== line))}><Trash2 size={16} /></IconButton>
              </div></td>}
            </tr>)}
          </tbody>
        </DataTable>
        {step === 2 && !direct && <p>La solicitud se enviará al origen para su aprobación y despacho.</p>}
        {step === 2 && direct && destination && <TransferLotPicker
          lines={lines.map(line => ({ id: lineKey(line), businessProductId: line.input.businessProductId,
            unitNameSnapshot: line.unit, requestedBaseQuantity: line.base }))}
          sourceId={w.branchId} sourceName={w.branch.name} destinationName={destination.name}
          active={!pending} disabled={disabled || !canReview}
          dispatch={allocations => send(destination.id, lines.map(line => ({
            ...line.input, lots: allocations.filter(row => row.transferLineId === lineKey(line))
              .map(({ inventoryLotId, quantityBase }) => ({ inventoryLotId, quantityBase })),
          })))} />}
      </>}
    </section>
  </Modal>
}
