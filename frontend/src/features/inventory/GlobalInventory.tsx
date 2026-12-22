import { useState } from 'react'
import { Boxes } from 'lucide-react'
import { ApiErrorState, useTenantWorkspace } from '../access'
import { ChooseOperationBranch } from '../branches'
import { useAvailability } from '../catalog'
import { decimalLabel } from '../../shared/api/decimal'
import { DataSection } from '../../shared/ui/DataSection'
import { DataTable } from '../../shared/ui/DataTable'
import { Panel } from '../../shared/ui/Panel'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { SmartSearch } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'

export function GlobalInventory({ embedded = false, productsDirectory = false }: { embedded?: boolean; productsDirectory?: boolean }) {
  const workspace = useTenantWorkspace()
  const [draft, setDraft] = useState('')
  const [search, setSearch] = useState('')
  const [offset, setOffset] = useState(0)
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) })
  const canReadGlobal = workspace.access.role === 'owner'
  const balances = useAvailability({ q: search, offset, limit: 20 }, false, canReadGlobal)
  return <section className="operations">
    {!embedded && <PageHeader icon={Boxes} title={productsDirectory ? 'Productos' : 'Inventario'} />}
    {canReadGlobal && <DataSection toolbar={<SmartSearch label="Buscar existencias" placeholder="Nombre o código del producto"
      value={draft} onChange={event => setDraft(event.target.value)} maxLength={128} onClear={() => setDraft('')} />}
      footer={<PageControls offset={offset} count={balances.isError ? undefined : balances.data?.length}
        busy={balances.isFetching} change={setOffset} />}>
      {balances.isError && <ApiErrorState error={balances.error} retry={() => void balances.refetch()} />}
      {balances.isPending && <p role="status">Consultando existencias…</p>}
      {balances.isSuccess && balances.data.length === 0 && <p>No hay productos en esta consulta.</p>}
      {balances.isSuccess && balances.data.length > 0 && <DataTable label="Existencias consolidadas">
        <thead><tr><th scope="col">Producto</th><th scope="col" className="table-number">Físico (base)</th>
          <th scope="col" className="table-number">Vendible (base)</th></tr></thead>
        <tbody>{balances.data.map(row => <tr key={row.businessProductId}><th scope="row">{row.productName}</th>
          <td className="table-number">{decimalLabel(row.physicalStockBase)}</td>
          <td className="table-number">{decimalLabel(row.sellableStockBase)}</td>
        </tr>)}</tbody>
      </DataTable>}
    </DataSection>}
    <Panel className="operation-body"><ChooseOperationBranch path={productsDirectory ? 'productos' : 'inventario'} action="Consultar productos por sucursal" /></Panel>
  </section>
}
