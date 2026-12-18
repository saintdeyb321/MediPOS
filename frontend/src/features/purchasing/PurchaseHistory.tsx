import { SmartSearch } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ApiErrorState, sessionAudience, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { consolidatedKey, scopedKey } from '../../shared/api/contracts'
import { Badge } from '../../shared/ui/Badge'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { decimalLabel } from '../../shared/api/decimal'
import { PageControls } from '../../shared/ui/PageControls'
import { purchasingApi } from './api'
import type { Purchase } from './api'

export function PurchaseHistory({ open, supplierId }: { open?: (id: string) => void; supplierId?: string }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const [draftSearch, setDraftSearch] = useState('')
  const [search, setSearch] = useState('')
  useDebouncedCommit(draftSearch.trim(), search, () => { setOffset(0); setSearch(draftSearch.trim()) })
  const branches = useBranchDirectory(w.tenantId, w.session)
  const parameters = [...sessionAudience(w.session)!, w.access.membershipId, offset, search, supplierId]
  const history = useQuery({
    queryKey: w.branchId ? scopedKey({ ...w, branchId: w.branchId }, 'purchase-history', ...parameters)
      : consolidatedKey(w, 'purchase-history', ...parameters),
    queryFn: ({ signal }) => purchasingApi(http!).history(w, w.branchId, offset, signal, search, supplierId),
    enabled: Boolean(http && w.viewReady !== false && (w.branchId || w.access.role === 'owner')),
  })
  function action(row: Purchase) {
    if (open) return <button type="button" className="button quiet" onClick={() => open(row.id)}>Ver ingreso</button>
    if (branches.data?.some(branch => branch.id === row.branchId))
      return <Link className="button quiet" to={`/boticas/${w.tenantId}/sucursales/${row.branchId}/abastecimiento?purchase=${row.id}`}>Ver ingreso</Link>
    return <span>Sin acceso verificado</span>
  }
  return <>
    <SmartSearch label="Buscar por proveedor o referencia" value={draftSearch} maxLength={128}
      onChange={event => setDraftSearch(event.target.value)} onClear={() => setDraftSearch('')} />
    {history.isError && <ApiErrorState error={history.error} retry={() => void history.refetch()} />}
    {history.isPending && <p role="status">Consultando historial…</p>}
    {history.isSuccess && history.data.length === 0 && <p>{search ? 'Sin ingresos que coincidan.' : 'No hay ingresos en esta página.'}</p>}
    {history.isSuccess && history.data.length > 0 && <DataTable label="Historial de ingresos">
      <thead><tr><th scope="col">Referencia</th><th scope="col">Proveedor</th><th scope="col">Sucursal</th><th scope="col">Fecha</th><th scope="col">Condición</th><th scope="col">Importe</th><th scope="col">Estado</th><th scope="col">Acción</th></tr></thead>
      <tbody>{history.data.map(row => <tr key={row.id}><th scope="row">{row.documentReference ?? 'Sin referencia'}</th>
        <td>{row.supplierNameSnapshot ?? 'Sin dato registrado'}</td>
        <td>{branches.data?.find(branch => branch.id === row.branchId)?.name ?? 'Sin verificar'}</td><td><DateText value={row.commercialDate ?? row.createdAt} dateOnly={Boolean(row.commercialDate)} /></td>
        <td>{row.paymentCondition === 'cash' ? 'Contado' : row.paymentCondition === 'credit' ? <>Crédito · <DateText value={row.dueDate} dateOnly /></> : 'Sin condición registrada'}</td>
        <td>{row.documentaryTotal != null ? `S/ ${decimalLabel(row.documentaryTotal, 2)}` : 'Sin dato registrado'}</td>
        <td><Badge tone={row.status === 'confirmed' ? 'success' : 'info'}>{row.status === 'confirmed' ? 'Confirmada' : 'Borrador'}</Badge></td>
        <td>{action(row)}</td></tr>)}</tbody>
    </DataTable>}
    <PageControls offset={offset} count={history.data?.length} busy={history.isFetching} change={setOffset} />
  </>
}
