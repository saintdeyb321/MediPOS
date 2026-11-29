import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { UsersRound, UserRound, MapPin, Clock3, LayoutGrid, List } from 'lucide-react'
import { ApiErrorState, roleLabels, useRuntime, useWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { scopedKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { Panel } from '../../shared/ui/Panel'
import { Drawer, Modal } from '../../shared/ui/Modal'
import { DataSection } from '../../shared/ui/DataSection'
import { PageToolbar } from '../../shared/ui/PageToolbar'
import { SearchField } from '../../shared/ui/TextField'
import { Badge } from '../../shared/ui/Badge'
import { DateText } from '../../shared/ui/DateText'
import { employeesApi, sameId } from './api'
import type { Employee } from './api'
import { windowLabel } from './schedule'
import { useEmployeeWrite } from './useEmployeeWrite'
import { EmployeeBranchesForm, EmployeeDeactivation, EmployeeScheduleForm } from './EmployeeForms'
import { EmployeeInvitationsPanel } from './EmployeeInvitationsPanel'
import { GmailDesignationsPanel } from './GmailDesignationsPanel'
import '../../shared/styles/operations.css'

export function EmployeesPage() {
  const w = useWorkspace()
  if (w.access.role !== 'owner') return <Notice tone="warning">Administrar empleados requiere Owner con acceso vigente.</Notice>
  return <EmployeesWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`} />
}
function EmployeesWorkspace() {
  const w = useWorkspace(); const { http, service } = useRuntime(); const [params, setParams] = useSearchParams()
  const rawOffset = params.get('employeePage') ?? '0'
  const offset = /^\d{1,5}$/.test(rawOffset) && Number(rawOffset) <= 10000 && Number(rawOffset) % 20 === 0 ? Number(rawOffset) : 0
  const selected = params.get('employee') ?? ''; const write = useEmployeeWrite(offset)
  const [reviewed, setReviewed] = useState(false)
  const [section, setSection] = useState<'team' | 'invitations' | 'gmail'>(params.has('invitationRequest') || params.has('invitationTarget') ? 'invitations' : 'team')
  const [invitationOpen, setInvitationOpen] = useState(false); const [drawerOpen, setDrawerOpen] = useState(false)
  const [tab, setTab] = useState<'profile' | 'branches' | 'schedule' | 'status'>('profile')
  const [task, setTask] = useState<'branches' | 'schedule' | 'status' | null>(null); const [dirty, setDirty] = useState(false)
  const [taskOpen, setTaskOpen] = useState(false)
  const [editSnapshot, setEditSnapshot] = useState<Employee | null>(null)
  const [filter, setFilter] = useState('')
  const [viewMode, setViewMode] = useState<'cards' | 'list'>('list')
  const key = scopedKey(w, 'employees', w.session.userId, w.access.membershipId, offset)
  const employees = useQuery({ queryKey: key, queryFn: ({ signal }) => { if (!http) throw new ApiError(0, 'client.https_required'); return employeesApi(http).list(w, offset, 20, signal) }, enabled: Boolean(http), retry: false, staleTime: 0, refetchOnWindowFocus: false })
  const branches = useQuery({ queryKey: scopedKey(w, 'employee-branches', w.session.userId, w.access.membershipId), queryFn: ({ signal }) => service.branches(w.tenantId, signal), enabled: Boolean(http), retry: false, staleTime: 0, refetchOnWindowFocus: false })
  const complete = branches.isSuccess && !branches.isError && branches.data.length < 100
  const employee = !employees.isError ? employees.data?.find(row => sameId(row.membershipId, selected)) : undefined
  function select(id: string) { setReviewed(false); setTab('profile'); setDrawerOpen(true); setParams(current => { const next = new URLSearchParams(current); next.set('employee', id); return next }, { replace: true }) }
  function page(value: number) { setReviewed(false); setParams(current => { const next = new URLSearchParams(current); next.set('employeePage', String(value)); if (!write.pending) next.delete('employee'); return next }, { replace: true }) }
  function edit(value: 'branches' | 'schedule' | 'status') { setDrawerOpen(false); setDirty(false); setEditSnapshot(employee ?? null); setTask(value); setTaskOpen(true) }
  function closeTask() { setTaskOpen(false); setTask(null); setDirty(false); setEditSnapshot(null) }
  const taskEmployee = editSnapshot ?? employee
  const deactivationVerified = task === 'status' && editSnapshot?.isActive && write.observed?.isActive === false && sameId(write.observed.membershipId, editSnapshot.membershipId) && !write.pending && !write.busy
  const visibleEmployees = employees.data?.filter(row => row.displayName.toLocaleLowerCase('es-PE').includes(filter.toLocaleLowerCase('es-PE')))
  return <div className="operations"><PageHeader icon={UsersRound} eyebrow="" title="Personal" action={<Button disabled={!http || write.locked} onClick={() => {
    if (w.session.preauthorizedEmployeeInvitations) setSection('gmail')
    else { setSection('invitations'); setInvitationOpen(true) }
  }}>Invitar integrante</Button>} />
    {!http && <Notice tone="warning">Esta pantalla requiere conexión HTTPS real.</Notice>}
    {write.error != null && <ApiErrorState error={write.error} title="No pudimos completar el cambio de acceso" />}
    {write.notice && <p role="status">{write.notice}</p>}
    {write.pending && <Panel><div className="operation-body"><h2>Cambio pendiente de conciliación</h2><p>No repitas el POST/PUT. Consulta el empleado original en su página. Una lectura temprana, incluso coincidente, no demuestra que una asignación u horario terminó ni que hubo rollback.</p>
      <Button variant="secondary" disabled={write.busy} onClick={() => { setReviewed(false); void write.consult() }}>Consultar empleado de la operación</Button>
      {task && !taskOpen && <Button data-recovery-focus variant="secondary" disabled={write.busy} onClick={() => setTaskOpen(true)}>Revisar solicitud pendiente sin reenviar</Button>}
      {write.observed && <><p>Estado consultado: {write.observed.displayName} · {roleLabels[write.observed.role]} · {write.observed.isActive ? 'Activo' : 'Inactivo'}. Revisa sucursales y ventanas completas en el detalle.</p>
        {write.pending !== 'deactivate' && employee && sameId(write.observed.membershipId, employee.membershipId) && <><label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué el empleado y el conjunto original solicitado, y concilié la finalización; no queda otra escritura en curso.</label>
          <Button variant="secondary" disabled={!reviewed || write.busy} onClick={() => { write.acknowledge(); setReviewed(false) }}>Continuar tras conciliación verificada</Button></>}
      </>}
      {write.pending === 'deactivate' && <p>Mientras la membresía siga activa no se repite la desactivación. Solo observarla inactiva permite verificar ese resultado terminal.</p>}
    </div></Panel>}
    {branches.isError && <ApiErrorState error={branches.error} retry={() => void branches.refetch()} title="No pudimos consultar las sucursales" />}
    <DataSection className="team-directory" tabs={<nav className="task-tabs" aria-label="Secciones de personal">
      <Button variant="quiet" aria-pressed={section === 'team'} onClick={() => setSection('team')}>Integrantes</Button>
      {w.session.preauthorizedEmployeeInvitations && <Button variant="quiet" aria-pressed={section === 'gmail'} onClick={() => setSection('gmail')}>Acceso por Gmail</Button>}
      <Button variant="quiet" aria-pressed={section === 'invitations'} onClick={() => setSection('invitations')}>Invitaciones</Button>
    </nav>}
    toolbar={section === 'team' && <PageToolbar actions={<div className="segmented-control" role="group" aria-label="Vista de personal"><Button variant="quiet" aria-pressed={viewMode === 'cards'} onClick={() => setViewMode('cards')}><LayoutGrid size={18} aria-hidden="true" />Tarjetas</Button><Button variant="quiet" aria-pressed={viewMode === 'list'} onClick={() => setViewMode('list')}><List size={18} aria-hidden="true" />Lista</Button></div>}><SearchField label="Filtrar nombres de esta página" value={filter} onChange={event => setFilter(event.target.value)} /></PageToolbar>}
    footer={section === 'team' && <PageControls offset={offset} count={employees.isError ? undefined : employees.data?.length} busy={employees.isFetching || write.busy || Boolean(write.pending)} change={page} />}>
      <EmployeeInvitationsPanel active={section === 'invitations'} createOpen={invitationOpen} onCreateClose={() => setInvitationOpen(false)} onCreateOpen={() => { setSection('invitations'); setInvitationOpen(true) }} />
      {w.session.preauthorizedEmployeeInvitations && section === 'gmail' && <GmailDesignationsPanel branches={complete ? branches.data : []} />}
      <div hidden={section !== 'team'}>
      {employees.isFetching && <p role="status">Consultando empleados…</p>}
      {employees.isError && <ApiErrorState error={employees.error} title="No pudimos consultar empleados" retry={() => void employees.refetch()} />}
      {visibleEmployees && !employees.isError && viewMode === 'cards' && <><div className="team-grid">{visibleEmployees.map(row => <article className="team-card" key={row.membershipId}>
        <div className="operation-actions"><span className="member-avatar"><UserRound size={24} aria-hidden="true" /></span><div><h3>{row.displayName}</h3><p className="data-caption">{roleLabels[row.role]}{sameId(row.membershipId, w.access.membershipId) ? ' · Tu membresía' : ''}</p></div><Badge tone={row.isActive ? 'success' : 'neutral'}>{row.isActive ? 'Activo' : 'Inactivo'}</Badge></div>
        <div className="member-assignment"><MapPin size={18} aria-hidden="true" /><div><strong>Sucursales asignadas</strong>{row.branchIds.length ? <div className="member-badges">{row.branchIds.map(id => <Badge key={id} tone="info">{branches.data?.find(branch => sameId(branch.id, id))?.name ?? 'No disponible en consulta'}</Badge>)}</div> : <p>Sin asignaciones registradas</p>}</div></div>
        <div className="member-assignment"><Clock3 size={18} aria-hidden="true" /><div><strong>Horario · Lima</strong><p>{row.schedule.length ? `${row.schedule.length} ventanas configuradas · consulta el detalle` : row.role === 'owner' ? 'Excepción de horario de Owner' : 'Sin horario: no habilita operaciones'}</p></div></div>
        <Button variant="secondary" disabled={write.busy || Boolean(write.pending && !sameId(row.membershipId, write.targetId))} onClick={() => select(row.membershipId)}>Ver integrante y accesos</Button>
      </article>)}</div>{!visibleEmployees.length && <p className="loading-strip">No hay integrantes para el filtro de esta página.</p>}</>}
      {employees.data && !employees.isError && viewMode === 'list' && <div className="operation-table" role="region" aria-label="Directorio del personal" tabIndex={0}><table><thead><tr><th>Integrante</th><th>Rol / estado</th><th>Sucursales asignadas</th><th>Horarios</th><th>Acción</th></tr></thead><tbody>{visibleEmployees?.map(row => <tr key={row.membershipId}>
        <td>{row.displayName}{sameId(row.membershipId, w.access.membershipId) && <strong> · Tú</strong>}</td><td>{roleLabels[row.role]}<br /><Badge tone={row.isActive ? 'success' : 'neutral'}>{row.isActive ? 'Activo' : 'Inactivo'}</Badge></td>
        <td>{row.branchIds.length ? <ul>{row.branchIds.map(id => <li key={id}>{branches.data?.find(branch => sameId(branch.id, id))?.name ?? 'Sucursal no disponible en la consulta'}</li>)}</ul> : 'Sin asignaciones registradas'}</td>
        <td>{row.schedule.length ? `${row.schedule.length} ventanas · ver detalle` : 'Sin horario configurado'}</td>
        <td><Button variant="quiet" disabled={write.busy || Boolean(write.pending && !sameId(row.membershipId, write.targetId))} aria-label={`Ver ${row.displayName}`} onClick={() => select(row.membershipId)}>Ver</Button></td>
      </tr>)}</tbody></table>{!employees.data.length && <p>No hay empleados en esta página.</p>}</div>}
      </div>
    </DataSection>
    <Drawer open={drawerOpen && Boolean(employee)} title={employee ? employee.displayName : 'Detalle del integrante'} onClose={() => setDrawerOpen(false)}>
    {employee && <div className="operation-body"><p>{roleLabels[employee.role]} · {employee.isActive ? 'Activo' : 'Inactivo'}</p>
      <nav className="task-tabs" aria-label="Ficha del integrante">{([['profile', 'Perfil'], ['branches', 'Sucursales'], ['schedule', 'Horarios'], ['status', 'Estado']] as const).map(([id, label]) => <Button key={id} variant="quiet" aria-pressed={tab === id} onClick={() => setTab(id)}>{label}</Button>)}</nav>
      {sameId(employee.userId, w.session.userId) && <Notice>Estás modificando tu propia membresía. Se cancelará el contexto almacenado y se volverá a verificar el acceso antes de continuar operando.</Notice>}
      {tab === 'profile' && <><h3>Cuenta registrada con Google</h3><p>Integrante desde <DateText value={employee.createdAt} />.</p><p>El rol y las asignaciones se verifican en cada operación. No conceden autoridad de plataforma.</p></>}
      {tab === 'branches' && <><ul>{employee.branchIds.map(id => <li key={id}>{branches.data?.find(branch => sameId(branch.id, id))?.name ?? 'Sucursal no disponible en la consulta'}</li>)}</ul><Button disabled={write.locked || !employee.isActive} onClick={() => edit('branches')}>Editar sucursales</Button></>}
      {tab === 'schedule' && <><h3>Horario en Lima</h3>{employee.schedule.length ? <ul>{employee.schedule.map(window => <li key={windowLabel(window)}>{windowLabel(window)}</li>)}</ul> : <p>Sin horario configurado. Un horario vacío no habilita operaciones a trabajadores.</p>}<Button disabled={write.locked || !employee.isActive} onClick={() => edit('schedule')}>Editar horario</Button></>}
      {tab === 'status' && <><p>La desactivación conserva el historial y afecta las nuevas operaciones autorizadas.</p><Button variant="secondary" disabled={write.locked} onClick={() => edit('status')}>Revisar estado y desactivación</Button></>}
    </div>}
    </Drawer>
    <Modal open={taskOpen && task !== null && !deactivationVerified} title={task === 'branches' ? 'Asignar sucursales' : task === 'schedule' ? 'Configurar horario' : 'Estado del integrante'} onClose={closeTask} onRecoveryClose={() => setTaskOpen(false)} dirty={dirty} busy={write.busy} recovery={Boolean(write.pending)} wide={task === 'schedule'}>
      <div className="operation-body">
        {write.error != null && <ApiErrorState error={write.error} />}{write.notice && <p role="status">{write.notice}</p>}
        {!employee && <Notice tone="warning">El integrante no está disponible en esta consulta. Conserva la operación original y vuelve a consultarlo antes de editar.</Notice>}
        {write.pending && <Notice tone="warning"><p>No repitas el cambio. Consulta la misma membresía y compara todas las asignaciones y ventanas.</p><Button disabled={write.busy} onClick={() => { setReviewed(false); void write.consult() }}>Consultar integrante original</Button>
          {write.observed && <><p>{write.observed.displayName} · {roleLabels[write.observed.role]} · {write.observed.isActive ? 'Activo' : 'Inactivo'}</p>
            <ul>{write.observed.branchIds.map(id => <li key={id}>{branches.data?.find(branch => sameId(branch.id, id))?.name ?? 'Sucursal no disponible en la consulta'}</li>)}</ul>
            <ul>{write.observed.schedule.map(window => <li key={windowLabel(window)}>{windowLabel(window)}</li>)}</ul>
            {write.pending !== 'deactivate' && employee && sameId(write.observed.membershipId, employee.membershipId) && <><label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué el conjunto solicitado y la finalización, sin otra escritura en curso.</label><Button disabled={!reviewed || write.busy} onClick={() => { write.acknowledge(); setReviewed(false); closeTask() }}>Continuar tras conciliación verificada</Button></>}
          </>}
        </Notice>}
        {taskEmployee && <div key={JSON.stringify(taskEmployee)}>
          {sameId(taskEmployee.userId, w.session.userId) && <Notice>Modificar tu propia membresía obliga a volver a verificar el acceso.</Notice>}
          {task === 'branches' && <EmployeeBranchesForm employee={taskEmployee} branches={branches.data ?? []} complete={complete} write={write} onDirty={setDirty} onSaved={closeTask} />}
          {task === 'schedule' && <EmployeeScheduleForm employee={taskEmployee} write={write} onDirty={setDirty} onSaved={closeTask} />}
          {task === 'status' && <EmployeeDeactivation employee={taskEmployee} write={write} onSaved={closeTask} />}
        </div>}
      </div>
    </Modal>
    {selected && employees.isSuccess && !employee && <p>No se encontró el empleado seleccionado en esta página. Consulta la página original; su ausencia no demuestra una desactivación ni permite repetir una operación.</p>}
  </div>
}
