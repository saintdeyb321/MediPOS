import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiErrorState, useBranchDirectory, useRuntime, useTenantWorkspace, useWorkspace, verifiedAccess,
  workspaceAccessKey, WorkspaceContext } from '../access'
import { InventoryOpeningPanel } from '../inventory/InventoryOpeningPanel'
import { ReceiptEditor } from '../purchasing/ReceiptEditor'
import { SuppliersPanel } from '../purchasing/SuppliersPanel'
import { purchasingApi } from '../purchasing/api'
import type { Supplier } from '../purchasing/api'
import type { ReceiptLine } from '../purchasing/receipt'
import { receiptRequirements } from '../purchasing/receipt'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { Button } from '../../shared/ui/Button'
import { FormGrid } from '../../shared/ui/FormLayout'
import { Notice } from '../../shared/ui/Notice'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import type { ProductDetail } from './api'

export type IntakeOrigin = '' | 'opening' | 'purchase'

export function CatalogIntake({ detail, origin, branchId, change, complete, pending, pendingChange }: {
  detail: ProductDetail; origin: IntakeOrigin; branchId: string; pending: boolean;
  change: (origin: IntakeOrigin, branch: string) => void; complete: () => void; pendingChange: (value: boolean) => void
}) {
  const w = useTenantWorkspace()
  const { service } = useRuntime()
  const branches = useBranchDirectory(w.tenantId, w.session)
  const rows = branches.isSuccess ? branches.data : []
  const selected = rows.find(row => row.id === (branchId || w.branchId)) ?? (!branchId && rows.length === 1 ? rows[0] : undefined)
  const target = selected?.id ?? ''
  const access = useQuery({
    queryKey: workspaceAccessKey(w.tenantId, target, w.session),
    queryFn: ({ signal }) => service.access(w.tenantId, target, signal),
    enabled: Boolean(target && origin && w.viewReady !== false), staleTime: 15_000,
    refetchOnWindowFocus: 'always', refetchOnReconnect: 'always',
  })
  const context = verifiedAccess(access.data, w.session, w.tenantId, target)
  const instance = target && origin && selected && access.isSuccess && access.data.isAllowed && context?.role === 'owner'
    && context.membershipId === w.access.membershipId
  const baseUnit = detail.units.find(row => row.isBaseUnit && row.isActive)
  return <section aria-label="Existencias opcionales" className="task-form">
    <Notice>Producto guardado · {detail.product.name} · {detail.product.internalCode}</Notice>
    <FormGrid>
      <SelectField label="Origen de las existencias" disabled={pending} value={origin}
        onChange={event => change(event.target.value as IntakeOrigin, branchId || target)}>
        <option value="">Selecciona un origen</option><option value="opening">Mercadería existente</option><option value="purchase">Compra nueva</option>
      </SelectField>
      <SelectField label="Sucursal del ingreso" disabled={pending || !branches.isSuccess} value={target}
        onChange={event => change(origin, event.target.value)}>
        <option value="">Selecciona una sucursal</option>{rows.map(row => <option key={row.id} value={row.id}>{row.name}</option>)}
      </SelectField>
    </FormGrid>
    {access.isError && <ApiErrorState error={access.error} />}
    {origin && target && access.isSuccess && !instance && <Notice tone="error">La sucursal elegida no admite este ingreso.</Notice>}
    {instance && <WorkspaceContext.Provider value={{ ...w, branch: selected, branchId: target, access: context }}>
      {origin === 'purchase' ? <CatalogPurchase key={target} detail={detail} complete={complete} pendingChange={pendingChange} />
        : baseUnit ? <><p>Presentación de apertura: {baseUnit.name} · unidad base</p>
          <InventoryOpeningPanel key={target} blocked={!detail.product.isActive} productCode={detail.product.internalCode}
            requirements={receiptRequirements(detail.product)} completed={complete} pendingChange={pendingChange} /></>
          : <Notice tone="warning">Configura una presentación base activa antes de registrar el saldo previo.</Notice>}
    </WorkspaceContext.Provider>}
  </section>
}

function CatalogPurchase({ detail, complete, pendingChange }: {
  detail: ProductDetail; complete: () => void; pendingChange: (pending: boolean) => void
}) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const client = useQueryClient()
  const [supplier, setSupplier] = useState<Supplier | null>(null)
  const [supplierBusy, setSupplierBusy] = useState(false)
  const [reference, setReference] = useState('')
  const write = usePostedDocument(`medipos-receipt-v1/${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`,
    (id, signal) => purchasingApi(http!).recoverReceipt(w, id, signal), Boolean(http))
  const locked = !http || supplierBusy || write.busy || Boolean(write.pending)
  useNavigationProtection({ busy: write.busy, pending: Boolean(write.pending) })
  useEffect(() => { pendingChange(Boolean(write.pending)) }, [pendingChange, write.pending])
  function post(lines: ReceiptLine[]) {
    if (!http || locked || !lines.length || lines.some(row => !/^[1-9]\d{0,9}$/.test(row.revision) || Number(row.revision) > 4294967295)) return
    void write.submit((id, signal) => purchasingApi(http).receive(w, supplier?.id ?? null, reference.trim() || null,
      lines.map(row => ({ line: row.input, expectedProductVersion: Number(row.revision) })), id, signal))
  }
  return <div className="operation-body">
    {write.error != null && <ApiErrorState error={write.error} />}
    {write.pending ? <>
      <Notice tone={write.verified ? 'info' : 'warning'}>{write.verified ? 'Ingreso de mercadería confirmado' : 'Producto guardado · ingreso pendiente de verificar'}</Notice>
      {write.verified ? <Button onClick={() => void write.open(() => {
        void invalidateWorkspaceReads(client, w.tenantId, [w.branchId],
          ['stock-availability', 'home-dashboard', 'branch-overview', 'stock-movements', 'purchase-history', 'product-search', 'stock', 'inventory-lots', 'inventory-expiring'])
        complete()
      })}>Finalizar ingreso</Button>
        : <Button disabled={!http || write.busy} onClick={() => void write.recover()}>Consultar constancia del ingreso</Button>}
    </> : <>
      <SuppliersPanel selected={supplier} select={setSupplier} disabled={locked} onBusyChange={setSupplierBusy} />
      <TextField label="Referencia del comprobante (opcional)" maxLength={256} value={reference} disabled={locked} onChange={event => setReference(event.target.value)} />
      <ReceiptEditor disabled={locked} replacing={false} direct={post} initialDetail={detail} />
    </>}
  </div>
}
