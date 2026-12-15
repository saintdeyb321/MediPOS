import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, sessionAudience, useRuntime, useTenantWorkspace } from '../access'
import { consolidatedKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { DataTable } from '../../shared/ui/DataTable'
import { reportsApi } from './api'
import { initialFilters } from './filters'

export function BranchOperationOverview({ kind }: { kind: 'cash' | 'transfers' }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const filters = initialFilters('', w.access.evaluatedAtUtc)
  const query = useQuery({
    queryKey: consolidatedKey(w, 'branch-overview', ...sessionAudience(w.session)!, w.access.membershipId, filters.from),
    queryFn: ({ signal }) => reportsApi(http!).read(w, filters, signal),
    enabled: Boolean(http), staleTime: 20_000, gcTime: 120_000,
  })
  if (!http) return null
  if (query.isError) return <ApiErrorState error={query.error} retry={() => void query.refetch()} />
  if (query.data?.kind !== 'overview') return <p role="status">Consultando sucursales…</p>
  return <DataTable label={kind === 'cash' ? 'Cajas por sucursal' : 'Transferencias por sucursal'}>
    <thead><tr><th scope="col">Sucursal</th>{kind === 'cash' ? <th scope="col" className="table-number">Cajas abiertas</th> : <>
      <th scope="col" className="table-number">Mercadería por recibir</th><th scope="col" className="table-number">Mercadería en tránsito</th>
      <th scope="col" className="table-number">Envíos por despachar</th><th scope="col" className="table-number">Sencillo por recibir</th>
    </>}</tr></thead>
    <tbody>{query.data.data.branches.map(branch => <tr key={branch.branchId}><th scope="row">{branch.branchName}</th>{kind === 'cash'
      ? <td className="table-number">{decimalLabel(branch.openCashSessionCount)}</td> : <>
        <td className="table-number">{decimalLabel(branch.pendingProductTransfersBeforeDispatchInCount)}</td>
        <td className="table-number">{decimalLabel(branch.inTransitProductTransfersInCount)}</td>
        <td className="table-number">{decimalLabel(branch.pendingProductTransfersBeforeDispatchOutCount)}</td>
        <td className="table-number">{decimalLabel(branch.pendingCashTransfersInCount)}</td>
      </>}</tr>)}</tbody>
  </DataTable>
}
