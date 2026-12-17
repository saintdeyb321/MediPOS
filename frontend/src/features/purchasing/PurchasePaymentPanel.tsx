import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { tenantKey } from '../../shared/api/contracts'
import { commercialMoneyInput, decimalLabel } from '../../shared/api/decimal'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { Button } from '../../shared/ui/Button'
import { DateText } from '../../shared/ui/DateText'
import { MoneyField } from '../../shared/ui/NumericFields'
import { TextField } from '../../shared/ui/TextField'
import { purchasingApi } from './api'

export function PurchasePaymentPanel({ purchaseId }: { purchaseId: string }) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const client = useQueryClient()
  const api = http && purchasingApi(http)
  const queryKey = ['purchase-payments', w.session.userId, w.access.membershipId, w.tenantId, purchaseId]
  const query = useQuery({ queryKey, queryFn: ({ signal }) => api!.payments(w, purchaseId, signal), enabled: Boolean(api) })
  const post = usePostedDocument(queryKey.join('/'), async (id, signal) => {
    const balance = await api!.payments(w, purchaseId, signal)
    const found = balance.entries.find(entry => entry.requestId === id)
    if (!found) throw new ApiError(404, 'operation.not_observed')
    return found
  }, Boolean(api))
  useNavigationProtection({ busy: post.busy, pending: Boolean(post.pending) })
  const [amount, setAmount] = useState('')
  const [reference, setReference] = useState('')
  const [reversal, setReversal] = useState<string | null>(null)
  const numeric = commercialMoneyInput(amount)
  const disabled = Boolean(post.pending || post.busy || query.isError || !query.data || !api)
  return <section className="operation-body" aria-label="Pagos de la compra">
    <h2>Pagos de la compra</h2>
    <p className="form-support">Registro administrativo. No realiza un desembolso de caja.</p>
    {query.isError && <ApiErrorState error={query.error} retry={() => void query.refetch()} />}
    {post.error != null && <ApiErrorState error={post.error} />}
    {post.pending && (post.verified ? <Button onClick={() => void post.open(() => {
      void client.invalidateQueries({ queryKey })
      void client.invalidateQueries({ queryKey: tenantKey(w, 'purchase-payables') })
      setReference(''); setAmount(''); setReversal(null)
    })}>Ver pagos actualizados</Button> : <Button disabled={post.busy} onClick={() => void post.recover()}>Consultar constancia del pago</Button>)}
    {query.data && !query.isError && <>
      <p>Saldo S/ {decimalLabel(query.data.balance, 2)} · Vence <DateText value={query.data.dueDate} dateOnly /> · {{ pending: 'Pendiente', partial: 'Parcial', paid: 'Pagado' }[query.data.status]}</p>
      <ul>{query.data.entries.map(entry => <li key={entry.id}>{entry.reversesPaymentId ? 'Reversión' : 'Pago'} S/ {decimalLabel(entry.amount, 2)} · {entry.reference}
        {!entry.reversesPaymentId && !query.data.entries.some(row => row.reversesPaymentId === entry.id) &&
          <Button variant="quiet" disabled={disabled} onClick={() => { setReversal(entry.id); setReference('') }}>Corregir pago</Button>}</li>)}</ul>
      {(reversal || query.data.status !== 'paid') && <form className="operation-body" onSubmit={event => {
        event.preventDefault()
        if (!api || disabled || !reference.trim() || (!reversal && !numeric)) return
        void post.submit((id, signal) => api.pay(w, purchaseId,
          { amount: reversal ? null : numeric, reference: reference.trim(), ...(reversal ? { reversesPaymentId: reversal } : {}) }, id, signal))
      }}>
        {!reversal && <MoneyField label="Importe del pago" value={amount} onChange={event => setAmount(event.target.value)} disabled={disabled} required />}
        <TextField label={reversal ? 'Motivo de la corrección' : 'Constancia o referencia del pago'} value={reference} maxLength={256} onChange={event => setReference(event.target.value)} disabled={disabled} required />
        <div className="operation-actions"><Button type="submit" disabled={disabled || !reference.trim() || (!reversal && !numeric)}>{reversal ? 'Confirmar reversión' : 'Registrar pago'}</Button>
          {reversal && <Button variant="quiet" disabled={disabled} onClick={() => { setReversal(null); setReference('') }}>Cancelar</Button>}</div>
      </form>}
    </>}
  </section>
}
