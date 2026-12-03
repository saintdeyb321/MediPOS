import { useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { Button } from '../../shared/ui/Button'
import { DataSection } from '../../shared/ui/DataSection'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Badge } from '../../shared/ui/Badge'
import { DateText } from '../../shared/ui/DateText'
import { EmptyState } from '../../shared/ui/States'
import { licenseExpired, licenseLabel } from '../../shared/ui/licenseLabel'
import { PlatformReadError } from './PlatformAdmissionError'
import type { usePlatformConsole } from './usePlatformConsole'
import { expiresSoon, ownerLabel, platformLicenseLabel } from './presentation'

export type PlatformConsoleState = ReturnType<typeof usePlatformConsole> & { serverTime?: string }

export function PlatformTenantDirectory({ p, area, select }: { p: PlatformConsoleState; area: string; select: (id: string) => void }) {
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
      <form key={area + (p.search ?? '')} className="platform-filters" onSubmit={event => {
        event.preventDefault()
        p.searchDirectory(String(new FormData(event.currentTarget).get('tradingName') ?? ''))
      }}>
        <TextField name="tradingName" label="Buscar botica" defaultValue={p.search} maxLength={128} />
        <Button type="submit" variant="secondary" disabled={!p.admitted || p.busy}>Buscar</Button>
      </form>
      {owners && <TextField label="Filtrar correo en esta página" value={emailFilter} onChange={event => setEmailFilter(event.target.value)} />}
      {licenses && <><SelectField label="Estado de licencia en esta página" value={status} onChange={event => setStatus(event.target.value)}><option value="">Todos</option>
        {['trial', 'active', 'grace', 'suspended', 'cancelled', 'purge_pending', 'purged'].map(value => <option key={value} value={value}>{licenseLabel(value)}</option>)}</SelectField>
      {asOf && <SelectField label="Vigencia en esta página" value={validity} onChange={event => setValidity(event.target.value)}>
        <option value="">Todas</option><option value="current">Vigentes</option><option value="soon">Vencen en 7 días</option>
        <option value="expired">Vencidas</option><option value="scheduled">Inicio pendiente</option><option value="restricted">Restringidas</option>
      </SelectField>}</>}
    </div>}
    footer={p.list.data && <div className="operation-actions">
      <Button variant="quiet" disabled={!p.admitted || p.busy || !p.after} onClick={() => p.page(null)}>Primera página</Button>
      <Button variant="quiet" disabled={!p.admitted || p.busy || !p.list.data.nextAfterTenantId} onClick={() => p.page(p.list.data?.nextAfterTenantId ?? null)}>Siguiente página</Button>
    </div>}>
    {(p.list.isError || !p.admitted) && p.list.data && <p className="platform-note">Datos de la última lectura.</p>}
    {p.list.isFetching && <p role="status">{p.list.data ? 'Actualizando boticas…' : 'Consultando negocios…'}</p>}
    <PlatformReadError error={p.list.error} failedAt={p.list.errorUpdatedAt} fetching={p.list.isFetching} retry={p.admitted ? () => void p.list.refetch() : undefined} />
    {p.list.data && <>
      {!rows?.length ? <EmptyState title={owners ? 'Sin propietarios pendientes en esta página' : 'Sin boticas para esta vista'} description={owners ? 'Consulta las demás páginas para revisar otras asignaciones.' : 'Ajusta los filtros o vuelve a la primera página.'} /> :
        <DataTable label="Directorio de plataforma" density="compact"><thead><tr><th scope="col">Botica</th>
          {!licenses && <th scope="col">{owners ? 'Gmail designado' : 'Propietario'}</th>}
          {owners ? <th scope="col">Fecha de designación</th> : <th scope="col">Licencia</th>}<th scope="col" className="table-action">Acciones</th></tr></thead><tbody>{rows.map(row => {
            const admin = row.administration
            return <tr key={row.tenantId}><th scope="row">{row.tradingName}</th>
              {!licenses && <td>{admin ? <><Badge tone={admin.ownerStatus === 'pending' ? 'warning' : 'neutral'}>{ownerLabel(admin.ownerStatus)}</Badge><br />{admin.ownerName ?? admin.ownerEmail ?? 'Sin destinatario registrado'}</> : 'Sin información administrativa'}</td>}
              {owners ? <td>{admin?.ownerAssignedAt ? <DateText value={admin.ownerAssignedAt} /> : 'Sin fecha disponible'}</td> :
                <td>{admin ? <><Badge tone={admin.validity === 'restricted' || admin.validity === 'expired' || (!admin.validity && (admin.licenseStatus === 'suspended' || licenseExpired(admin.expiresAt, p.serverTime))) ? 'warning' : 'info'}>{platformLicenseLabel(admin.licenseStatus, admin.validity, admin.expiresAt, p.serverTime)}</Badge>
                  <div>{licenses && admin.startsAt && <>Inicio <DateText value={admin.startsAt} /> · </>}Vence <DateText value={admin.expiresAt} /></div>
                  <small>Hasta {admin.maxBranches} sucursales</small></> : 'Licencia no disponible'}</td>}
              <td className="table-action"><Button size="sm" variant="secondary" disabled={p.locked || p.list.isError} onClick={() => select(row.tenantId)}>Gestionar {row.tradingName}</Button></td>
            </tr>
          })}</tbody></DataTable>}
    </>}
  </DataSection>
}
