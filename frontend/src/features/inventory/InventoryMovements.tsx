import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, sessionAudience, useRuntime, useTenantWorkspace } from '../access'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { PageControls } from '../../shared/ui/PageControls'
import { inventoryApi } from './api'

const kindLabels: Record<string, string> = {
  opening: 'Apertura', purchase_receipt: 'Compra', intake: 'Ingreso asignado', adjustment: 'Ajuste', sale: 'Venta',
  sale_reversal: 'Anulación', transfer_dispatch: 'Despacho', transfer_receipt: 'Recepción de traslado',
}

export function InventoryMovements({ productId }: { productId?: string } = {}) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const audience = [...sessionAudience(w.session)!, w.access.membershipId, offset, productId ?? 'all']
  const query = useQuery({
    queryKey: w.branchId ? scopedKey({ ...w, branchId: w.branchId }, 'stock-movements', ...audience)
      : consolidatedKey(w, 'stock-movements', ...audience),
    queryFn: ({ signal }) => inventoryApi(http!).movements(w, w.branchId, offset, signal, productId),
    enabled: Boolean(http && w.viewReady !== false && w.access.role === 'owner'),
  })
  return <DataSection footer={<PageControls offset={offset} count={query.data?.length} busy={query.isFetching} change={setOffset} />}>
    {query.isError && <ApiErrorState error={query.error} retry={() => void query.refetch()} />}
    {query.isPending && <p role="status">Consultando movimientos…</p>}
    {query.isSuccess && query.data.length === 0 && <p>No hay movimientos en esta página.</p>}
    {query.isSuccess && query.data.length > 0 && <DataTable label="Movimientos históricos">
      <thead><tr><th scope="col">Fecha</th><th scope="col">Producto</th><th scope="col">Sucursal</th><th scope="col">Movimiento</th>
        <th scope="col" className="table-number">Variación (base)</th></tr></thead>
      <tbody>{query.data.map(row => <tr key={row.id}><td><DateText value={row.occurredAt} /></td><th scope="row">{row.productName}</th>
        <td>{row.branchName}</td><td>{kindLabels[row.kind] ?? 'Movimiento registrado'}</td><td className="table-number">{decimalLabel(row.quantityDeltaBase)}</td></tr>)}</tbody>
    </DataTable>}
  </DataSection>
}
