import { useState } from 'react'
import { ClipboardList } from 'lucide-react'
import { ApiErrorState } from '../access'
import { ChooseOperationBranch } from '../branches/ChooseOperationBranch'
import { DataTable } from '../../shared/ui/DataTable'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'
import { PageControls } from '../../shared/ui/PageControls'
import { Badge } from '../../shared/ui/Badge'
import { useSuppliers } from './useSuppliers'
import { SectionTabs } from '../../shared/ui/SectionTabs'
import { PurchaseHistory } from './PurchaseHistory'
import { OutstandingPurchases, PurchaseCostsDirectory } from './SupplyReadViews'
import { supplySections } from './supplySections'

const sections = [{ id: 'history', label: 'Historial' }, { id: 'suppliers', label: 'Proveedores' }] as const

export function GlobalPurchases({ continuous = false }: { continuous?: boolean }) {
  const [offset, setOffset] = useState(0)
  const [section, setSection] = useState<'history' | 'suppliers' | 'costs' | 'payables'>('history')
  const suppliers = useSuppliers(offset, section === 'suppliers')
  return <section className="operations">
    <PageHeader icon={ClipboardList} title={continuous ? 'Abastecimiento' : 'Ingresos de mercadería'} />
    <Panel className="operation-body">
      <ChooseOperationBranch path={continuous ? 'abastecimiento?nueva=1' : 'compras?nueva=1'} action="Registrar ingreso en la sucursal" />
      <SectionTabs label="Secciones de ingresos" items={continuous ? supplySections : sections} value={section} change={setSection}>
      {section === 'history' ? <PurchaseHistory /> : section === 'costs' ? <PurchaseCostsDirectory /> :
        section === 'payables' ? <OutstandingPurchases /> : <>
      <h2>Proveedores de la botica</h2>
      {suppliers.isError && <ApiErrorState error={suppliers.error} retry={() => void suppliers.refetch()} />}
      {suppliers.isPending && <p role="status">Consultando proveedores…</p>}
      {suppliers.isSuccess && !suppliers.data.length && <p>No hay proveedores en esta página.</p>}
      {suppliers.isSuccess && suppliers.data.length > 0 && <DataTable label="Proveedores de la botica" density="compact">
        <thead><tr><th scope="col">Proveedor</th><th scope="col">RUC</th><th scope="col">Contacto</th><th scope="col">Estado</th></tr></thead>
        <tbody>{suppliers.data.map(row => <tr key={row.id}><th scope="row">{row.name}</th><td>{row.ruc ?? 'Sin RUC'}</td>
          <td>{row.contact ?? 'Sin contacto'}</td><td><Badge tone={row.isActive ? 'success' : 'neutral'}>{row.isActive ? 'Activo' : 'Inactivo'}</Badge></td>
        </tr>)}</tbody>
      </DataTable>}
      <PageControls offset={offset} count={suppliers.data?.length} busy={suppliers.isFetching} change={setOffset} />
      </>}
      </SectionTabs>
    </Panel>
  </section>
}
