import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, useBranchDirectory, useRuntime, useTenantWorkspace, verifiedAccess,
  workspaceAccessKey, WorkspaceContext } from '../access'
import { InventoryOpeningPanel } from '../inventory/InventoryOpeningPanel'
import { PurchasesPage } from '../purchasing/PurchasesPage'
import { receiptRequirements } from '../purchasing/receipt'
import { FormGrid } from '../../shared/ui/FormLayout'
import { Notice } from '../../shared/ui/Notice'
import { SelectField } from '../../shared/ui/TextField'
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
      {origin === 'purchase' ? <PurchasesPage key={target} embedded continuous initialDetail={detail} intakeComplete={complete} intakePending={pendingChange} />
        : baseUnit ? <><p>Presentación de apertura: {baseUnit.name} · unidad base</p>
          <InventoryOpeningPanel key={target} blocked={!detail.product.isActive} productCode={detail.product.internalCode}
            requirements={receiptRequirements(detail.product)} completed={complete} pendingChange={pendingChange} /></>
          : <Notice tone="warning">Configura una presentación base activa antes de registrar el saldo previo.</Notice>}
    </WorkspaceContext.Provider>}
  </section>
}
