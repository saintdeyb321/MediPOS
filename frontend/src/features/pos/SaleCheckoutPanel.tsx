import { MoneyField } from '../../shared/ui/NumericFields'
import { useEffect, useRef, useState } from 'react'
import { ApiErrorState, useWorkspace } from '../access'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { Panel } from '../../shared/ui/Panel'
import { TextField } from '../../shared/ui/TextField'
import { Modal } from '../../shared/ui/Modal'
import { FormFooter, FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { Banknote, Receipt } from 'lucide-react'
import { decimalLabel } from '../../shared/api/decimal'
import type { DraftController } from './useSaleDraft'
import { useSaleCheckout } from './useSaleCheckout'
import { cashChange, emptyPayments, paymentInputs, paymentMethods } from './payments'
import { CashTender } from './CashTender'
import { InternalTicketPanel } from './InternalTicketPanel'

export function SaleCheckoutPanel({ draft, canStartPayment = true }: { draft: DraftController; canStartPayment?: boolean }) {
  const checkout = useSaleCheckout(draft)
  const [opened, setOpened] = useState(false)
  const [paymentFormActive, setPaymentFormActive] = useState(false)

  const mounted = useRef(true)
  useEffect(() => { mounted.current = true; return () => { mounted.current = false } }, [])
  const terminal = draft.server && draft.server.status !== 'draft'
  const ticketChanged = terminal && checkout.ticket.data && checkout.ticket.data.status !== draft.server?.status
  return <Panel className="checkout-panel" aria-labelledby="checkout-title">
    <h2 id="checkout-title" className="sr-only">Cobro</h2>
    <div className="pos-section-body">
      {checkout.error != null && <ApiErrorState error={checkout.error} title="Revisa el resultado antes de cobrar de nuevo" />}
      {!ticketChanged && checkout.notice && <p role="status">{checkout.notice}</p>}
      {draft.checkoutPending && <Notice tone="warning">Operación pendiente de reconciliar. No envíes otro cobro ni prepares otra venta para reemplazarla. Consulta este mismo registro.</Notice>}
      {!terminal && <>
        {canStartPayment && <Button pending={draft.preparing} disabled={!draft.canPrepare || checkout.busy || checkout.denied}
          onClick={async () => { const ready = await draft.prepare(); if (mounted.current) { setPaymentFormActive(ready); setOpened(ready) } }}>Cobrar</Button>}
        {draft.server && !draft.cashMatches && <p>Consulta la caja original de esta venta antes de cobrar.</p>}
        {!draft.seller && <Notice tone="warning">Esta venta pertenece a otra membresía. No puedes editarla ni cobrarla.</Notice>}
        {draft.notice && draft.phase === 'idle' && <p role="status">{draft.notice}</p>}
      </>}
      {ticketChanged && <Notice tone="warning">El estado del ticket cambió. Consulta la venta para actualizar el resultado.</Notice>}
      {(draft.checkoutPending || checkout.error != null || ticketChanged) && <Button variant="secondary" pending={checkout.busy} disabled={draft.phase === 'loading'} onClick={() => void checkout.consult()}>Consultar resultado de venta</Button>}
      {draft.checkoutPending && paymentFormActive && !opened && !terminal && <Button data-recovery-focus variant="secondary" disabled={checkout.busy} onClick={() => setOpened(true)}>Revisar cobro pendiente sin reenviar</Button>}
      {terminal && <>
        {!ticketChanged && <p role="status">{draft.server?.status === 'confirmed' ? 'VENTA REALIZADA. Pagos y stock verificados en el servidor.' : 'Venta anulada. No está disponible para otro cobro.'}</p>}
        {checkout.ticket.isPending && <p role="status">Consultando ticket interno…</p>}
        {checkout.ticket.isError && <ApiErrorState error={checkout.ticket.error} title="El ticket no pudo recuperarse" retry={() => void checkout.ticket.refetch()} />}
        {checkout.ticket.data && !checkout.ticket.isError && checkout.ticket.data.status === draft.server?.status && <InternalTicketPanel ticket={checkout.ticket.data} />}
        {!draft.checkoutPending && <Button variant="secondary" className="no-print" disabled={checkout.busy} onClick={() => {
          if (draft.nextSale()) { setOpened(false); setPaymentFormActive(false); checkout.clearResult() }
        }}>Seguir vendiendo sin imprimir</Button>}
        {draft.server?.status === 'confirmed' && !ticketChanged && <VoidSaleForm draft={draft} checkout={checkout} />}
      </>}
    </div>
    <Modal open={opened && !terminal} icon={Banknote} dockedActions title="Revisar y cobrar venta" onClose={() => { setOpened(false); setPaymentFormActive(false) }} onRecoveryClose={() => setOpened(false)} busy={checkout.busy} recovery={draft.checkoutPending}>
      <div className="pos-section-body">
        {checkout.error != null && <ApiErrorState error={checkout.error} title="Revisa el resultado antes de repetir" />}
        {checkout.notice && <p role="status">{checkout.notice}</p>}
        {draft.checkoutPending && <Notice tone="warning">El cobro sigue pendiente de verificar. Conservamos esta venta; no se enviará un segundo cobro.</Notice>}
        {(draft.checkoutPending || checkout.error != null) && <Button variant="secondary" pending={checkout.busy} onClick={() => void checkout.consult()}>Consultar esta misma venta</Button>}
        {paymentFormActive && draft.server && !terminal && <PaymentForm key={`${draft.server.saleId}/${draft.server.version}`} draft={draft} checkout={checkout} />}
      </div>
    </Modal>
  </Panel>
}
function VoidSaleForm({ draft, checkout }: { draft: DraftController; checkout: ReturnType<typeof useSaleCheckout> }) {
  const { access } = useWorkspace()
  const [reason, setReason] = useState('')
  const [opened, setOpened] = useState(false)
  if (access.role !== 'owner' && !draft.seller) return null
  return <div className="no-print"><Button variant="quiet" disabled={checkout.busy || draft.checkoutPending || checkout.denied} onClick={() => setOpened(true)}>Anular esta venta</Button>
    {draft.checkoutPending && !opened && <Button data-recovery-focus variant="secondary" disabled={checkout.busy} onClick={() => setOpened(true)}>Revisar anulación pendiente sin reenviar</Button>}
    <Modal open={opened} icon={Receipt} dockedActions title="Anular venta confirmada" busy={checkout.busy} recovery={draft.checkoutPending} onClose={() => { setOpened(false); setReason('') }} onRecoveryClose={() => setOpened(false)}>
    {checkout.error != null && <ApiErrorState error={checkout.error} />}
    {draft.checkoutPending && <><Notice tone="warning">Anulación pendiente. Consulta la misma venta antes de otra operación.</Notice><Button disabled={checkout.busy} onClick={() => void checkout.consult()}>Consultar resultado de la venta</Button></>}
    <form className="task-form" aria-label="Anulación de venta" onSubmit={event => event.preventDefault()}>
    <FormSection title="Anulación">
      <ReadOnlyFields columns={1} entries={[[ 'Importe de la venta', `S/ ${decimalLabel(draft.server!.totalAmount, 2)}` ]]} />
      <TextField label="Motivo de anulación" value={reason} maxLength={512} disabled={checkout.busy || draft.checkoutPending} onChange={event => setReason(event.target.value)} />
    </FormSection>
    <Notice tone="warning">La anulación registra reversiones de pagos y stock y conserva la venta en el historial. La caja original debe seguir abierta y disponer del efectivo de la devolución.</Notice>
    <FormFooter docked><Button type="button" variant="danger" disabled={!reason.trim() || reason.trim().length > 512 || checkout.busy || draft.checkoutPending || checkout.denied} onClick={() => void checkout.voidSale(reason)}>Confirmar anulación</Button></FormFooter>
  </form></Modal></div>
}
function PaymentForm({ draft, checkout }: { draft: DraftController; checkout: ReturnType<typeof useSaleCheckout> }) {
  const [fields, setFields] = useState(emptyPayments)
  const [received, setReceived] = useState('')
  const sale = draft.server!
  const validation = paymentInputs(fields, sale.totalAmount)
  const cashApplied = validation.payments.find(payment => payment.method === 'cash')?.amount
  const tender = cashChange(received, cashApplied)
  const disabled = !draft.canCheckout || checkout.busy || checkout.denied
  return <form className="task-form" aria-label="Pagos de la venta" onSubmit={event => event.preventDefault()}>
    <FormSection title="Resumen del cobro">
      <ReadOnlyFields columns={2} entries={[[ 'Total a cobrar', `S/ ${decimalLabel(sale.totalAmount, 2)}` ],
        [ 'Suma de pagos', <span aria-live="polite">S/ {decimalLabel(validation.sum, 2)}</span> ]]} />
    </FormSection>
    <FormSection title="Medios de pago" columns={2}>
    {paymentMethods.map(({ method, label }) => <MoneyField key={method} label={`${label} (S/)`} maxLength={32}
      disabled={disabled} value={fields[method]} onChange={event => setFields({ ...fields, [method]: event.target.value })} />)}
    {cashApplied && <CashTender value={received} onChange={setReceived} result={tender} disabled={disabled} />}
    </FormSection>
    <p className="form-support">Registra los pagos recibidos. El efectivo excluye el vuelto. Al cobrar se descuenta el stock.</p>
    {validation.error && <p className="field-error" role="status">{validation.error}</p>}
    <FormFooter docked><Button type="button" pending={checkout.busy} disabled={disabled || Boolean(validation.error || tender.error)} onClick={() => { if (!disabled && !validation.error && !tender.error) void checkout.confirm(validation.payments) }}>Confirmar venta y registrar pagos</Button></FormFooter>
  </form>
}
