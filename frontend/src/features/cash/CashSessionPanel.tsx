import { useId, useState } from 'react'
import { Banknote } from 'lucide-react'
import type { ReactNode } from 'react'
import { ApiErrorState } from '../access'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { MoneyField } from '../../shared/ui/NumericFields'
import { Notice } from '../../shared/ui/Notice'
import { Modal } from '../../shared/ui/Modal'
import { FormFooter, FormSection } from '../../shared/ui/FormLayout'
import { decimalInput, decimalLabel, maximumMoney } from '../../shared/api/decimal'
import type { CashController } from './useCashSession'
import { CashAge } from './CashAge'

export function CashSessionPanel({ cash, compact = false, blocked = false, actions }: { cash: CashController; compact?: boolean; blocked?: boolean; actions?: ReactNode }) {
  const form = useId()
  const [amount, setAmount] = useState('')
  const [opening, setOpening] = useState(false)
  const valid = decimalInput(amount, maximumMoney, 4, true)
  return <section className={compact ? 'cash-ticket-control' : 'panel pos-cash cash-session-overview'} aria-label="Tu caja en esta sucursal">
    {!compact && <>
    <div className="panel-heading"><h2 id="cash-title">Tu caja en esta sucursal</h2><Badge tone={cash.session ? 'success' : 'neutral'}>
      {cash.query.isPending ? 'Consultando caja' : cash.query.isError ? 'Estado sin verificar' : cash.session ? 'Caja abierta' : 'Sin caja abierta'}</Badge></div></>}
    <div className="pos-section-body">
      {!cash.connected && <p>La caja requiere una conexión real con MediPOS.</p>}
      {cash.query.isError && <ApiErrorState error={cash.query.error} title="No pudimos consultar la caja" />}
      {cash.error != null && <ApiErrorState error={cash.error} title="Revisa el resultado de apertura" />}
      {cash.session && cash.uncertain && <Notice tone="warning">Se encontró una caja abierta. Consulta el resultado de la apertura pendiente antes de crear un borrador.</Notice>}
      {cash.session ? !compact && <dl className="data-summary"><div><dt>Monto inicial registrado</dt><dd>S/ {decimalLabel(cash.session.openingAmount, 2)}</dd></div></dl> :
        cash.uncertain ? <Notice tone="warning">La apertura tiene un resultado pendiente. Consulta la caja; no se enviará otra apertura automáticamente.</Notice> :
          !cash.query.isPending && !cash.query.isError && cash.connected && <Button disabled={cash.pending || blocked} onClick={() => setOpening(true)}>Abrir caja</Button>}
      {!compact && actions && <div className="operation-actions">{actions}</div>}
      {!compact && cash.session && <CashAge key={cash.session.cashSessionId} openedAt={cash.session.openedAt} />}
      {!compact && !cash.session && !cash.query.isPending && !cash.query.isError && !cash.uncertain && <p className="data-caption">Caja cerrada: ábrela para cobrar.</p>}
      {cash.query.isError && <Button variant="quiet" onClick={() => void cash.refresh()} disabled={cash.pending || cash.query.isFetching || !cash.connected}>Reintentar lectura de caja</Button>}
      {cash.uncertain && !opening && <Button data-recovery-focus variant="secondary" disabled={cash.pending} onClick={() => setOpening(true)}>Revisar apertura pendiente sin reenviar</Button>}
    </div>
    <Modal open={opening && (!cash.session || cash.uncertain)} size="sm" icon={Banknote} dockedActions title="Abrir caja en esta sucursal" onClose={() => { setOpening(false); setAmount('') }} onRecoveryClose={() => setOpening(false)} busy={cash.pending} recovery={cash.uncertain}>
      <div className="pos-section-body">
        {cash.error != null && <ApiErrorState error={cash.error} />}
        {cash.uncertain && <><Notice tone="warning">Apertura pendiente de verificar. No la repitas aunque no aparezca todavía una caja abierta.</Notice><Button disabled={cash.pending || cash.query.isFetching} onClick={() => void cash.refresh()}>Consultar resultado de apertura</Button></>}
        <form id={form} onSubmit={event => { event.preventDefault(); if (!blocked) void cash.open(amount) }}>
          <FormSection title="Efectivo en caja">
            <MoneyField allowZero label="Monto inicial de caja (S/)" value={amount} maxLength={32} required
              hint="Efectivo físico inicial, no pagos electrónicos."
              error={amount && !valid ? 'Escribe un importe no negativo válido.' : undefined} onChange={event => setAmount(event.target.value)} disabled={cash.pending || cash.uncertain || blocked} />
          </FormSection>
          <FormFooter docked><Button form={form} type="submit" pending={cash.pending} disabled={!valid || cash.query.isFetching || cash.uncertain || blocked}>Confirmar apertura</Button></FormFooter>
        </form>
      </div>
    </Modal>
  </section>
}
