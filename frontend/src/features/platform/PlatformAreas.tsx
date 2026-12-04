import { useState } from 'react'
import { Link } from 'react-router'
import { ArrowRight, Building2, KeyRound, Layers3, UserRoundCheck } from 'lucide-react'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { DateText } from '../../shared/ui/DateText'
import { Notice } from '../../shared/ui/Notice'
import { DataSection } from '../../shared/ui/DataSection'
import { MetricCard } from '../../shared/ui/MetricCard'
import { HelpPopover } from '../../shared/ui/HelpPopover'
import { Panel } from '../../shared/ui/Panel'
import { EmptyState, LoadingState } from '../../shared/ui/States'
import { SmartSearch } from '../../shared/ui/TextField'
import { PlatformReadError } from './PlatformAdmissionError'
import { categoryNameKey } from './usePlatformConsole'
import type { PlatformConsoleState } from './PlatformTenantDirectory'

export function PlatformHome({ p, destination }: { p: PlatformConsoleState; destination: (area: string) => string }) {
  const directory = p.list.data
  const rows = directory?.items
  const overview = directory?.overview
  const metrics = overview ? [
    { label: 'Total de boticas', count: overview.totalTenants, icon: Building2 },
    { label: 'Boticas con Owner activo', count: overview.tenantsWithActiveOwner, icon: UserRoundCheck },
    { label: 'Propietarios pendientes', count: overview.pendingOwners, icon: UserRoundCheck },
    { label: 'Licencias vigentes', count: overview.currentLicenses, icon: KeyRound },
    { label: 'Licencias por vencer en 7 días', count: overview.expiringLicenses, icon: KeyRound },
    { label: 'Licencias vencidas', count: overview.expiredLicenses, icon: KeyRound },
  ] : directory?.totalTenants !== null && directory?.totalTenants !== undefined
    ? [{ label: 'Total de boticas', count: directory.totalTenants, icon: Building2 }] : []
  return <>
    <PlatformReadError error={p.list.error} failedAt={p.list.errorUpdatedAt} fetching={p.list.isFetching} retry={p.admitted ? () => void p.list.refetch() : undefined} />
    {p.list.isFetching && <p role="status">{rows ? 'Actualizando indicadores…' : 'Consultando indicadores…'}</p>}
    {directory && <section className="studio-stack" data-gap="surface" aria-label="Indicadores de plataforma">

      {(p.list.isStale || p.list.isError || !p.admitted) &&
        <p className="platform-note">Último resumen verificado{directory?.evaluatedAt && <> · <DateText value={directory.evaluatedAt} /></>}. Puede haber cambios pendientes de reflejarse.</p>}
      {directory?.evaluatedAt && !p.list.isStale && !p.list.isError && p.admitted &&
        <p className="platform-note">Evaluado por el servidor <DateText value={directory.evaluatedAt} />.</p>}
      {metrics.length > 0 && <dl className="metric-grid">{metrics.map(({ label, count, icon }) =>
        <MetricCard key={label} label={label} value={String(count)} icon={icon} />)}</dl>}
      {!overview && <Notice>El resumen global de licencias y propietarios requiere la conexión de lectura de plataforma.</Notice>}
      {(overview?.totalTenants ?? directory.totalTenants) === 0 && <Notice>Crea la primera botica para que su propietario pueda reclamar el acceso con Google.</Notice>}
    </section>}
    <section className="platform-shortcuts" aria-label="Accesos directos de plataforma">
      {[
        { area: 'businesses', label: 'Ver boticas', icon: Building2 },
        { area: 'owners', label: 'Revisar asignaciones', icon: UserRoundCheck },
        { area: 'licenses', label: 'Gestionar licencias', icon: KeyRound },
      ].map(({ area, label, icon: Icon }) => <Link key={area} replace to={destination(area)}><Icon size={19} aria-hidden="true" />{label}<ArrowRight size={16} aria-hidden="true" /></Link>)}
    </section>
  </>
}

export function PlatformCategories({ p, create }: { p: PlatformConsoleState; create: () => void }) {
  const [filter, setFilter] = useState('')
  const rows = p.categories.data
  const visible = rows?.filter(row => categoryNameKey(row.name).includes(categoryNameKey(filter)))
  const lastRead = p.categories.isError || !p.admitted
  return <section className="platform-categories" aria-label="Categorías globales">
    <DataSection toolbar={<div className="platform-context">
      <SmartSearch label="Buscar categoría" placeholder="Nombre de la categoría" value={filter} onChange={event => setFilter(event.target.value)} onClear={() => setFilter('')} />
      <HelpPopover label="Categorías y fuentes oficiales">Las categorías organizan las referencias compartidas. La carga y publicación DIGEMID requieren una fuente verificada y autorización específica.</HelpPopover>
      <Button disabled={p.locked || !p.categoriesRead || !rows || rows.length >= 100} onClick={create}>Nueva categoría</Button>
    </div>}>
      {lastRead && rows && <p className="platform-note">Datos de la última lectura.</p>}
      {rows && rows.length >= 100 && <Notice tone="warning">Esta consulta muestra hasta 100 categorías. Revisa el catálogo completo antes de crear otra.</Notice>}
    <PlatformReadError error={p.categories.error} failedAt={p.categories.errorUpdatedAt} fetching={p.categories.isFetching} retry={p.admitted && !p.categoryPending ? () => void p.categories.refetch() : undefined} />
    {p.categories.isFetching && (rows ? <p role="status">Actualizando categorías…</p> : <LoadingState label="Cargando categorías…" />)}
    {rows?.length === 0 && <EmptyState title="No hay categorías activas." description="Crea una referencia compartida para organizar el catálogo." />}
    {Boolean(rows?.length) && visible?.length === 0 && <EmptyState title="Sin coincidencias" description="Prueba con otro nombre dentro de las categorías consultadas." />}
    {Boolean(visible?.length) && <ul className="platform-category-grid">{visible?.map(row =>
      <li key={row.id}><Panel><div className="platform-category-card">
        <div className="platform-context"><span className="platform-category-icon"><Layers3 size={21} aria-hidden="true" /></span><Badge tone={row.isActive ? 'success' : 'neutral'}>{row.isActive ? 'Activa' : 'Inactiva'}</Badge></div>
        <h2>{row.name}</h2>
        <p>Creada <DateText value={row.createdAt} /></p>
      </div></Panel></li>)}</ul>}
    </DataSection>
  </section>
}
