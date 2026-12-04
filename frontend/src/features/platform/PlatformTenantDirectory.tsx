import { useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { Button } from '../../shared/ui/Button'
import { DataSection } from '../../shared/ui/DataSection'
import { SelectField, SmartSearch } from '../../shared/ui/TextField'
import { Badge } from '../../shared/ui/Badge'
import { DateText } from '../../shared/ui/DateText'
import { EmptyState } from '../../shared/ui/States'
import { licenseExpired, licenseLabel } from '../../shared/ui/licenseLabel'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { PlatformReadError } from './PlatformAdmissionError'
import type { usePlatformConsole } from './usePlatformConsole'
import { expiresSoon, ownerLabel, platformLicenseLabel, remainingLicenseDays } from './presentation'

export type PlatformConsoleState = ReturnType<typeof usePlatformConsole> & { serverTime?: string }

export function PlatformTenantDirectory({ p, area, select }: { p: PlatformConsoleState; area: string; select: (id: string) => void }) {
  const [input, setInput] = useState({ base: p.search ?? '', value: p.search ?? '' })
  const applied = p.search ?? ''
  const draft = (input.base === applied ? input.value : applied).trim()
  const searching = draft !== applied
  useDebouncedCommit(draft, applied, () => p.searchDirectory(draft), p.admitted && !p.busy)
  const [emailFilter, setEmailFilter] = useState('')
  const [status, setStatus] = useState('')
  const [validity, setValidity] = useState('')
  const asOf = p.list.data?.evaluatedAt
  const owners = area === 'owners'
  const licenses = area === 'licenses'
  const rows = p.list.data?.items.filter(row => {
    const admin = row.administration
    if (owners && admin?.ownerStatus !== 'pending') return false
    if (status && admin?.licenseStatus !== status) return false
    if (validity === 'soon' && (admin?.validity !== 'current' || !expiresSoon(admin.expiresAt, Date.parse(asOf ?? '')))) return false
    if (validity && validity !== 'soon' && admin?.validity !== validity) return false
    return !owners || !emailFilter.trim() || (admin?.ownerEmail ?? '').toLowerCase().includes(emailFilter.trim().toLowerCase())
  })
  return <DataSection className="platform-directory" toolbar={<div className="platform-filters">
      <SmartSearch label={p.expandedSearch ? 'Buscar en el directorio' : 'Buscar botica'}
        placeholder={p.expandedSearch ? 'Botica, Owner, Gmail o estado' : 'Nombre de la botica'} maxLength={128}
        value={input.base === applied ? input.value : applied} onChange={event => setInput({ base: applied, value: event.target.value })}
        onClear={() => setInput({ base: applied, value: '' })} />
      {((owners && !p.expandedSearch) || licenses) && <details className="platform-advanced-filters"><summary>Filtros de esta página</summary><div className="platform-filters">
      {owners && !p.expandedSearch && <SmartSearch label="Filtrar correo en esta página" placeholder="Gmail designado" value={emailFilter} onChange={event => setEmailFilter(event.target.value)} onClear={() => setEmailFilter('')} />}
      {licenses && <><SelectField label="Estado de licencia en esta página" value={status} onChange={event => setStatus(event.target.value)}><option value="">Todos</option>
        {['trial', 'active', 'grace', 'suspended', 'cancelled', 'purge_pending', 'purged'].map(value => <option key={value} value={value}>{licenseLabel(value)}</option>)}</SelectField>
      {asOf && <SelectField label="Vigencia en esta página" value={validity} onChange={event => setValidity(event.target.value)}>
        <option value="">Todas</option><option value="current">Vigentes</option><option value="soon">Vencen en 7 días</option>
        <option value="expired">Vencidas</option><option value="scheduled">Inicio pendiente</option><option value="restricted">Restringidas</option>
      </SelectField>}</>}
      </div></details>}
    </div>}
    footer={!searching && p.list.data && (p.after || p.list.data.nextAfterTenantId) && <div className="operation-actions">
      <Button variant="quiet" disabled={!p.admitted || p.busy || !p.after} onClick={() => p.page(null)}>Primera página</Button>
      <Button variant="quiet" disabled={!p.admitted || p.busy || !p.list.data.nextAfterTenantId} onClick={() => p.page(p.list.data?.nextAfterTenantId ?? null)}>Siguiente página</Button>
    </div>}>
    {(p.list.isError || !p.admitted) && p.list.data && <p className="platform-note">Datos de la última lectura.</p>}
    {(searching || p.list.isFetching) && <p role="status">{p.list.data ? 'Actualizando boticas…' : 'Consultando negocios…'}</p>}
    <PlatformReadError error={p.list.error} failedAt={p.list.errorUpdatedAt} fetching={p.list.isFetching} retry={p.admitted ? () => void p.list.refetch() : undefined} />
    {!searching && p.list.data && <>
      {!rows?.length ? <EmptyState
        title={p.search ? 'Sin coincidencias' : owners ? 'Sin propietarios pendientes en esta página' : licenses ? 'Sin licencias en esta vista' : 'Aún no hay boticas'}
        description={p.search ? 'Prueba con otro término.' : p.after || p.list.data.nextAfterTenantId || status || validity || emailFilter
          ? 'Ajusta los filtros o revisa las demás páginas.' : owners || licenses ? 'Aquí se mostrarán las asignaciones y licencias disponibles.' : 'Crea la primera botica para asignar a su propietario.'} /> :
        <DataTable label="Directorio de plataforma" density="compact" layout="directory"><thead><tr><th scope="col">Botica</th>
          {!licenses && <th scope="col">{owners ? 'Gmail designado' : 'Propietario'}</th>}
          {owners ? <th scope="col">Fecha de designación</th> : <th scope="col">Licencia</th>}<th scope="col" className="table-action">Acciones</th></tr></thead><tbody>{rows.map(row => {
            const admin = row.administration
            const days = admin && (admin.validity === 'current' || admin.validity === 'expired')
              ? remainingLicenseDays(admin.expiresAt, Date.parse(asOf ?? '')) : null
            return <tr key={row.tenantId}><th scope="row">{row.tradingName}</th>
              {!licenses && <td>{admin ? <><Badge tone={admin.ownerStatus === 'pending' ? 'warning' : 'neutral'}>{ownerLabel(admin.ownerStatus)}</Badge><br />{admin.ownerName ?? admin.ownerEmail ?? 'Sin destinatario registrado'}</> : 'Sin información administrativa'}</td>}
              {owners ? <td>{admin?.ownerAssignedAt ? <DateText value={admin.ownerAssignedAt} /> : 'Sin fecha disponible'}</td> :
                <td>{admin ? <><Badge tone={admin.validity === 'restricted' || admin.validity === 'expired' || (!admin.validity && (admin.licenseStatus === 'suspended' || licenseExpired(admin.expiresAt, p.serverTime))) ? 'warning' : 'info'}>{platformLicenseLabel(admin.licenseStatus, admin.validity, admin.expiresAt, p.serverTime)}</Badge>
                  <div><small>Vence <DateText value={admin.expiresAt} /></small></div>
                  {days !== null && <div className={days >= 1 && days <= 7 ? 'license-days-urgent' : undefined}>
                    <strong>{days}</strong> {days === 1 ? 'día restante' : 'días restantes'}
                  </div>}
                  <small>Hasta {admin.maxBranches} sucursales</small></> : 'Licencia no disponible'}</td>}
              <td className="table-action"><Button size="sm" variant="secondary" aria-label={`Gestionar ${row.tradingName}`} disabled={p.locked || p.list.isError} onClick={() => select(row.tenantId)}>Gestionar</Button></td>
            </tr>
          })}</tbody></DataTable>}
    </>}
  </DataSection>
}
