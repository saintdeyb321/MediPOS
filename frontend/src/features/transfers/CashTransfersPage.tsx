import { useCallback, useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ArrowDownToLine, ArrowUpFromLine, Banknote, Eye } from 'lucide-react'
import { skipToken, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { ChooseOperationBranch } from '../branches'
import { ApiError } from '../../shared/api/http'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { commercialMoneyInput, compare, decimalLabel } from '../../shared/api/decimal'
import { invalidateTenantResources, invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { FormFooter, FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { Modal } from '../../shared/ui/Modal'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { Notice } from '../../shared/ui/Notice'
import { MoneyField } from '../../shared/ui/NumericFields'
import { PageControls } from '../../shared/ui/PageControls'
import { EmptyState } from '../../shared/ui/States'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { equalId } from './api'
import type { TransferGroup } from './api'
import { cashRequestSettled, cashSettled, cashTransfersApi } from './cashApi'
import type { CashDirectoryRow, CashRequest, CashTransfer } from './cashApi'
import { CashSelection } from './CashSelection'
import { difference } from './model'
import { TransferRecovery } from './TransferRecovery'
import { TransferDirectory, nextTransferAction } from './TransferDirectory'
import { useTransferCounterparts } from './useTransferCounterparts'
import { useTrackedTransfer } from './useTrackedTransfer'
import { useTransferCash } from './useTransferCash'
import '../../shared/styles/operations.css'
import './transfers.css'

const requestLabels = { requested: 'Por aprobar', approved: 'Por enviar', rejected: 'Rechazada' } as const
const amountLabel = (amount: CashTransfer['amount']) => 'S/ ' + decimalLabel(amount, 2)

export function CashTransfersPage() {
  const w = useTenantWorkspace()
  if (w.access.role !== 'owner' && w.access.role !== 'cashier') return <Notice tone="warning">Tu rol no tiene acceso a transferencias de efectivo.</Notice>
  return <CashTransfersWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}

function CashTransfersWorkspace() {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const client = useQueryClient()
  const [params] = useSearchParams()
  const [destination, setDestination] = useState('')
  const [amountText, setAmountText] = useState('')
  const [status, setStatus] = useState<TransferGroup>('pending')
  const [ownerExceptionReason, setOwnerExceptionReason] = useState('')
  const [countText, setCountText] = useState('')
  const [resolution, setResolution] = useState('')
  const [offset, setOffset] = useState(0)
  const [mode, setMode] = useState<'request' | 'send' | null>(() => w.branchId && params.has('nueva')
    ? params.get('nueva') === 'request' ? 'request' : 'send' : null)
  const [choosingBranch, setChoosingBranch] = useState<'request' | 'send' | null>(null)
  const [linked, setLinked] = useState<CashRequest | null>(null)
  const [rejecting, setRejecting] = useState(false)
  const [rejection, setRejection] = useState('')
  const api = useMemo(() => http ? cashTransfersApi(http) : null, [http])
  const scope = w.branchId ? { tenantId: w.tenantId, branchId: w.branchId } : null
  const tenantId = w.tenantId
  const read = useCallback((id: string, signal: AbortSignal) => {
    if (!api) throw new ApiError(0, 'client.https_required')
    return api.read({ tenantId }, id, signal)
  }, [api, tenantId])
  const verified = useCallback((value: CashTransfer) => {
    void invalidateTenantResources(client, w.tenantId, ['cash-transfers'])
    void invalidateWorkspaceReads(client, w.tenantId, [value.sourceBranchId, value.destinationBranchId],
      ['branch-overview', 'transfer-cash-status', 'transfer-cash-choices', 'current-cash', 'cash-status', 'active-cash'])
  }, [client, w.tenantId])
  const tracked = useTrackedTransfer('cashTransfer', read, cashSettled, verified, undefined, scope ? {
    storageKey: `medipos-cash-dispatch/${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${scope.branchId}`,
    recover: (id, signal) => api!.recoverDispatch(scope, id, w.session.userId, signal),
  } : undefined)
  const readRequest = useCallback((id: string, signal: AbortSignal) => {
    if (!api) throw new ApiError(0, 'client.https_required')
    return api.readRequest({ tenantId }, id, signal)
  }, [api, tenantId])
  const verifyRequest = useCallback(() => {
    void invalidateTenantResources(client, w.tenantId, ['cash-transfers'])
  }, [client, w.tenantId])
  const requests = useTrackedTransfer('cashRequest', readRequest, cashRequestSettled, verifyRequest,
    (value, action) => action !== 'create' && value.status !== 'requested' && value.status !== action, scope ? {
    storageKey: 'medipos-cash-request/' + [w.session.userId, w.access.membershipId, w.tenantId, scope.branchId].join('/'),
    recover: (id, signal) => api!.recoverRequest(scope, id, w.session.userId, signal),
  } : undefined)
  const request = requests.record
  const locked = tracked.locked || requests.locked
  useNavigationProtection({ busy: tracked.busy || requests.busy, pending: Boolean(tracked.pending || requests.pending) })
  const t = tracked.record
  const canOperate = w.viewReady !== false && w.access.membershipIsActive &&
    Boolean(scope && (w.access.role === 'owner' || w.access.branchAssigned && w.access.withinSchedule))
  const ownDispatch = Boolean(t && equalId(t.dispatchedByActorId, w.session.userId))
  const canHandleReceipt = !ownDispatch || w.access.role === 'owner'
  const receiveHere = Boolean(canOperate && t?.status === 'in_transit' && w.branchId && equalId(t.destinationBranchId, w.branchId))
  const showForm = mode !== null && !t && !request && Boolean(scope && w.branch && w.viewReady !== false)
  const showDetail = !showForm && Boolean(t || tracked.id || tracked.keyedCreation)
  const showRequest = !showForm && !showDetail && Boolean(request || requests.id || requests.keyedCreation)
  const cash = useTransferCash(canOperate && (showForm && mode === 'send' || receiveHere))
  const cashSessionId = cash.session?.cashSessionId
  const balance = useQuery({
    queryKey: scope && cashSessionId ? scopedKey(scope, 'transfer-cash-balance', w.session.userId, w.access.membershipId, cashSessionId)
      : ['transfer-cash-balance-unselected'],
    queryFn: api && scope && cashSessionId && showForm && mode === 'send' ? ({ signal }) => api.balance(scope, cashSessionId, signal) : skipToken,
    retry: false,
  })
  const branches = useBranchDirectory(w.tenantId, w.session)
  const audience = [w.session.userId, w.access.membershipId, status, offset]
  const history = useQuery({
    queryKey: scope ? scopedKey(scope, 'cash-transfers', ...audience) : consolidatedKey(w, 'cash-transfers', ...audience),
    queryFn: async ({ signal }) => {
      const page = await api!.directory(w, scope?.branchId ?? null, status, offset, signal)
      if (page.requestsAvailable) return page
      const legacy = await api!.history(w, scope?.branchId ?? null, status, offset, signal)
      return { ...legacy, requestsAvailable: false, items: legacy.items.map(({ transfer, sourceBranchName, destinationBranchName }): CashDirectoryRow => ({
        id: transfer.id, sourceBranchId: transfer.sourceBranchId, destinationBranchId: transfer.destinationBranchId,
        amount: transfer.amount, date: transfer.dispatchedAt, status: transfer.status, sourceBranchName, destinationBranchName,
        requestId: null, transferId: transfer.id, hasDifference: transfer.discrepancyCount != null, dispatchedBy: transfer.dispatchedByActorId,
      })) }
    },
    enabled: Boolean(api && w.viewReady !== false && (scope || w.access.role === 'owner')), retry: false,
  })
  const counterparts = useTransferCounterparts(canOperate && (showForm || showDetail || showRequest))
  const destinations = counterparts.isSuccess ? counterparts.data : []
  const destinationName = destinations.find(row => equalId(row.id, linked?.destinationBranchId ?? destination))?.name
  const selectedRow = history.data?.items.find(row => t && row.transferId && equalId(row.transferId, t.id))
  const trace = useQuery({
    queryKey: consolidatedKey(w, 'cash-transfer-request-link', w.session.userId, w.access.membershipId, t?.id),
    queryFn: api && t && history.data?.requestsAvailable ? ({ signal }) => api.linkedRequest(w, t.id, signal) : skipToken,
    retry: false,
  })
  const branchName = (id: string) => {
    const row = history.data?.items.find(item => equalId(item.sourceBranchId, id) || equalId(item.destinationBranchId, id))
    return row ? equalId(row.sourceBranchId, id) ? row.sourceBranchName : row.destinationBranchName
      : destinations.find(item => equalId(item.id, id))?.name ?? branches.data?.find(item => equalId(item.id, id))?.name ?? 'Sucursal histórica'
  }
  const sourceName = t && (selectedRow?.sourceBranchName ?? branchName(t.sourceBranchId))
  const targetName = t && (selectedRow?.destinationBranchName ?? branchName(t.destinationBranchId))
  const amount = linked?.amount ?? commercialMoneyInput(amountText)
  const canSubmit = Boolean(canOperate && !locked && api && amount && (linked || destinationName) &&
    (mode === 'request' ? history.data?.requestsAvailable : cash.session && balance.data && !balance.isError && compare(amount, balance.data.expectedCash) <= 0))
  const canDecide = Boolean(canOperate && scope && request && equalId(request.sourceBranchId, scope.branchId))
  const canReceive = Boolean(receiveHere && canHandleReceipt && !tracked.locked && cash.session && t && !equalId(cash.session.cashSessionId, t.sourceCashSessionId))
  const counted = commercialMoneyInput(countText, true)
  const hasIncident = t?.discrepancyCount != null
  const resolving = hasIncident && w.access.role === 'owner'
  const comparison = t && counted ? compare(counted, t.amount) : null
  const canRecord = canReceive && (!ownDispatch || ownerExceptionReason.trim()) && comparison !== null && (!hasIncident ||
    resolving && comparison <= 0 && resolution.trim().length > 0)
  const stateLabel = (row: CashTransfer) => row.discrepancyCount != null
    ? row.status === 'received' ? 'Recibida con diferencia resuelta' : 'Diferencia pendiente'
    : row.status === 'received' ? 'Recibida' : w.branchId && equalId(row.destinationBranchId, w.branchId)
    ? 'Pendiente de recepción' : 'Enviada · en tránsito'

  function resetDraft() {
    setOwnerExceptionReason(''); setCountText(''); setResolution(''); setDestination(''); setAmountText('')
    setLinked(null); setRejecting(false); setRejection(''); cash.setId(''); cash.setOffset(0)
  }
  function close() {
    setMode(null)
    resetDraft()
    if (showRequest || mode === 'request') {
      if (requests.unidentified) requests.returnToDirectory()
      else requests.startNew()
    } else if (tracked.unidentified) tracked.returnToDirectory()
    else tracked.startNew()
  }
  function start(operation: 'send' | 'request') {
    if (scope) { resetDraft(); setMode(operation) }
    else setChoosingBranch(operation)
  }
  function submit() {
    if (!api || !scope || !amount || !canSubmit) return
    if (mode === 'request') {
      void requests.run('create', (signal, id) => api.request(scope, destination, amount, id, signal))
    } else if (cashSessionId) {
      void tracked.run('create', (signal, id) => linked
        ? api.dispatchRequest(scope, linked, cashSessionId, id, signal)
        : api.dispatch(scope, cashSessionId, destination, amount, id, signal))
    }
  }
  const requestFeedback = <>
    {requests.pending && <TransferRecovery {...requests} observed={Boolean(request)} />}
    {!requests.pending && requests.error != null && <ApiErrorState error={requests.error} title="No pudimos completar la solicitud"
      retry={requests.id ? () => void requests.consult() : undefined} />}
  </>
  const feedback = <>
    {tracked.pending && <TransferRecovery {...tracked} observed={Boolean(t)} />}
    {!tracked.pending && tracked.error != null && <ApiErrorState error={tracked.error} title="No pudimos completar la transferencia"
      retry={tracked.id ? () => void tracked.consult() : undefined} />}
    {tracked.notice && <p role="status">{tracked.notice}</p>}
  </>

  return <section className="operations">
    <TransferDirectory cash actions={<>
      <Button disabled={!history.data?.requestsAvailable || locked || Boolean(scope && !canOperate)}
        onClick={() => start('request')}><ArrowDownToLine size={17} />Solicitar efectivo</Button>
      <Button disabled={!api || w.viewReady === false || locked || Boolean(scope && !canOperate)}
        onClick={() => start('send')}><ArrowUpFromLine size={17} />Enviar efectivo</Button>
    </>}
      feedback={!showForm && !showDetail && !showRequest && <>{feedback}{requestFeedback}</>}
      status={status} changeStatus={value => { setStatus(value); setOffset(0) }}
      footer={<PageControls offset={offset} count={history.isSuccess && history.data.hasMore ? 20 : undefined}
        busy={history.isFetching} change={setOffset} />}>
      {history.isPending && <p role="status">{api ? 'Consultando transferencias…' : 'Conéctate a MediPOS para consultar transferencias.'}</p>}
      {history.isError && <ApiErrorState error={history.error} title="No pudimos consultar las transferencias" retry={() => void history.refetch()} />}
      {history.isSuccess && (history.data.items.length === 0
        ? <EmptyState title="Sin transferencias de efectivo" description="Elige otro estado o registra una transferencia." />
        : <DataTable label="Historial de efectivo" density="compact" contained>
          <thead><tr><th scope="col">Fecha</th><th scope="col">Origen</th><th scope="col">Destino</th><th scope="col" className="table-number">Importe</th>
            <th scope="col">Estado</th><th scope="col">Próxima acción</th><th scope="col" className="table-action">Detalle</th></tr></thead>
          <tbody>{history.data.items.map(row => {
            const label = row.status === 'requested' || row.status === 'approved' || row.status === 'rejected' ? requestLabels[row.status]
              : row.hasDifference ? row.status === 'received' ? 'Recibida con diferencia resuelta' : 'Diferencia pendiente'
              : row.status === 'received' ? 'Recibida' : 'En tránsito'
            return <tr key={row.id}>
              <td><DateText value={row.date} /></td><th scope="row">{row.sourceBranchName}</th><td>{row.destinationBranchName}</td>
              <td className="table-number">{amountLabel(row.amount)}</td>
              <td><Badge tone={row.hasDifference || row.status === 'rejected' ? 'warning' : row.status === 'received' ? 'success' : 'info'}>{label}</Badge></td>
              <td>{nextTransferAction(row, w.branchId, canOperate || !scope && w.access.role === 'owner',
                w.access.role === 'owner' || !row.hasDifference && row.dispatchedBy !== w.session.userId)}</td>
              <td className="table-action"><IconButton size="sm" label={'Ver transferencia de ' + row.sourceBranchName + ' a ' + row.destinationBranchName}
                disabled={tracked.busy || requests.busy || tracked.keyedCreation || requests.keyedCreation ||
                  Boolean(tracked.pending && !tracked.unidentified && row.transferId !== tracked.id) ||
                  Boolean(requests.pending && !requests.unidentified && row.requestId !== requests.id)}
                onClick={() => {
                  setMode(null); resetDraft()
                  if (row.transferId) void tracked.consult(row.transferId)
                  else if (row.requestId) void requests.consult(row.requestId)
                }}><Eye size={17} /></IconButton></td>
            </tr>
          })}</tbody>
        </DataTable>)}
    </TransferDirectory>
    {choosingBranch && <Modal open size="sm" title={choosingBranch === 'request' ? 'Sucursal que recibe' : 'Sucursal que envía'}
      onClose={() => setChoosingBranch(null)} cancelLabel="Cerrar" dismissOnEscape>
      {branches.isError ? <ApiErrorState error={branches.error} title="No pudimos consultar las sucursales" retry={() => void branches.refetch()} />
        : <ChooseOperationBranch path={'transferencias/sencillo?nueva=' + choosingBranch} action="Continuar" />}
    </Modal>}
    {showForm && <Modal open size="md" icon={Banknote} title={mode === 'request' ? 'Solicitar efectivo' : 'Enviar efectivo'} onClose={close}
      busy={tracked.busy || requests.busy} recovery={Boolean(tracked.pending || requests.pending)} compactFeedback cancelLabel="Cancelar" dismissOnEscape
      footer={<Button disabled={!canSubmit} onClick={submit}>{mode === 'request' ? 'Enviar solicitud' : 'Confirmar envío'}</Button>}>
      <section className="cash-transfer-form operation-body">
        {mode === 'request' ? requestFeedback : feedback}
        <FormGrid>
          <ReadOnlyFields columns={1} entries={[[mode === 'request' ? 'Sucursal que recibe' : 'Sucursal que envía', w.branch?.name ?? '—']]} />
          {linked ? <ReadOnlyFields columns={1} entries={[[ 'Sucursal que recibe', branchName(linked.destinationBranchId) ]]} />
            : <SelectField label={mode === 'request' ? 'Sucursal que envía' : 'Sucursal que recibe'} value={destination}
              disabled={locked || !counterparts.isSuccess} onChange={event => setDestination(event.target.value)}>
              <option value="">Elige una sucursal</option>{destinations.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
            </SelectField>}
        </FormGrid>
        {counterparts.isFetching && <p role="status">Consultando sucursales…</p>}
        {counterparts.isError && <ApiErrorState error={counterparts.error} title="No pudimos consultar las contrapartes"
          retry={() => void counterparts.refetch()} />}
        {!linked && counterparts.isSuccess && !counterparts.isFetching && destinations.length === 0 && <p>No hay otra sucursal con la misma razón social.</p>}
        {mode === 'send' && <CashSelection cash={cash} label="Caja de origen" disabled={locked} />}
        {linked ? <ReadOnlyFields columns={1} entries={[[ 'Importe aprobado', amountLabel(linked.amount) ]]} />
          : <MoneyField label="Importe (S/)" fullWidth restrictCharacters disabled={locked}
            value={amountText} maxLength={60} onChange={event => setAmountText(event.target.value)} />}
        {mode === 'send' && <>
          {balance.data && !balance.isError && <ReadOnlyFields columns={2} entries={[
            [ 'Saldo esperado', amountLabel(balance.data.expectedCash) ],
            [ 'Saldo tras el envío', amount && compare(amount, balance.data.expectedCash) <= 0
              ? amountLabel(difference(balance.data.expectedCash, amount)) : '—' ],
          ]} />}
          {balance.isFetching && <p role="status">Consultando saldo de caja…</p>}
          {balance.isError && <ApiErrorState error={balance.error} title="No pudimos consultar el saldo" retry={() => void balance.refetch()} />}
          {amount && balance.data && compare(amount, balance.data.expectedCash) > 0 && <p className="field-error">El importe supera el saldo esperado.</p>}
          <p>Confirma cuando entregues el efectivo.</p>
        </>}
      </section>
    </Modal>}
    {showRequest && <Modal open size="md" icon={Banknote} title="Solicitud de efectivo" onClose={close} cancelLabel="Cerrar" dismissOnEscape
      busy={requests.busy} recovery={Boolean(requests.pending)} compactFeedback footer={request && canDecide && !request.transferId && <>
        {request.status === 'requested' && (rejecting
          ? <Button variant="danger" disabled={requests.locked || !rejection.trim()} onClick={() => {
            if (api && scope) void requests.run('rejected', signal => api.decide(scope, request.id, false, rejection.trim(), signal))
          }}>Confirmar rechazo</Button>
          : <><Button variant="secondary" disabled={requests.locked} onClick={() => setRejecting(true)}>Rechazar</Button>
            <Button disabled={requests.locked} onClick={() => {
              if (api && scope) void requests.run('approved', signal => api.decide(scope, request.id, true, undefined, signal))
            }}>Aprobar solicitud</Button></>)}
        {request.status === 'approved' && <Button disabled={requests.locked} onClick={() => {
          resetDraft(); setLinked(request); requests.startNew(); setMode('send')
        }}>Preparar envío</Button>}
      </>}>
      <div className="cash-transfer-form operation-body">
        {requestFeedback}
        {!request && !requests.error && !requests.pending && <p role="status">{requests.invalidLink ? 'La solicitud no está disponible.' : 'Consultando solicitud…'}</p>}
        {request && <>
          <ReadOnlyFields columns={2} entries={[
            ['Origen', branchName(request.sourceBranchId)], ['Destino', branchName(request.destinationBranchId)],
            ['Importe solicitado', amountLabel(request.amount)], ['Estado', <Badge>{requestLabels[request.status]}</Badge>],
            ['Fecha de solicitud', <DateText value={request.requestedAt} />],
            ...(request.decidedAt ? [['Fecha de decisión', <DateText value={request.decidedAt} />] as const] : []),
            ...(request.rejectionReason ? [['Motivo de rechazo', request.rejectionReason] as const] : []),
          ]} />
          {canDecide && rejecting && request.status === 'requested' && <TextField label="Motivo de rechazo" value={rejection} maxLength={512}
            disabled={requests.locked} onChange={event => setRejection(event.target.value)} />}
          {request.transferId && !locked && <Link reloadDocument className="button secondary" to={w.base + '/transferencias/sencillo?cashTransferId=' + request.transferId}>Ver envío</Link>}
          {!canDecide && request.status !== 'rejected' && !request.transferId && w.access.role === 'owner' &&
            <Link className="button secondary" to={'/boticas/' + w.tenantId + '/sucursales/' + request.sourceBranchId + '/transferencias/sencillo?cashRequestId=' + request.id}>Ir a la sucursal de origen</Link>}
        </>}
      </div>
    </Modal>}
    {showDetail && <Modal open size="md" dockedActions icon={Banknote} title="Detalle del envío" onClose={close}
      busy={tracked.busy} recovery={Boolean(tracked.pending && !tracked.unidentified)} compactFeedback cancelLabel="Cerrar" dismissOnEscape>
      <div className="cash-transfer-detail operation-body">
        {feedback}
        {tracked.invalidLink && <Notice tone="warning">Este enlace no identifica una transferencia. Cierra el detalle y vuelve a elegirla en el listado.</Notice>}
        {!tracked.invalidLink && !t && tracked.error == null && !tracked.pending && <p role="status">Consultando transferencia…</p>}
        {t && <>
          <ReadOnlyFields columns={3} entries={[
            ['Origen', sourceName], ['Destino', targetName], ['Importe', amountLabel(t.amount)],
            ...(t.settledAmount != null ? [['Importe abonado', amountLabel(t.settledAmount)] as const] : []),
            ['Estado', <Badge tone={t.status === 'received' ? 'success' : 'info'}>{stateLabel(t)}</Badge>],
          ]} />
          {trace.isError && <ApiErrorState error={trace.error} title="No pudimos consultar la solicitud asociada" retry={() => void trace.refetch()} />}
          <InfoAccordion heading="Seguimiento" description={stateLabel(t)}>
            <DataTable label="Seguimiento del efectivo" density="compact" contained>
              <thead><tr><th scope="col">Acción</th><th scope="col">Fecha</th><th scope="col">Registrada por</th></tr></thead>
              <tbody>
                {trace.data && <><tr><th scope="row">Solicitud</th><td><DateText value={trace.data.requestedAt} /></td>
                  <td>{equalId(trace.data.requestedBy, w.session.userId) ? 'Tú' : 'Otro operador'}</td></tr>
                  <tr><th scope="row">Aprobación</th><td><DateText value={trace.data.decidedAt} /></td>
                    <td>{trace.data.decidedBy && equalId(trace.data.decidedBy, w.session.userId) ? 'Tú' : 'Otro operador'}</td></tr></>}
                <tr><th scope="row">Envío</th><td><DateText value={t.dispatchedAt} /></td><td>{equalId(t.dispatchedByActorId, w.session.userId) ? 'Tú' : 'Otro operador'}</td></tr>
                {t.discrepancyAt && t.discrepancyCount != null && <tr><th scope="row">Diferencia registrada</th>
                  <td><DateText value={t.discrepancyAt} /></td><td>Conteo de {amountLabel(t.discrepancyCount)}</td></tr>}
                <tr><th scope="row">Recepción</th><td>{t.receivedAt ? <DateText value={t.receivedAt} /> : 'Pendiente'}</td>
                  <td>{t.receivedByActorId ? equalId(t.receivedByActorId, w.session.userId) ? 'Tú' : 'Otro operador' : '—'}</td></tr>
              </tbody>
            </DataTable>
          </InfoAccordion>
          {hasIncident && t.status === 'in_transit' && <Notice tone="warning">
            Mantén el efectivo contado separado de la caja. El envío sigue pendiente hasta que el Owner verifique el recuento.
          </Notice>}
          {receiveHere && !canHandleReceipt && <p>Otra persona autorizada debe recibir este envío.</p>}
          {receiveHere && canHandleReceipt && (!hasIncident || resolving) && <section className="transfer-line-picker operation-body">
            <CashSelection cash={cash} label="Caja de destino" disabled={tracked.locked} />
            <FormGrid>
              <MoneyField label={resolving ? 'Efectivo verificado (S/)' : 'Efectivo contado (S/)'} restrictCharacters
                value={countText} disabled={tracked.locked} onChange={event => setCountText(event.target.value)} />
              {resolving && <TextField label="Motivo de la resolución" maxLength={512} value={resolution}
                disabled={tracked.locked} onChange={event => setResolution(event.target.value)} />}
              {ownDispatch && <TextField label="Motivo para recibir tu propio envío" maxLength={512} value={ownerExceptionReason}
                disabled={tracked.locked} onChange={event => setOwnerExceptionReason(event.target.value)} />}
            </FormGrid>
            {resolving && <p>Abona solo el efectivo verificado de este envío, hasta el importe original. Separa cualquier excedente.</p>}
            {!hasIncident && comparison !== null && comparison !== 0 && <p>El conteo difiere del envío. Registra la incidencia para mantener el efectivo pendiente.</p>}
            <FormFooter docked><Button disabled={!canRecord} onClick={() => {
              if (api && scope && cashSessionId && counted && canRecord) {
                const report = !hasIncident && comparison !== 0
                void tracked.run(report ? 'report' : 'receive',
                  signal => api.receive(scope, t.id, cashSessionId, signal, counted, resolving ? resolution.trim() : undefined, ownDispatch ? ownerExceptionReason.trim() : undefined))
              }
            }}>{resolving ? 'Resolver y registrar recepción' : comparison !== null && comparison !== 0 ? 'Registrar diferencia' : 'Confirmar recepción'}</Button></FormFooter>
          </section>}
          {t.status === 'in_transit' && !receiveHere && canHandleReceipt && !tracked.locked && (w.access.role === 'owner' || branches.data?.some(branch => equalId(branch.id, t.destinationBranchId))) &&
            <div><Link className="button secondary" to={`/boticas/${w.tenantId}/sucursales/${t.destinationBranchId}/transferencias/sencillo?cashTransferId=${t.id}`}>Ir a {targetName}</Link></div>}
        </>}
      </div>
    </Modal>}
  </section>
}
