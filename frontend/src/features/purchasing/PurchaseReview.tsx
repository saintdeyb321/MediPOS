import { useQueries } from '@tanstack/react-query'
import { DataTable } from '../../shared/ui/DataTable'
import { catalogApi } from '../catalog'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { scopedKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { ApiError } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { DateText } from '../../shared/ui/DateText'
import type { PurchaseView } from './api'
import { receiptRequirements, receiptTotal } from './receipt'

export function PurchaseReview({ view, disabled, confirm }: { view: PurchaseView; disabled: boolean; confirm: () => void }) {
  const w = useWorkspace(); const { http } = useRuntime()
  const ids = [...new Set(view.lines.map(row => row.businessProductId))]
  const products = useQueries({ queries: ids.map(id => ({ queryKey: scopedKey(w, 'catalog-detail', w.session.userId, w.access.membershipId, id),
    queryFn: ({ signal }: { signal: AbortSignal }) => { if (!http) throw new ApiError(0, 'client.https_required'); return catalogApi(http).detail(w, id, signal) },
    enabled: Boolean(http), retry: false, staleTime: 30_000, refetchOnWindowFocus: false })) })
  const ready = view.lines.length > 0 && products.every(row => row.isSuccess && !row.isError) && view.lines.every(line => {
    const product = products[ids.indexOf(line.businessProductId)]?.data?.product
    if (!product?.isActive) return false
    const requirements = receiptRequirements(product)
    return (!requirements.batch || Boolean(line.batchNumber?.trim())) && (!requirements.expiration || Boolean(line.expirationDate))
  })
  return <section aria-label="Recepción persistida"><h2>{view.purchase.status === 'confirmed' ? 'MERCADERÍA REGISTRADA' : 'Revisar recepción persistida'}</h2>
    <p>Referencia: {view.purchase.documentReference ?? 'Sin referencia'} · Estado: {view.purchase.status === 'confirmed' ? 'Confirmada' : 'Borrador'} · Creada <DateText value={view.purchase.createdAt} /></p>
    <p>{view.purchase.supplierNameSnapshot ?? (view.purchase.supplierId ? 'Proveedor registrado en el directorio.' : 'Recepción sin proveedor registrado.')}</p>
    {Boolean(view.distribution?.length) && <div><h3>Distribución</h3><ul>{view.distribution?.map(row => <li key={row.transferId}>{row.destinationBranchName} · {{ requested: 'Reservado', approved: 'Aprobado para despacho', in_transit: 'En tránsito', received: 'Recibido', cancelled: 'Cancelado' }[row.status]}</li>)}</ul></div>}
    {view.purchase.confirmedAt && <p>Confirmación del servidor: <DateText value={view.purchase.confirmedAt} />. No repetir la recepción.</p>}
    {products.some(row => row.isError) && <ApiErrorState error={products.find(row => row.isError)?.error} title="No pudimos verificar los productos de la recepción" />}
    <DataTable label="Líneas guardadas de la recepción" density="compact"><caption>Líneas consultadas en el servidor</caption><thead><tr><th>Producto / presentación guardada</th><th>Cantidad / base</th><th>Costo por presentación</th><th>Lote / vencimiento</th></tr></thead><tbody>{view.lines.map(line => <tr key={line.id}><td>{products[ids.indexOf(line.businessProductId)]?.data?.product.name ?? 'Nombre no disponible'} · {line.unitNameSnapshot}</td><td>{decimalLabel(line.quantity)} / {decimalLabel(line.baseQuantity)}</td><td>S/ {decimalLabel(line.unitCost, 2)}</td><td>{line.batchNumber ?? 'No informado'} / {line.expirationDate ?? 'No informado'}</td></tr>)}</tbody></DataTable>
    {!view.lines.length && <p>La recepción todavía no tiene líneas persistidas.</p>}
    <p>Importe documental calculado desde las líneas guardadas: S/ {decimalLabel(receiptTotal(view.lines), 2)}.</p>
    {view.purchase.status === 'draft' && <><p>Confirma solo la mercadería que recibiste físicamente en {w.branch.name}. Esta acción registra los lotes y el ingreso de stock.</p>
      {!ready && <p>Falta verificar productos activos o completar lote/vencimiento de medicamentos antes de confirmar.</p>}
      <Button disabled={disabled || !ready} onClick={confirm}>Confirmar recepción de mercadería</Button>
    </>}
  </section>
}
