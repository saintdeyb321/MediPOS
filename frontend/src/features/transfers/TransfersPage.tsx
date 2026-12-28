import { useCallback, useMemo, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { Eye, Truck } from 'lucide-react'
import { ApiErrorState, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { ChooseOperationBranch } from '../branches'
import { ApiError } from '../../shared/api/http'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { invalidateTenantResources, invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { Modal } from '../../shared/ui/Modal'
import { Notice } from '../../shared/ui/Notice'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { PageControls } from '../../shared/ui/PageControls'
import { SelectField } from '../../shared/ui/TextField'
import { EmptyState } from '../../shared/ui/States'
import { equalId, states, stateLabel, transfersApi } from './api'
import type { DispatchSelection, GoodsAction, ReceiptSelection, Transfer, TransferState } from './api'
import { GoodsDetail } from './GoodsDetail'
import { goodsSettled, goodsSuperseded } from './model'
import { RequestGoods } from './RequestGoods'
import { TransferRecovery } from './TransferRecovery'
import { TransferDirectory } from './TransferDirectory'
import { useTrackedTransfer } from './useTrackedTransfer'
import '../../shared/styles/operations.css'
import './transfers.css'

export function TransfersPage() {
  const w = useTenantWorkspace()
  return <TransfersWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}

function TransfersWorkspace() {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const client = useQueryClient()
  const [params] = useSearchParams()
  const [status, setStatus] = useState<TransferState | ''>('')
  const [offset, setOffset] = useState(0)
  const [mode, setMode] = useState<'request' | 'send' | null>(() =>
    w.branchId && params.has('nueva') ? params.get('nueva') === 'send' ? 'send' : 'request' : null)
  const [choosingBranch, setChoosingBranch] = useState<'request' | 'send' | null>(null)
  const [queue, setQueue] = useState('')
  const byQueue = queue === 'approve' ? 'requested' : queue === 'dispatch' ? 'approved' : queue === 'receive' || queue === 'transit' ? 'in_transit' : ''
  const direction = queue === 'approve' || queue === 'dispatch' ? 'source' : queue === 'receive' ? 'destination' : undefined
  const api = useMemo(() => http ? transfersApi(http) : null, [http])
  const scope = w.branchId ? { tenantId: w.tenantId, branchId: w.branchId } : null
  const tenantId = w.tenantId
  const read = useCallback((id: string, signal: AbortSignal) => {
    if (!api) throw new ApiError(0, 'client.https_required')
    return api.read({ tenantId }, id, signal)
  }, [api, tenantId])
  const verified = useCallback((value: Transfer) => {
    void invalidateTenantResources(client, w.tenantId, ['transfers'])
    const affectsStock = value.status === 'in_transit' || value.status === 'received' || value.status === 'cancelled'
    void invalidateWorkspaceReads(client, w.tenantId, [value.sourceBranchId, value.destinationBranchId],
      affectsStock ? ['stock-availability', 'home-dashboard', 'branch-overview', 'owner-report', 'pos-products',
        'stock', 'inventory-lots', 'inventory-expiring', 'product-search'] : ['branch-overview'])
  }, [client, w.tenantId])
  const tracked = useTrackedTransfer('goods', read, goodsSettled, verified, goodsSuperseded, scope ? {
    storageKey: `medipos-goods-request/${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${scope.branchId}`,
    recover: (request, signal) => api!.recoverCreation(scope, request, w.session.userId, signal),
  } : undefined)
  useNavigationProtection({ busy: tracked.busy, pending: Boolean(tracked.pending) })
  const branches = useBranchDirectory(w.tenantId, w.session)
  const audience = [w.session.userId, w.access.membershipId, status, queue, offset]
  const list = useQuery({
    queryKey: scope ? scopedKey(scope, 'transfers', ...audience) : consolidatedKey(w, 'transfers', ...audience),
    queryFn: ({ signal }) => api!.list(w, scope?.branchId, byQueue || status || undefined, offset, signal, { direction, differences: queue === 'differences' }),
    enabled: Boolean(api && w.viewReady !== false && (scope || w.access.role === 'owner')), retry: false,
  })

  function transition(action: Exclude<GoodsAction, 'create'>, input?: string | DispatchSelection[] | ReceiptSelection[], observation?: string) {
    const t = tracked.record
    if (!api || !t || !scope || tracked.locked) return
    void tracked.run(action, signal => {
      if (action === 'approve') return api.approve(scope, t.id, signal)
      if (action === 'cancel' && typeof input === 'string') return api.cancel(scope, t.id, input, signal)
      if (action === 'dispatch' && Array.isArray(input) && input.every(row => 'transferLineId' in row)) return api.dispatch(scope, t.id, input as DispatchSelection[], signal)
      if (action === 'receive' && Array.isArray(input) && input.every(row => 'allocationId' in row)) return api.receive(scope, t.id, input as ReceiptSelection[], signal, observation)
      throw new ApiError(400, 'client.invalid_transfer')
    })
  }

  function close() {
    setMode(null)
    if (tracked.unidentified) tracked.returnToDirectory()
    else tracked.startNew()
  }
  const createHere = w.viewReady !== false && w.access.membershipIsActive &&
    Boolean(scope && (w.access.role === 'owner' || w.access.branchAssigned && w.access.withinSchedule))
  const showWizard = mode !== null && !tracked.record && Boolean(scope && w.branch && w.viewReady !== false)
  const showDetail = !showWizard && Boolean(tracked.id || tracked.keyedCreation || tracked.record)
  const feedback = <>
    {tracked.pending && <TransferRecovery {...tracked} observed={Boolean(tracked.record)} />}
    {!tracked.pending && tracked.error != null && <ApiErrorState error={tracked.error} title="No pudimos completar la transferencia"
      retry={tracked.id ? () => void tracked.consult() : undefined} />}
    {tracked.notice && <p role="status">{tracked.notice}</p>}
  </>

  const canSend = w.access.role === 'owner' || w.access.role === 'pharmacist'
  const disabled = !api || w.viewReady === false || tracked.locked || Boolean(scope && !createHere)
  function start(value: 'request' | 'send') {
    if (scope) { tracked.startNew(); setMode(value) }
    else setChoosingBranch(value)
  }

  return <section className="operations">
    <TransferDirectory actions={<>
      <Button disabled={disabled} onClick={() => start('request')}>Solicitar productos</Button>
      {canSend && <Button variant="secondary" disabled={disabled} onClick={() => start('send')}>Enviar productos</Button>}
    </>}
      feedback={!showWizard && !showDetail && feedback}
      status={status} changeStatus={value => { setQueue(''); setStatus(value as TransferState | ''); setOffset(0) }}
      queues={<SelectField label="Bandeja" value={queue} onChange={event => { setQueue(event.target.value); setStatus(''); setOffset(0) }}>
        <option value="">Todas</option>
        {canSend && <><option value="approve">Por aprobar</option><option value="dispatch">Por despachar</option>
          <option value="receive">Por recibir</option></>}
        <option value="transit">En tránsito</option><option value="differences">Con diferencias</option>
      </SelectField>}
      options={states.map(state => <option key={state} value={state}>{stateLabel[state]}</option>)}
      footer={<PageControls offset={offset} count={!list.isError ? list.data?.length : undefined} busy={list.isFetching} change={setOffset} />}>
      {list.isPending && <p role="status">{api ? 'Consultando transferencias…' : 'Conéctate a MediPOS para consultar transferencias.'}</p>}
      {list.isError && <ApiErrorState error={list.error} title="No pudimos consultar transferencias" retry={() => void list.refetch()} />}
      {list.isSuccess && (list.data.length === 0 ? <EmptyState title="Sin transferencias de productos" description="Cambia el estado o registra una transferencia." />
        : <DataTable label="Transferencias de productos" density="compact" contained>
          <thead><tr><th scope="col">Origen</th><th scope="col">Destino</th><th scope="col">Estado</th><th scope="col">Fecha</th><th scope="col" className="table-action">Acción</th></tr></thead>
          <tbody>{list.data.map(row => <tr key={row.id}><th scope="row">{row.sourceBranchName}</th><td>{row.destinationBranchName}</td>
            <td><Badge tone={row.status === 'received' ? 'success' : row.status === 'in_transit' ? 'info' : 'neutral'}>{row.hasDifferences ? 'Recibida con diferencias' : stateLabel[row.status]}</Badge></td>
            <td><DateText value={row.requestedAt} /></td><td className="table-action"><IconButton size="sm"
              label={`Ver transferencia de ${row.sourceBranchName} a ${row.destinationBranchName}`}
              disabled={tracked.busy || tracked.keyedCreation || Boolean(tracked.pending && !tracked.unidentified && !equalId(tracked.id, row.id))}
              onClick={() => { setMode(null); void tracked.consult(row.id) }}><Eye size={17} /></IconButton></td>
          </tr>)}</tbody>
        </DataTable>)}
    </TransferDirectory>

    {choosingBranch && <Modal open size="sm" title={choosingBranch === 'send' ? 'Sucursal de origen' : 'Sucursal de destino'} onClose={() => setChoosingBranch(null)} cancelLabel="Cerrar" dismissOnEscape>
      {branches.isError ? <ApiErrorState error={branches.error} title="No pudimos consultar las sucursales" retry={() => void branches.refetch()} />
        : <ChooseOperationBranch path={`transferencias?nueva=${choosingBranch}`} action="Continuar" />}
    </Modal>}
    {showWizard && scope && mode && <RequestGoods mode={mode} branches={branches.isSuccess ? branches.data : []}
      disabled={!api || !createHere || tracked.locked || !branches.isSuccess} busy={tracked.busy} pending={Boolean(tracked.pending)} cancel={close}
      feedback={<>{feedback}{branches.isError && <ApiErrorState error={branches.error} retry={() => void branches.refetch()} />}</>}
      create={(source, rows) => { if (api && createHere) void tracked.run('create', (signal, request) => api.create(scope, source, scope.branchId, rows, request, signal)) }}
      send={(destination, rows) => { if (api && createHere && canSend) void tracked.run('create', (signal, request) =>
        api.send(scope, destination, rows, request, signal)) }} />}
    {showDetail && <Modal open size="lg" icon={Truck} title="Detalle de la transferencia" onClose={close} cancelLabel="Cerrar"
      busy={tracked.busy} recovery={Boolean(tracked.pending && !tracked.unidentified)} dismissOnEscape compactFeedback>
      <div className="transfer-detail operation-body">
        {feedback}
        {tracked.invalidLink && <Notice tone="warning">Este enlace no identifica una transferencia. Cierra el detalle y vuelve a elegirla en el listado.</Notice>}
        {!tracked.invalidLink && !tracked.record && tracked.error == null && !tracked.pending && <p role="status">Consultando transferencia…</p>}
        {tracked.record && <GoodsDetail key={tracked.record.id + '/' + tracked.record.updatedAt} transfer={tracked.record} locked={tracked.locked} transition={transition} />}
      </div>
    </Modal>}
  </section>
}
