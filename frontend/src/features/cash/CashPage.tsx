import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { Link } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { Banknote } from 'lucide-react'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'
import { Button } from '../../shared/ui/Button'
import { MoneyField } from '../../shared/ui/NumericFields'
import { Notice } from '../../shared/ui/Notice'
import { Drawer, Modal } from '../../shared/ui/Modal'
import { FormFooter, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { DataSection } from '../../shared/ui/DataSection'
import { PageControls } from '../../shared/ui/PageControls'
import '../../shared/styles/operations.css'
import { scopedKey } from '../../shared/api/contracts'
import { commercialMoneyInput, decimalLabel, maximumCashCount } from '../../shared/api/decimal'
import { cashApi } from './api'
import { useCashSession } from './useCashSession'
import type { CashController } from './useCashSession'
import { useCashClose } from './useCashClose'
import { CashSessionPanel } from './CashSessionPanel'
import { CashAge } from './CashAge'
import { MetricGrid } from '../../shared/ui/MetricCard'
import { BarChart } from '../../shared/ui/BarChart'
import { CashDifference } from './CashDifference'
import { CashClosures } from './CashClosures'

export function CashPage() {
  const w = useWorkspace()
  return <CashWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}
function CashWorkspace() {
  const cash = useCashSession()
  return <div className="operations cash-directory-page"><PageHeader icon={Banknote} eyebrow="" title="Arqueos y cajas" /><CashManagement cash={cash} /></div>
}
export function CashManagement({ cash, embedded = false, blocked = false }: { cash: CashController; embedded?: boolean; blocked?: boolean }) {
  const w = useWorkspace(); const { http } = useRuntime()
  const close = useCashClose()
  const [amount, setAmount] = useState(''); const [offset, setOffset] = useState(0)
  const [closing, setClosing] = useState(false)
  const [viewingHistory, setViewingHistory] = useState(false)
  const [managing, setManaging] = useState(false)
  const [directory, setDirectory] = useState<'active' | 'closed'>('active')
  const directoryBlocked = blocked || close.busy || close.pending || cash.pending || cash.uncertain
  const active = useQuery({ queryKey: scopedKey(w, 'active-cash', w.session.userId, w.access.membershipId, offset),
    queryFn: ({ signal }) => cashApi(http!).active(w, offset, signal), enabled: Boolean(http && w.access.role === 'owner' && !embedded && directory === 'active'), retry: false, staleTime: 0,
  })
  const pick = (id: string, readOnly = false) => {
    if (directoryBlocked) return
    setAmount(''); setManaging(false); setViewingHistory(readOnly); setClosing(true); void close.consult(id)
  }
  const valid = commercialMoneyInput(amount, true, maximumCashCount)
  const showingCloseResult = close.status?.status === 'closed'
  const canClose = !viewingHistory && !close.denied && close.status?.status === 'open' && (w.access.role === 'owner' || close.status.membershipId === w.access.membershipId)
  const closeAction = <Button variant="secondary" disabled={!cash.session || close.busy || close.pending || blocked}
    onClick={() => { if (cash.session) pick(cash.session.cashSessionId) }}>Preparar cierre de mi caja</Button>
  const directoryTabs = <nav className="task-tabs" aria-label="Directorio de cajas">
    {w.access.role === 'owner' && <Button variant="quiet" aria-pressed={directory === 'active'} disabled={directoryBlocked} onClick={() => setDirectory('active')}>Activas</Button>}
    <Button variant="quiet" aria-pressed={directory === 'closed'} disabled={directoryBlocked} onClick={() => setDirectory('closed')}>Cierres</Button>
  </nav>
  return <>
    {close.pending ? <Notice tone="warning">Cierre por conciliar. Consulta esta misma caja; no se enviará otro cierre.</Notice> : <CashSessionPanel cash={cash} compact={embedded} blocked={blocked} actions={cash.session && closeAction} />}
    {(embedded || close.id || close.busy || close.error != null) && <Panel className={embedded ? 'cash-management-embedded' : 'pos-cash'}><div className="pos-section-body">
      {close.error != null && <ApiErrorState error={close.error} title="Revisa el estado de la caja" />}
      {embedded ? cash.session && <Button variant="quiet" disabled={close.busy || close.pending || blocked} onClick={() => setManaging(true)}>Gestionar caja</Button> : null}
      {close.id && <Button data-recovery-focus variant="quiet" disabled={close.busy} onClick={() => { setClosing(true); void close.consult() }}>Consultar cierre guardado</Button>}
      {close.busy && <p role="status">Consultando caja…</p>}
    </div></Panel>}
      <Modal open={closing} icon={Banknote} dockedActions={!viewingHistory && !showingCloseResult} cancelLabel={viewingHistory || showingCloseResult ? 'Cerrar' : 'Cancelar'} title={viewingHistory ? 'Consultar arqueo' : showingCloseResult ? 'Resultado del arqueo' : 'Cerrar y cuadrar caja'} onClose={() => { setClosing(false); setAmount('') }} onRecoveryClose={() => setClosing(false)} busy={close.busy} recovery={close.pending}>
        <div className="pos-section-body">
        {close.error != null && <ApiErrorState error={close.error} title="Revisa el resultado del cierre" />}
        {close.pending && <><Notice tone="warning">Cierre pendiente de verificar. No se enviará otra solicitud.</Notice><Button disabled={close.busy} onClick={() => void close.consult()}>Consultar esta misma caja</Button></>}
      {canClose && !close.pending && <form aria-label="Cierre de caja" onSubmit={event => event.preventDefault()}>
        <p className="data-caption">Cuenta solo el efectivo físico. El arqueo mostrará el importe esperado y la diferencia.</p>
        <MoneyField allowZero maximum={maximumCashCount} label="Efectivo físico contado (S/)" value={amount} maxLength={32} required disabled={close.busy || blocked} onChange={event => setAmount(event.target.value)} />
        <FormFooter docked><Button pending={close.busy} disabled={!valid || blocked} onClick={() => {
          if (canClose && close.status && valid && !blocked) void close.close(close.status.cashSessionId, amount)
        }}>Confirmar cierre de caja</Button></FormFooter>
      </form>}
      {showingCloseResult && !close.receipt && <p role="status">Caja cerrada en el servidor. Consulta su arqueo.</p>}
      {close.status?.status === 'open' && <CashAge key={close.status.cashSessionId} openedAt={close.status.openedAt} />}
      {close.receipt && <section aria-label="Arqueo registrado">
        <h3>Arqueo registrado · {close.receipt.employeeBranch.displayName}</h3>
        <MetricGrid metrics={[
          ['Efectivo esperado', `S/ ${decimalLabel(close.receipt.expectedCashAmount, 2)}`], ['Efectivo contado', `S/ ${decimalLabel(close.receipt.countedCashAmount, 2)}`],
        ]} />
        <CashDifference value={close.receipt.cashDifference} />
        {close.receipt.cashRoundingAdjustment && decimalLabel(close.receipt.cashRoundingAdjustment) !== '0' &&
          <Notice>El saldo histórico tiene fracciones de céntimo. Ajuste de redondeo del arqueo: S/ {decimalLabel(close.receipt.cashRoundingAdjustment)}.</Notice>}
        <InfoAccordion heading="Ver pagos y movimientos del arqueo" description="Totales por medio de pago y movimientos de esta caja.">
        <BarChart title="Pagos de esta caja cerrada" description="Totales por medio de pago del arqueo consultado. No son un reporte de todas las ventas del negocio." rows={Object.entries(close.receipt.paymentTotals).map(([method, value]) => ({ key: method, label: ({ cash: 'Efectivo', yape: 'Yape', plin: 'Plin', card: 'Tarjeta', transfer: 'Transferencia' })[method] ?? method, value, formatted: `S/ ${decimalLabel(value, 2)}`, tone: 'info' }))} />
        <ReadOnlyFields columns={2} entries={[
          ['Apertura', `S/ ${decimalLabel(close.receipt.openingAmount, 2)}`],
          ['Ventas netas', `S/ ${decimalLabel(close.receipt.netSalesAmount, 2)}`],
          ['Sencillo recibido', `S/ ${decimalLabel(close.receipt.cashTransfers.incoming, 2)}`],
          ['Sencillo enviado', `S/ ${decimalLabel(close.receipt.cashTransfers.outgoing, 2)}`],
        ]} />
        </InfoAccordion>
      </section>}
        </div>
      </Modal>
    <Drawer open={managing} title="Gestionar mi caja" description={w.branch.name} onClose={() => setManaging(false)} busy={close.busy}>
      <div className="operation-body">{cash.session && <><p>Sesión de caja de tu membresía · inicial S/ {decimalLabel(cash.session.openingAmount, 2)}</p><CashAge openedAt={cash.session.openedAt} /><Button variant="primary" disabled={close.busy || close.pending || blocked} onClick={() => pick(cash.session!.cashSessionId)}>Cerrar y cuadrar caja</Button></>}
        {cash.query.isError && <ApiErrorState error={cash.query.error} retry={() => void cash.refresh()} />}
        {!close.pending && <Link className="text-link" to={w.base + '/caja'}>Consultar arqueos y cajas autorizadas</Link>}
      </div>
    </Drawer>
    {!embedded && directory === 'closed' && <CashClosures blocked={directoryBlocked} tabs={directoryTabs} select={id => pick(id, true)} />}
    {!embedded && directory === 'active' && w.access.role !== 'owner' && directoryTabs}
    {!embedded && directory === 'active' && w.access.role === 'owner' && <DataSection className="active-cash-directory" tabs={directoryTabs}
      footer={<PageControls size={50} offset={offset} count={active.isError ? undefined : active.data?.length} busy={active.isFetching} change={setOffset} maxOffset={100000} />}>
      <h2 className="sr-only">Cajas activas</h2>
      {active.isPending && <p>Consultando cajas activas…</p>}
      {active.isError && <ApiErrorState error={active.error} title="No pudimos consultar las cajas activas" retry={() => void active.refetch()} />}
      {active.data && !active.isError && <>{!active.data.length && <p>No hay cajas en esta página.</p>}
        {active.data.length > 0 && <DataTable label="Cajas activas en esta sucursal">
          <thead><tr><th scope="col">Operador</th><th scope="col" className="table-number">Ventas acumuladas</th><th scope="col">Acción</th></tr></thead>
          <tbody>{active.data.map(row => <tr key={row.cashSessionId}><td>{row.displayName}</td><td className="table-number">S/ {decimalLabel(row.accumulatedSales, 2)}</td>
            <td><Button variant="quiet" disabled={close.busy || close.pending} onClick={() => pick(row.cashSessionId)}>Revisar caja de {row.displayName}</Button></td></tr>)}</tbody>
        </DataTable>}</>}
    </DataSection>}
  </>
}
