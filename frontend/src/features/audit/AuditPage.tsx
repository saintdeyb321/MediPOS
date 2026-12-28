import { DateTimePicker } from '../../shared/ui/TemporalFields'
import { useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, sessionAudience, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { dateOnly, tenantKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { TextField } from '../../shared/ui/TextField'
import { ShieldCheck } from 'lucide-react'
import { DataSection } from '../../shared/ui/DataSection'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { Panel } from '../../shared/ui/Panel'
import { EmptyState } from '../../shared/ui/States'
import { Drawer } from '../../shared/ui/Modal'
import { DateText } from '../../shared/ui/DateText'
import { ReadOnlyFields } from '../../shared/ui/FormLayout'
import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { auditApi, validPeriod } from './api'
import type { AuditFilters } from './api'
import '../../shared/styles/operations.css'

export function AuditPage({ embedded = false }: { embedded?: boolean }) {
  const w = useTenantWorkspace()
  if (w.access.role !== 'owner') return <Panel role="alert"><h1>Esta sección requiere otro acceso</h1><p>Auditoría requiere Owner.</p></Panel>
  return <AuditWorkspace embedded={embedded} key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}`} />
}
const limaClock = new Intl.DateTimeFormat('sv-SE', {
  timeZone: 'America/Lima', year: 'numeric', month: '2-digit', day: '2-digit',
  hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
})
function limaMinute(value: number) {
  return Number.isFinite(value) ? limaClock.format(value).replace(' ', 'T') : ''
}
function fromLima(input: string) {
  if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(input)) return ''
  try { dateOnly(input.slice(0, 10)) } catch { return '' }
  // Audit records use modern Lima time (UTC-05:00). Reject unrepresentable local times.
  const instant = Date.parse(input + ':00-05:00')
  return limaMinute(instant) === input ? new Date(instant).toISOString().replace('.000Z', 'Z') : ''
}

function AuditWorkspace({ embedded }: { embedded: boolean }) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [draft, setDraft] = useState(() => {
    const end = Math.ceil(Date.parse(w.access.evaluatedAtUtc) / 60_000) * 60_000
    return { from: limaMinute(end - 86400000), to: limaMinute(end), entityId: '' }
  })
  const filters: AuditFilters = { fromUtc: fromLima(draft.from), toUtc: fromLima(draft.to), entityId: draft.entityId.trim(), offset: 0 }
  const [applied, setApplied] = useState(filters)
  const [selectedId, setSelected] = useState<string | null>(null)
  const query = useQuery({
    queryKey: tenantKey(w, 'audit', ...sessionAudience(w.session)!, w.access.membershipId, applied),
    queryFn: ({ signal }) => {
      if (!http) throw new ApiError(0, 'client.https_required')
      return auditApi(http).list(w, applied, signal)
    },
    enabled: Boolean(http) && validPeriod(applied), retry: false, refetchOnWindowFocus: true,
  })
  const rows = query.isSuccess && !query.isFetching ? query.data : null
  const selected = rows?.find(row => row.auditId === selectedId)
  function consult() {
    if (!validPeriod(filters)) return
    setSelected(null)
    setApplied(filters)
    if (applied.fromUtc === filters.fromUtc && applied.toUtc === filters.toUtc &&
      applied.entityId === filters.entityId && applied.offset === 0) void query.refetch()
  }
  return <div className="operations">
    {!embedded && <PageHeader title="Auditoría" eyebrow="" icon={ShieldCheck} />}
    <DataSection className="audit-directory" toolbar={
      <form className="data-filter-form" onSubmit={event => { event.preventDefault(); consult() }}>
        <div className="audit-filter-fields">
          <DateTimePicker label="Desde (Lima)" required value={draft.from} onChange={event => setDraft({ ...draft, from: event.target.value })} />
          <DateTimePicker label="Hasta (Lima, exclusivo)" required value={draft.to} onChange={event => setDraft({ ...draft, to: event.target.value })} />
          <Button type="submit" disabled={!http || !validPeriod(filters) || query.isFetching}>Consultar historial</Button>
        </div>
        <details className="advanced-fields"><summary>Filtrar una entidad con su identificador</summary><TextField label="Identificador de entidad (opcional)" value={draft.entityId} onChange={event => setDraft({ ...draft, entityId: event.target.value })} /></details>
        {!validPeriod(filters) && <p>Indica un intervalo en Lima mayor que cero y de hasta 31 días.</p>}
      </form>
    } footer={<PageControls offset={applied.offset} count={query.isError ? undefined : rows?.length} busy={query.isFetching} change={offset => { setSelected(null); setApplied({ ...applied, offset }) }} />}>
      {query.isFetching && <p role="status">Consultando auditoría…</p>}
      {query.isError && <ApiErrorState error={query.error} retry={() => void query.refetch()} />}
      {rows && <>
        <p className="data-caption">Todo el negocio · <DateText value={applied.fromUtc} /> a <DateText value={applied.toUtc} /> (fin excluido, hora de Lima)</p>
        {rows.length === 0 ? <EmptyState title="No hay registros en esta página." description="Ajusta el intervalo o consulta otra página." /> :
          <DataTable label="Tabla de eventos de auditoría"><thead><tr>{['Fecha · Lima', 'Acción', 'Tipo', 'Detalle'].map(name => <th scope="col" key={name}>{name}</th>)}</tr></thead>
              <tbody>{rows.map(row => <tr key={row.auditId}><td><DateText value={row.occurredAt} /></td><td>{row.action}</td><td>{row.entityType}</td><td><Button variant="quiet" onClick={() => setSelected(row.auditId)}>Ver evento</Button></td></tr>)}</tbody>
            </DataTable>}
      </>}
    </DataSection>
    <Drawer open={selectedId !== null} title="Detalle del evento de auditoría" onClose={() => setSelected(null)}>
      {selectedId && !selected && (query.isFetching ? <p role="status">Verificando evento…</p> : <p>El evento no está disponible en esta consulta.</p>)}
      {selected && <div className="operation-body">
        <h3>{selected.action}</h3>
        <ReadOnlyFields columns={2} entries={[[ 'Entidad', selected.entityType ], [ 'Fecha', <DateText value={selected.occurredAt} /> ],
          [ 'Estado anterior', selected.hasBefore ? 'Registrado' : 'No registrado' ], [ 'Estado posterior', selected.hasAfter ? 'Registrado' : 'No registrado' ]]} />
        <InfoAccordion heading="Identificadores para soporte" description="Referencias del evento de auditoría.">
          <ReadOnlyFields columns={2} entries={[
            ['Actor', selected.actorId], ['Entidad', selected.entityId], ['Correlación', selected.correlationId], ['Evento', selected.auditId],
          ]} />
        </InfoAccordion>
      </div>}
    </Drawer>
  </div>
}
