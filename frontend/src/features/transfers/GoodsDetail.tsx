import { useState } from 'react'
import { Link } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { ProductLabel } from '../catalog'
import { scopedKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { FormFooter, FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { TextField } from '../../shared/ui/TextField'
import type { DispatchSelection, GoodsAction, ReceiptSelection, Transfer } from './api'
import { equalId, stateLabel } from './api'
import { goodsPermissions } from './model'
import { DispatchGoods } from './DispatchGoods'
import { ReceiveGoods } from './ReceiveGoods'

interface Props { transfer: Transfer; locked: boolean; transition: (action: Exclude<GoodsAction, 'create'>, input?: string | DispatchSelection[] | ReceiptSelection[], observation?: string, ownerExceptionReason?: string) => void }
const eventLabel = { requested: 'Solicitud', approved: 'Aprobación', dispatched: 'Despacho', received: 'Recepción', cancelled: 'Cancelación' }

export function GoodsDetail({ transfer: t, locked, transition }: Props) {
  const w = useTenantWorkspace()
  const { service } = useRuntime()
  const [reason, setReason] = useState('')
  const [task, setTask] = useState<'approve' | 'cancel' | 'dispatch' | 'receive' | null>(null)
  const [lotEditorOpened, setLotEditorOpened] = useState(false)
  const actionNeeded = t.status !== 'received' && t.status !== 'cancelled'
  const source = useQuery({
    queryKey: scopedKey({ ...w, branchId: t.sourceBranchId }, 'transfer-access', w.session.userId, w.access.membershipId),
    queryFn: ({ signal }) => service.access(w.tenantId, t.sourceBranchId, signal),
    enabled: actionNeeded && w.viewReady !== false, retry: false, staleTime: 0,
  })
  const destination = useQuery({
    queryKey: scopedKey({ ...w, branchId: t.destinationBranchId }, 'transfer-access', w.session.userId, w.access.membershipId),
    queryFn: ({ signal }) => service.access(w.tenantId, t.destinationBranchId, signal),
    enabled: actionNeeded && w.viewReady !== false, retry: false, staleTime: 0,
  })
  const sourceAccess = source.isError || source.isFetching ? undefined : source.data
  const targetAccess = destination.isError || destination.isFetching ? undefined : destination.data
  const allowed = goodsPermissions(t, w, sourceAccess, targetAccess)
  const atSource = Boolean(w.branchId && equalId(w.branchId, t.sourceBranchId))
  const atTarget = Boolean(w.branchId && equalId(w.branchId, t.destinationBranchId))
  const permissions = goodsPermissions(t, w, atSource ? sourceAccess : undefined, atTarget ? targetAccess : undefined)
  const dispatchedBy = t.events.find(event => event.eventType === 'dispatched')?.actorId
  const ownDispatch = Boolean(dispatchedBy && equalId(dispatchedBy, w.session.userId))
  const canReceive = !ownDispatch || w.access.role === 'owner'
  const nextBranch = allowed.approve || allowed.dispatch ? t.sourceBranchId : allowed.receive && canReceive ? t.destinationBranchId : null
  const showSwitch = nextBranch && !locked && nextBranch !== w.branchId
  const label = (id: string) => <ProductLabel id={id} administrative={!w.branchId && w.access.role === 'owner'} />
  const hasDifferences = t.status === 'received' && t.allocations.some(row => row.differenceBase && decimalLabel(row.differenceBase) !== '0')
  const status = hasDifferences ? 'Recibida con diferencias' : stateLabel[t.status]
  return <section className="operation-body" aria-label="Detalle de productos">
    <ReadOnlyFields columns={3} entries={[
      ['Origen', t.sourceBranchName], ['Destino', t.destinationBranchName],
      ['Estado', <Badge tone={hasDifferences ? 'warning' : t.status === 'received' ? 'success' : 'info'}>{status}</Badge>],
      [t.events[0]?.eventType === 'dispatched' ? 'Enviada' : 'Solicitada', <DateText value={t.requestedAt} />], ['Última actualización', <DateText value={t.updatedAt} />],
    ]} />
    <DataTable label="Productos de la transferencia" density="compact" contained>
      <thead><tr><th scope="col">Producto</th><th scope="col">Presentación</th><th scope="col">Cantidad</th><th scope="col">Unidades base</th></tr></thead>
      <tbody>{t.lines.map(line => <tr key={line.id}><th scope="row">{label(line.businessProductId)}</th><td>{line.unitNameSnapshot}</td>
        <td>{decimalLabel(line.requestedQuantity)}</td><td>{decimalLabel(line.requestedBaseQuantity)}</td></tr>)}</tbody>
    </DataTable>
    {!!t.allocations.length && <InfoAccordion heading="Lotes y recepción" description={`${t.allocations.length} lotes asignados`}>
      <DataTable label="Lotes y recepción" density="compact" contained>
        <thead><tr><th scope="col">Producto</th><th scope="col">Lote</th><th scope="col">Vencimiento</th><th scope="col">Despachado</th><th scope="col">Recibido</th><th scope="col">Diferencia</th></tr></thead>
        <tbody>{t.allocations.map(row => <tr key={row.id}><th scope="row">{label(row.businessProductId)}</th><td>{row.batchNumber ?? 'Sin número'}</td>
          <td><DateText value={row.hasEffectiveExpiration ? row.effectiveExpirationDate : row.expirationDate} dateOnly /></td>
          <td>{decimalLabel(row.dispatchedQuantityBase)} base</td>
          <td>{row.receivedQuantityBase === null ? 'Pendiente' : decimalLabel(row.receivedQuantityBase) + ' base'}</td>
          <td>{row.differenceBase === null ? '—' : decimalLabel(row.differenceBase) + ' base'}</td></tr>)}</tbody>
      </DataTable>
    </InfoAccordion>}
    <InfoAccordion heading="Seguimiento" description={`Estado actual: ${status}`}>
      <DataTable label="Seguimiento de la transferencia" density="compact" contained>
        <thead><tr><th scope="col">Acción</th><th scope="col">Fecha</th><th scope="col">Registrada por</th><th scope="col">Motivo</th></tr></thead>
        <tbody>{t.events.map(event => <tr key={event.id}><th scope="row">{eventLabel[event.eventType]}</th>
          <td><DateText value={event.occurredAt} /></td><td>{equalId(event.actorId, w.session.userId) ? 'Tú' : 'Otro operador'}</td><td>{event.reason ?? '—'}</td></tr>)}</tbody>
      </DataTable>
    </InfoAccordion>
    {t.status === 'in_transit' && !canReceive && <p>Otra persona autorizada debe recibir este envío.</p>}
    {actionNeeded && !locked && (source.isFetching || destination.isFetching) && <p role="status">Comprobando acciones disponibles…</p>}
    {actionNeeded && source.isError && <ApiErrorState error={source.error} title="No pudimos comprobar el acceso al origen" retry={() => void source.refetch()} />}
    {actionNeeded && destination.isError && <ApiErrorState error={destination.error} title="No pudimos comprobar el acceso al destino" retry={() => void destination.refetch()} />}
    {showSwitch && <div><Link className="button secondary" to={`/boticas/${w.tenantId}/sucursales/${nextBranch}/transferencias?goodsId=${t.id}`}>
      Ir a {nextBranch === t.sourceBranchId ? t.sourceBranchName : t.destinationBranchName}
    </Link></div>}
    {!task && <div className="operation-actions">
      {permissions.approve && <Button disabled={locked} onClick={() => setTask('approve')}>Aprobar solicitud</Button>}
      {permissions.dispatch && <Button disabled={locked} onClick={() => { setLotEditorOpened(true); setTask('dispatch') }}>Preparar despacho</Button>}
      {permissions.receive && canReceive && <Button disabled={locked} onClick={() => { setLotEditorOpened(true); setTask('receive') }}>Registrar recepción</Button>}
      {permissions.cancel && <Button variant="secondary" disabled={locked} onClick={() => setTask('cancel')}>{t.status === 'requested' && atSource ? 'Rechazar solicitud' : 'Cancelar transferencia'}</Button>}
    </div>}
    {task === 'approve' && permissions.approve && <div className="transfer-line-picker operation-body">
      <p>Confirma la aprobación para que {t.sourceBranchName} pueda despachar los productos.</p>
      <FormFooter docked><Button disabled={locked} onClick={() => transition('approve')}>Confirmar aprobación</Button></FormFooter>
    </div>}
    {task === 'cancel' && permissions.cancel && <div className="transfer-line-picker operation-body">
      <FormGrid columns={1}><TextField label={t.status === 'requested' && atSource ? 'Motivo de rechazo' : 'Motivo de cancelación'} value={reason} disabled={locked} maxLength={512}
        onChange={event => setReason(event.target.value)} /></FormGrid>
      <FormFooter docked><Button variant="danger" disabled={locked || !reason.trim()} onClick={() => transition('cancel', reason.trim())}>Confirmar {t.status === 'requested' && atSource ? 'rechazo' : 'cancelación'}</Button></FormFooter>
    </div>}
    {lotEditorOpened && atSource && t.status === 'approved' && <div hidden={task !== 'dispatch' || !permissions.dispatch} className="transfer-line-picker">
      <DispatchGoods transfer={t} active={task === 'dispatch' && permissions.dispatch} disabled={locked || !permissions.dispatch} dispatch={rows => transition('dispatch', rows)} />
    </div>}
    {lotEditorOpened && atTarget && t.status === 'in_transit' && <div hidden={task !== 'receive' || !permissions.receive} className="transfer-line-picker">
      <ReceiveGoods transfer={t} active={task === 'receive' && permissions.receive && canReceive} disabled={locked || !permissions.receive || !canReceive} ownerException={ownDispatch}
        receive={(rows, observation, exceptionReason) => transition('receive', rows, observation, exceptionReason)} />
    </div>}
    {task && <div><Button variant="quiet" disabled={locked} onClick={() => setTask(null)}>Volver a las acciones</Button></div>}
  </section>
}
