import { useState } from 'react'
import { ArrowRight, ShieldAlert, Store } from 'lucide-react'
import { Link, Navigate, useSearchParams } from 'react-router'
import { ApiErrorState, openLicense, roleLabels, useLicenseBoundary } from '../access'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { SmartSearch } from '../../shared/ui/TextField'
import { Panel } from '../../shared/ui/Panel'
import { PageHeader } from '../../shared/ui/PageHeader'
import { EmptyState, LoadingState } from '../../shared/ui/States'
import { useTenants } from './useTenants'
import { LicenseBadge, LicenseBlockDialog } from './LicenseBlock'

export function TenantSelection() {
  const { tenants, rows } = useTenants()
  const [params, setParams] = useSearchParams()
  const explicit = params.has('elegir')
  const [filter, setFilter] = useState('')
  const [details, setDetails] = useState<string | null>(null)
  const earliest = Math.min(...rows.map(tenant => tenant.licenseDeadline ?? Infinity))
  const verifyingExpiry = useLicenseBoundary(Number.isFinite(earliest) ? earliest : undefined, tenants.refetch)
  const single = !explicit && tenants.isSuccess && tenants.isFetchedAfterMount && rows.length === 1 && !tenants.hasNextPage ? rows[0] : undefined
  const blocked = rows.find(row => row.tenantId === (details ?? single?.tenantId) && !openLicense(row.license))
  const visible = rows.filter(tenant => tenant.tradingName.toLocaleLowerCase('es-PE').includes(filter.trim().toLocaleLowerCase('es-PE')))
  if (single && !verifyingExpiry && !tenants.isFetching && openLicense(single.license))
    return <Navigate to={`/boticas/${single.tenantId}/sucursales`} replace />
  if (tenants.isPending || !tenants.isError && verifyingExpiry || tenants.isFetching && !tenants.isFetchedAfterMount)
    return <LoadingState label="Buscando tus boticas…" />
  if (tenants.isError) return <>
    <PageHeader title="Selecciona tu botica" />
    <ApiErrorState error={tenants.error} retry={() => void tenants.refetch()} title="No pudimos recuperar tus boticas" />
  </>
  return <>
    <PageHeader title="Selecciona tu botica" description={rows.length > 1 || tenants.hasNextPage ? 'Elige dónde vas a trabajar.' : undefined} />
    {tenants.isSuccess && !rows.length && <Panel><EmptyState title="Aún no tienes una botica asignada"
      description="Usa la cuenta de Google que recibió la invitación o solicita acceso al responsable de la botica."
      icon={<Store />} /></Panel>}
    {rows.length >= 5 && <SmartSearch label="Filtrar boticas mostradas" placeholder="Nombre de botica" onClear={() => setFilter('')} value={filter} onChange={event => setFilter(event.target.value)} />}
    {rows.length > 0 && !visible.length && <p>No hay coincidencias entre las boticas mostradas.</p>}
    {visible.length > 0 && <div className="selection-grid">
      {visible.map(tenant => {
        const allowed = openLicense(tenant.license)
        const content = <>
        <span className="selection-card-top"><span className="state-icon"><Store size={24} aria-hidden="true" /></span><Badge>{roleLabels[tenant.role]}</Badge></span>
        <span className="selection-title">{tenant.tradingName}</span>
        <span className="selection-description"><LicenseBadge license={tenant.license} /></span>
        <span className="selection-card-action">{allowed ? 'Entrar' : 'Ver restricción'} {allowed ? <ArrowRight size={18} aria-hidden="true" /> : <ShieldAlert size={18} aria-hidden="true" />}</span>
        </>
        return allowed ? <Link key={tenant.tenantId} className="selection-card" aria-label={`Entrar a ${tenant.tradingName} como ${roleLabels[tenant.role]}`}
          to={`/boticas/${tenant.tenantId}/sucursales`}>{content}</Link> : <button type="button" key={tenant.tenantId}
          className="selection-card" aria-label={`Ver restricción de ${tenant.tradingName}`} onClick={() => setDetails(tenant.tenantId)}>{content}</button>
      })}
    </div>}
    {blocked && <LicenseBlockDialog tenantId={blocked.tenantId} license={blocked.license} tradingName={blocked.tradingName} onClose={() => {
      setDetails(null)
      if (single) setParams({ elegir: '1' }, { replace: true })
    }} />}
    {tenants.hasNextPage && <Button variant="secondary" pending={tenants.isFetchingNextPage} onClick={() => void tenants.fetchNextPage()}>Cargar más boticas</Button>}
  </>
}
