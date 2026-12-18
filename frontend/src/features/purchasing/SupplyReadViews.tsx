import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ApiErrorState, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { ProductLookup } from '../catalog'
import { tenantKey } from '../../shared/api/contracts'
import { add, decimalLabel, multiply } from '../../shared/api/decimal'
import { JsonNumber } from '../../shared/api/exactJson'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { PageControls } from '../../shared/ui/PageControls'
import { purchasingApi } from './api'

const negativeOne = new JsonNumber('-1')

export function PurchaseCostsDirectory({ supplierId }: { supplierId?: string }) {
  const [product, setProduct] = useState<{ id: string; name: string }>()
  return <div className="operation-body">
    <ProductLookup administrative onSelect={detail => setProduct(detail.product)} />
    {product && <><h2>{product.name}</h2><PurchaseCostHistory key={product.id} productId={product.id} supplierId={supplierId} /></>}
  </div>
}

export function PurchaseCostHistory({ productId, supplierId }: { productId: string; supplierId?: string }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const history = useQuery({ queryKey: tenantKey(w, 'purchase-costs', w.session.userId, w.access.membershipId, 'history', productId, offset, supplierId),
    queryFn: ({ signal }) => purchasingApi(http!).costHistory(w, productId, offset, signal, supplierId), enabled: Boolean(http) })
  return <>
    {history.isError && <ApiErrorState error={history.error} />}
    {history.isPending && <p role="status">Consultando costos…</p>}
    {history.isSuccess && (history.data.length === 0 ? <p>No hay costos netos confirmados en esta página.</p>
      : <DataTable label="Historial de costos netos confirmados">
        <thead><tr><th scope="col">Fecha</th><th scope="col">Proveedor</th><th scope="col">Presentación</th><th scope="col">Factor a base</th><th scope="col">Costo neto</th></tr></thead>
        <tbody>{history.data.map((row, index) => <tr key={`${row.purchaseId}/${index}`}>
          <th scope="row"><DateText value={row.commercialDate ?? row.confirmedAt} dateOnly={Boolean(row.commercialDate)} /></th>
          <td>{row.supplierName ?? 'Sin proveedor registrado'}</td><td>{row.unitName}</td>
          <td>{decimalLabel(row.conversionToBase)}</td><td>S/ {decimalLabel(row.unitCost, 2)}</td>
        </tr>)}</tbody>
      </DataTable>)}
    <PageControls offset={offset} count={history.data?.length} busy={history.isFetching} change={setOffset} />
  </>
}

export function OutstandingPurchases({ open, supplierId }: { open?: (purchaseId: string) => void; supplierId?: string }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const branches = useBranchDirectory(w.tenantId, w.session)
  const [offset, setOffset] = useState(0)
  const payables = useQuery({ queryKey: tenantKey(w, 'purchase-payables', w.session.userId, w.access.membershipId, offset, supplierId),
    queryFn: ({ signal }) => purchasingApi(http!).payables(w, offset, signal, supplierId), enabled: Boolean(http) })
  return <>
    {payables.isError && <ApiErrorState error={payables.error} />}
    {payables.isPending && <p role="status">Consultando pagos pendientes…</p>}
    {payables.isSuccess && (payables.data.length === 0 ? <p>No hay pagos pendientes en esta página.</p>
      : <DataTable label="Obligaciones de compra pendientes">
        <thead><tr><th scope="col">Comprobante</th><th scope="col">Proveedor</th><th scope="col">Vencimiento</th><th scope="col">Saldo</th><th scope="col">Acción</th></tr></thead>
        <tbody>{payables.data.map(row => <tr key={row.purchaseId}>
          <th scope="row">{row.reference ?? 'Sin referencia'}</th><td>{row.supplier ?? 'Sin proveedor registrado'}</td>
          <td><DateText value={row.dueDate} dateOnly /></td><td>S/ {decimalLabel(add(row.principal, multiply(row.paid, negativeOne)), 2)}</td>
          <td>{open && w.branchId === row.branchId ? <button type="button" className="button quiet" onClick={() => open(row.purchaseId)}>Ver compra</button>
            : branches.data?.some(branch => branch.id === row.branchId)
              ? <Link className="button quiet" to={`/boticas/${w.tenantId}/sucursales/${row.branchId}/abastecimiento?purchase=${row.purchaseId}`}>Ver compra</Link>
              : <span>Sucursal fuera del ámbito operativo</span>}</td>
        </tr>)}</tbody>
      </DataTable>)}
    <PageControls offset={offset} count={payables.data?.length} busy={payables.isFetching} change={setOffset} />
  </>
}
