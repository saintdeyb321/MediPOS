import { ApiErrorState } from '../access'
import { PageControls } from '../../shared/ui/PageControls'
import { EmptyState } from '../../shared/ui/States'
import { SelectField } from '../../shared/ui/TextField'
import type { useTransferCash } from './useTransferCash'

export function CashSelection({ cash, disabled, label }: { cash: ReturnType<typeof useTransferCash>; disabled: boolean; label: string }) {
  return <section className="operation-body" aria-label={label}>
    {cash.choices.isFetching && <p role="status">Consultando cajas abiertas…</p>}
    {cash.choices.isError && <ApiErrorState error={cash.choices.error} title="No pudimos consultar las cajas" retry={() => void cash.choices.refetch()} />}
    {(!cash.choices.isSuccess || cash.choices.data.length > 0) && <SelectField label={label} value={cash.id} disabled={disabled || cash.choices.isError || cash.choices.isFetching}
      onChange={event => cash.setId(event.target.value)}>
      <option value="">Elige una caja abierta</option>
      {!cash.choices.isError && cash.choices.data?.map(row => <option key={row.id} value={row.id}>{row.label}</option>)}
    </SelectField>}
    {cash.choices.isSuccess && cash.choices.data.length === 0 && <EmptyState title="No hay cajas abiertas"
      description={cash.offset > 0 ? 'Vuelve a la página anterior para elegir una caja.' : 'Abre una caja en esta sucursal y vuelve para continuar.'} />}
    <PageControls size={50} offset={cash.offset} count={cash.owner && cash.choices.isSuccess ? cash.choices.data.length : 0}
      busy={disabled || cash.choices.isFetching} change={value => { cash.setId(''); cash.setOffset(value) }} />
    {cash.status.isError && <ApiErrorState error={cash.status.error} title="No pudimos verificar la caja" retry={() => void cash.status.refetch()} />}
    {cash.status.isFetching && <p role="status">Verificando caja…</p>}
    {cash.status.data?.status === 'closed' && <p>La caja está cerrada. Elige otra caja abierta.</p>}
  </section>
}
