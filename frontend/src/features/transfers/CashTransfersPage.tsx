import { useCallback, useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { Banknote, Eye } from 'lucide-react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { ChooseOperationBranch } from '../branches'
import { ApiError } from '../../shared/api/http'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { commercialMoneyInput, decimalLabel } from '../../shared/api/decimal'
import { invalidateTenantResources, invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { Modal } from '../../shared/ui/Modal'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { Notice } from '../../shared/ui/Notice'
import { MoneyField } from '../../shared/ui/NumericFields'
import { PageControls } from '../../shared/ui/PageControls'
import { EmptyState } from '../../shared/ui/States'
import { SelectField } from '../../shared/ui/TextField'
import { equalId } from './api'
import { cashSettled, cashTransfersApi } from './cashApi'
import type { CashTransfer } from './cashApi'
import { CashSelection } from './CashSelection'
import { TransferProgress } from './TransferProgress'
import { TransferRecovery } from './TransferRecovery'
import { TransferDirectory } from './TransferDirectory'
import { useTrackedTransfer } from './useTrackedTransfer'
import { useTransferCash } from './useTransferCash'
import '../../shared/styles/operations.css'
import './transfers.css'

const steps = ['Origen y caja', 'Destino', 'Importe y confirmación'] as const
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
  const [status, setStatus] = useState<CashTransfer['status'] | ''>('')
  const [offset, setOffset] = useState(0)
  const [step, setStep] = useState(0)
  const [dispatchOpen, setDispatchOpen] = useState(() => Boolean(w.branchId && params.has('nueva')))
  const [choosingBranch, setChoosingBranch] = useState(false)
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
  useNavigationProtection({ busy: tracked.busy, pending: Boolean(tracked.pending) })
  const t = tracked.record
  const canOperate = w.viewReady !== false && w.access.membershipIsActive &&
    Boolean(scope && (w.access.role === 'owner' || w.access.branchAssigned && w.access.withinSchedule))
  const receiveHere = Boolean(canOperate && t?.status === 'in_transit' && w.branchId && equalId(t.destinationBranchId, w.branchId))
  const showWizard = dispatchOpen && !t && Boolean(scope && w.branch && w.viewReady !== false)
  const showDetail = !showWizard && Boolean(t || tracked.id || tracked.keyedCreation)
  const cash = useTransferCash(canOperate && (showWizard || receiveHere))
  const branches = useBranchDirectory(w.tenantId, w.session)
  const audience = [w.session.userId, w.access.membershipId, status, offset]
  const history = useQuery({
    queryKey: scope ? scopedKey(scope, 'cash-transfers', ...audience) : consolidatedKey(w, 'cash-transfers', ...audience),
    queryFn: ({ signal }) => api!.history(w, scope?.branchId ?? null, status, offset, signal),
    enabled: Boolean(api && w.viewReady !== false && (scope || w.access.role === 'owner')), retry: false,
  })
  const destinations = branches.isSuccess ? branches.data.filter(row => w.branch && !equalId(row.id, w.branch.id) &&
    equalId(row.legalEntityId, w.branch.legalEntityId)) : []
  const destinationName = destinations.find(row => equalId(row.id, destination))?.name
  const selectedRow = history.data?.items.find(row => t && equalId(row.transfer.id, t.id))
  const branchName = (id: string) => branches.data?.find(row => equalId(row.id, id))?.name ?? 'Sucursal histórica'
  const sourceName = t && (selectedRow?.sourceBranchName ?? branchName(t.sourceBranchId))
  const targetName = t && (selectedRow?.destinationBranchName ?? branchName(t.destinationBranchId))
  const cashLabel = cash.choices.data?.find(row => equalId(row.id, cash.session?.cashSessionId ?? ''))?.label
  const amount = commercialMoneyInput(amountText)
  const canDispatch = Boolean(canOperate && !tracked.locked && api && destinationName && cash.session && amount)
  const canReceive = Boolean(receiveHere && !tracked.locked && cash.session && t && !equalId(cash.session.cashSessionId, t.sourceCashSessionId))
  const stateLabel = (row: CashTransfer) => row.status === 'received' ? 'Recibida' : w.branchId && equalId(row.destinationBranchId, w.branchId)
    ? 'Pendiente de recepción' : 'Enviada · en tránsito'

  function resetDraft() { setStep(0); setDestination(''); setAmountText(''); cash.setId(''); cash.setOffset(0) }
  function close() {
    setDispatchOpen(false)
    resetDraft()
    if (tracked.unidentified) tracked.returnToDirectory()
    else tracked.startNew()
  }
  const feedback = <>
    {tracked.pending && <TransferRecovery {...tracked} observed={Boolean(t)} />}
    {!tracked.pending && tracked.error != null && <ApiErrorState error={tracked.error} title="No pudimos completar la transferencia"
      retry={tracked.id ? () => void tracked.consult() : undefined} />}
    {tracked.notice && <p role="status">{tracked.notice}</p>}
  </>

  return <section className="operations">
    <TransferDirectory cash disabled={!api || w.viewReady === false || tracked.locked || Boolean(scope && !canOperate)}
      start={() => { if (scope) { tracked.startNew(); resetDraft(); setDispatchOpen(true) } else setChoosingBranch(true) }}
      feedback={!showWizard && !showDetail && feedback}
      status={status} changeStatus={value => { setStatus(value as typeof status); setOffset(0) }}
      options={<><option value="in_transit">En tránsito</option><option value="received">Recibidas</option></>}
      footer={<PageControls offset={offset} count={history.isSuccess && history.data.hasMore ? 20 : undefined}
        busy={history.isFetching} change={setOffset} />}>
      {history.isPending && <p role="status">{api ? 'Consultando transferencias…' : 'Conéctate a MediPOS para consultar transferencias.'}</p>}
      {history.isError && <ApiErrorState error={history.error} title="No pudimos consultar las transferencias" retry={() => void history.refetch()} />}
      {history.isSuccess && (history.data.items.length === 0
        ? <EmptyState title="Sin transferencias de efectivo" description="Cambia el estado o registra una transferencia." />
        : <DataTable label="Transferencias de efectivo" density="compact" contained>
          <thead><tr><th scope="col">Origen</th><th scope="col">Destino</th><th scope="col" className="table-number">Importe</th>
            <th scope="col">Estado</th><th scope="col">Envío</th><th scope="col" className="table-action">Acción</th></tr></thead>
          <tbody>{history.data.items.map(({ transfer: row, sourceBranchName, destinationBranchName }) => <tr key={row.id}>
            <th scope="row">{sourceBranchName}</th><td>{destinationBranchName}</td><td className="table-number">{amountLabel(row.amount)}</td>
            <td><Badge tone={row.status === 'received' ? 'success' : 'info'}>{stateLabel(row)}</Badge></td>
            <td><DateText value={row.dispatchedAt} /></td><td className="table-action"><IconButton size="sm"
              label={`Ver transferencia de ${sourceBranchName} a ${destinationBranchName}`}
              disabled={tracked.busy || tracked.keyedCreation || Boolean(tracked.pending && !tracked.unidentified && !equalId(tracked.id, row.id))}
              onClick={() => { setDispatchOpen(false); resetDraft(); void tracked.consult(row.id) }}><Eye size={17} /></IconButton></td>
          </tr>)}</tbody>
        </DataTable>)}
    </TransferDirectory>
    {choosingBranch && <Modal open size="sm" title="Sucursal de origen" onClose={() => setChoosingBranch(false)} cancelLabel="Cerrar" dismissOnEscape>
      {branches.isError ? <ApiErrorState error={branches.error} title="No pudimos consultar las sucursales" retry={() => void branches.refetch()} />
        : <ChooseOperationBranch path="transferencias/sencillo?nueva=1" action="Continuar" />}
    </Modal>}
    {showWizard && <Modal open size="lg" icon={Banknote} title="Nueva transferencia de efectivo" onClose={close}
      busy={tracked.busy} recovery={Boolean(tracked.pending)} compactFeedback cancelLabel="Cancelar" dismissOnEscape
      progress={<TransferProgress steps={steps} active={step} />}
      footer={<>
        {step > 0 && <Button variant="secondary" disabled={tracked.locked} onClick={() => setStep(step - 1)}>Anterior</Button>}
        {step < 2 && <Button disabled={!canOperate || tracked.locked || !cash.session || step === 1 && !destinationName}
          onClick={() => setStep(step + 1)}>Siguiente</Button>}
        {step === 2 && <Button disabled={!canDispatch} onClick={() => {
          if (api && scope && amount && cash.session && canDispatch)
            void tracked.run('create', (signal, id) => api.dispatch(scope, cash.session!.cashSessionId, destination, amount, id, signal))
        }}>Confirmar envío</Button>}
      </>}>
      <section className="transfer-lines operation-body" aria-label={steps[step]}>
        {feedback}
        {step === 0 && <FormGrid>
          <ReadOnlyFields columns={1} entries={[[ 'Sucursal de origen', w.branch?.name ?? '—' ]]} />
          <CashSelection cash={cash} label="Caja de origen" disabled={tracked.locked} />
        </FormGrid>}
        {step === 1 && <FormGrid>
          <ReadOnlyFields columns={1} entries={[[ 'Origen', w.branch?.name ?? '—' ], [ 'Caja', cashLabel ?? 'Por elegir' ]]} />
          <SelectField label="Sucursal de destino" value={destination} disabled={tracked.locked || !branches.isSuccess}
            onChange={event => setDestination(event.target.value)}>
            <option value="">Elige el destino</option>{destinations.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
          </SelectField>
          {branches.isError && <ApiErrorState error={branches.error} retry={() => void branches.refetch()} />}
          {branches.isSuccess && !destinations.length && <p>No hay otra sucursal con la misma razón social.</p>}
        </FormGrid>}
        {step === 2 && <>
          <ReadOnlyFields columns={3} entries={[[ 'Origen', w.branch?.name ?? '—' ], [ 'Caja', cashLabel ?? 'Por elegir' ], [ 'Destino', destinationName ?? 'Por elegir' ]]} />
          <FormGrid columns={1}><MoneyField label="Importe (S/)" fullWidth restrictCharacters disabled={tracked.locked}
            value={amountText} maxLength={60} onChange={event => setAmountText(event.target.value)} /></FormGrid>
          <p>Confirma al entregar el efectivo. El saldo de la caja se verifica al enviar.</p>
        </>}
      </section>
    </Modal>}
    {showDetail && <Modal open size="lg" icon={Banknote} title="Detalle de la transferencia de efectivo" onClose={close}
      busy={tracked.busy} recovery={Boolean(tracked.pending && !tracked.unidentified)} compactFeedback cancelLabel="Cerrar" dismissOnEscape>
      <div className="transfer-detail operation-body">
        {feedback}
        {tracked.invalidLink && <Notice tone="warning">Este enlace no identifica una transferencia. Cierra el detalle y vuelve a elegirla en el listado.</Notice>}
        {!tracked.invalidLink && !t && tracked.error == null && !tracked.pending && <p role="status">Consultando transferencia…</p>}
        {t && <>
          <ReadOnlyFields columns={3} entries={[
            ['Origen', sourceName], ['Destino', targetName], ['Importe', amountLabel(t.amount)],
            ['Estado', <Badge tone={t.status === 'received' ? 'success' : 'info'}>{stateLabel(t)}</Badge>],
          ]} />
          <InfoAccordion heading="Seguimiento" description={stateLabel(t)}>
            <DataTable label="Seguimiento del efectivo" density="compact" contained>
              <thead><tr><th scope="col">Acción</th><th scope="col">Fecha</th><th scope="col">Registrada por</th></tr></thead>
              <tbody>
                <tr><th scope="row">Envío</th><td><DateText value={t.dispatchedAt} /></td><td>{equalId(t.dispatchedByActorId, w.session.userId) ? 'Tú' : 'Otro operador'}</td></tr>
                <tr><th scope="row">Recepción</th><td>{t.receivedAt ? <DateText value={t.receivedAt} /> : 'Pendiente'}</td>
                  <td>{t.receivedByActorId ? equalId(t.receivedByActorId, w.session.userId) ? 'Tú' : 'Otro operador' : '—'}</td></tr>
              </tbody>
            </DataTable>
          </InfoAccordion>
          {receiveHere && <section className="transfer-line-picker operation-body">
            <CashSelection cash={cash} label="Caja de destino" disabled={tracked.locked} />
            <p>Confirma cuando recibas físicamente {amountLabel(t.amount)} en la caja elegida.</p>
            <div><Button disabled={!canReceive} onClick={() => {
              if (api && scope && cash.session && canReceive)
                void tracked.run('receive', signal => api.receive(scope, t.id, cash.session!.cashSessionId, signal))
            }}>Confirmar recepción</Button></div>
          </section>}
          {t.status === 'in_transit' && !receiveHere && !tracked.locked && branches.data?.some(branch => equalId(branch.id, t.destinationBranchId)) &&
            <div><Link className="button secondary" to={`/boticas/${w.tenantId}/sucursales/${t.destinationBranchId}/transferencias/sencillo?cashTransferId=${t.id}`}>Ir a {targetName}</Link></div>}
        </>}
      </div>
    </Modal>}
  </section>
}
