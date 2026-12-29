import { useCallback, useMemo, useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { Banknote, Eye } from 'lucide-react'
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
import { FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { Modal } from '../../shared/ui/Modal'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { Notice } from '../../shared/ui/Notice'
import { MoneyField } from '../../shared/ui/NumericFields'
import { PageControls } from '../../shared/ui/PageControls'
import { EmptyState } from '../../shared/ui/States'
import { SelectField, TextField } from '../../shared/ui/TextField'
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
  const [status, setStatus] = useState<CashTransfer['status'] | '' | 'incoming' | 'differences'>('')
  const [ownerExceptionReason, setOwnerExceptionReason] = useState('')
  const [countText, setCountText] = useState('')
  const [resolution, setResolution] = useState('')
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
  const ownDispatch = Boolean(t && equalId(t.dispatchedByActorId, w.session.userId))
  const canHandleReceipt = !ownDispatch || w.access.role === 'owner'
  const receiveHere = Boolean(canOperate && t?.status === 'in_transit' && w.branchId && equalId(t.destinationBranchId, w.branchId))
  const showWizard = dispatchOpen && !t && Boolean(scope && w.branch && w.viewReady !== false)
  const showDetail = !showWizard && Boolean(t || tracked.id || tracked.keyedCreation)
  const cash = useTransferCash(canOperate && (showWizard || receiveHere))
  const cashSessionId = cash.session?.cashSessionId
  const balance = useQuery({
    queryKey: scope && cashSessionId ? scopedKey(scope, 'transfer-cash-balance', w.session.userId, w.access.membershipId, cashSessionId)
      : ['transfer-cash-balance-unselected'],
    queryFn: api && scope && cashSessionId && showWizard && step === 2 ? ({ signal }) => api.balance(scope, cashSessionId, signal) : skipToken,
    retry: false,
  })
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
  const canDispatch = Boolean(canOperate && !tracked.locked && api && destinationName && cash.session && amount && balance.data && !balance.isError && compare(amount, balance.data.expectedCash) <= 0)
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

  function resetDraft() { setOwnerExceptionReason(''); setCountText(''); setResolution(''); setStep(0); setDestination(''); setAmountText(''); cash.setId(''); cash.setOffset(0) }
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
    <TransferDirectory cash actions={<Button disabled={!api || w.viewReady === false || tracked.locked || Boolean(scope && !canOperate)}
      onClick={() => { if (scope) { tracked.startNew(); resetDraft(); setDispatchOpen(true) } else setChoosingBranch(true) }}>Enviar efectivo</Button>}
      feedback={!showWizard && !showDetail && feedback}
      status={status} changeStatus={value => { setStatus(value as typeof status); setOffset(0) }}
      options={<>{scope && <option value="incoming">Por recibir</option>}<option value="in_transit">En tránsito</option><option value="received">Recibidas</option><option value="differences">Con diferencias</option></>}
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
    {showWizard && <Modal open size="lg" icon={Banknote} title="Enviar efectivo" onClose={close}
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
          {balance.data && !balance.isError && <ReadOnlyFields entries={[[ 'Saldo esperado', amountLabel(balance.data.expectedCash) ]]} />}
          {balance.isFetching && <p role="status">Consultando el saldo de la caja…</p>}
          {balance.isError && <ApiErrorState error={balance.error} title="No pudimos consultar el saldo" retry={() => void balance.refetch()} />}
          {amount && balance.data && compare(amount, balance.data.expectedCash) > 0 && <p>El importe supera el saldo esperado.</p>}
          <p>Confirma al entregar el efectivo. El saldo se verifica al enviar.</p>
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
            ...(t.settledAmount != null ? [['Importe abonado', amountLabel(t.settledAmount)] as const] : []),
            ['Estado', <Badge tone={t.status === 'received' ? 'success' : 'info'}>{stateLabel(t)}</Badge>],
          ]} />
          <InfoAccordion heading="Seguimiento" description={stateLabel(t)}>
            <DataTable label="Seguimiento del efectivo" density="compact" contained>
              <thead><tr><th scope="col">Acción</th><th scope="col">Fecha</th><th scope="col">Registrada por</th></tr></thead>
              <tbody>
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
            <div><Button disabled={!canRecord} onClick={() => {
              if (api && scope && cashSessionId && counted && canRecord) {
                const report = !hasIncident && comparison !== 0
                void tracked.run(report ? 'report' : 'receive',
                  signal => api.receive(scope, t.id, cashSessionId, signal, counted, resolving ? resolution.trim() : undefined, ownDispatch ? ownerExceptionReason.trim() : undefined))
              }
            }}>{resolving ? 'Resolver y registrar recepción' : comparison !== null && comparison !== 0 ? 'Registrar diferencia' : 'Confirmar recepción'}</Button></div>
          </section>}
          {t.status === 'in_transit' && !receiveHere && canHandleReceipt && !tracked.locked && branches.data?.some(branch => equalId(branch.id, t.destinationBranchId)) &&
            <div><Link className="button secondary" to={`/boticas/${w.tenantId}/sucursales/${t.destinationBranchId}/transferencias/sencillo?cashTransferId=${t.id}`}>Ir a {targetName}</Link></div>}
        </>}
      </div>
    </Modal>}
  </section>
}
