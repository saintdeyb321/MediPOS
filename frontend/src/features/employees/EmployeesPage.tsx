import { useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { UsersRound, UserRound, LayoutGrid, List } from 'lucide-react'
import { ApiErrorState, isUuid, roleLabels, useBranchDirectory, useRuntime, useTenantWorkspace } from '../access'
import { ApiError } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { Panel } from '../../shared/ui/Panel'
import { Drawer, Modal } from '../../shared/ui/Modal'
import { FormFooter } from '../../shared/ui/FormLayout'
import { DataSection } from '../../shared/ui/DataSection'
import { PageToolbar } from '../../shared/ui/PageToolbar'
import { SelectField, SmartSearch } from '../../shared/ui/TextField'
import { Badge } from '../../shared/ui/Badge'
import { ActionMenu } from '../../shared/ui/ActionMenu'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { employeesApi, personnelKey, sameId } from './api'
import type { Employee } from './api'
import { windowLabel } from './schedule'
import { useEmployeeWrite } from './useEmployeeWrite'
import { EmployeeArchive, EmployeeBranchesForm, EmployeeDeactivation, EmployeeProfileForm, EmployeeScheduleForm } from './EmployeeForms'
import { GmailDesignationsPanel } from './GmailDesignationsPanel'
import type { DesignationAction } from './GmailDesignationsPanel'
import '../../shared/styles/operations.css'

export function EmployeesPage() {
  const w = useTenantWorkspace()
  if (w.access.role !== 'owner') return <Notice tone="warning">Administrar empleados requiere Owner con acceso vigente.</Notice>
  return <EmployeesWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}`} />
}
function EmployeesWorkspace() {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const [params, setParams] = useSearchParams()
  const rawOffset = params.get('employeePage') ?? '0'
  const offset = /^\d{1,5}$/.test(rawOffset) && Number(rawOffset) <= 10000 && Number(rawOffset) % 20 === 0 ? Number(rawOffset) : 0
  const selected = params.get('employee') ?? ''; const write = useEmployeeWrite(offset)
  const [reviewed, setReviewed] = useState(false)
  const [invitation, setInvitation] = useState<DesignationAction | null>(null)
  const selectionKey = offset + '/' + selected
  const [detailSurface, setDetailSurface] = useState({ selectionKey, open: Boolean(selected) && !write.pending })
  const [tab, setTab] = useState<'profile' | 'branches' | 'schedule' | 'status'>('profile')
  if (detailSurface.selectionKey !== selectionKey) {
    setDetailSurface({ selectionKey, open: Boolean(selected) && !write.pending })
    setTab('profile')
    setReviewed(false)
  }
  function setDrawerOpen(open: boolean) { setDetailSurface({ selectionKey, open }) }
  const drawerOpen = detailSurface.open && detailSurface.selectionKey === selectionKey
  const [task, setTask] = useState<'status' | 'reactivate' | 'archive' | null>(null)
  const [taskOpen, setTaskOpen] = useState(false)
  const [editSnapshot, setEditSnapshot] = useState<Employee | null>(null)
  const search = params.get('employeeQ')?.slice(0, 120) ?? ''
  const [filter, setFilter] = useState({ observed: search, draft: search })
  if (filter.observed !== search) setFilter({ observed: search, draft: search })
  const setDraft = (draft: string) => setFilter({ observed: search, draft })
  useDebouncedCommit(filter.draft.trim(), search, () => setParams(current => {
    const next = new URLSearchParams(current)
    if (filter.draft.trim()) next.set('employeeQ', filter.draft.trim())
    else next.delete('employeeQ')
    next.delete('employeePage'); next.delete('employee')
    return next
  }, { replace: true }), !write.locked)
  const [viewMode, setViewMode] = useState<'cards' | 'list'>('list')
  const key = personnelKey(w.tenantId, w.session.userId, w.access.membershipId)
  const employees = useQuery({ queryKey: [...key, search, offset], queryFn: ({ signal }) => { if (!http) throw new ApiError(0, 'client.https_required'); return employeesApi(http).personnel(w, offset, search, signal) }, enabled: Boolean(http), retry: false, staleTime: 15_000, refetchInterval: w.session.preauthorizedEmployeeInvitations ? 30_000 : false })
  const branches = useBranchDirectory(http ? w.tenantId : '', w.session)
  const complete = branches.isSuccess && !branches.isError && branches.data.length < 100
  const listed = !employees.isError ? employees.data?.employees.find(row => sameId(row.membershipId, selected)) : undefined
  const detail = useQuery({ queryKey: [...key, 'detail', selected], queryFn: ({ signal }) => employeesApi(http!).list(w, 0, 1, signal, selected),
    enabled: Boolean(http && drawerOpen && employees.isSuccess && !listed && isUuid(selected) && !write.pending), retry: false })
  const employee = listed ?? (detail.isSuccess ? detail.data.find(row => !row.archivedAt) : undefined)
  function select(id: string) {
    setReviewed(false)
    setTab('profile')
    setDetailSurface({ selectionKey: offset + '/' + id, open: true })
    setParams(current => { const next = new URLSearchParams(current); next.set('employee', id); return next }, { replace: Boolean(write.pending) })
  }
  function closeDrawer() {
    setDrawerOpen(false)
    if (!write.pending) setParams(current => {
      const next = new URLSearchParams(current)
      next.delete('employee')
      return next
    }, { replace: true })
  }
  function page(value: number) { setReviewed(false); setParams(current => { const next = new URLSearchParams(current); next.set('employeePage', String(value)); if (!write.pending) next.delete('employee'); return next }, { replace: true }) }
  function edit(value: NonNullable<typeof task>) { setDrawerOpen(false); setEditSnapshot(employee ?? null); setTask(value); setTaskOpen(true) }
  function closeTask() {
    setTaskOpen(false); setTask(null); setEditSnapshot(null)
    if (task !== 'archive') setDrawerOpen(true)
  }
  const taskEmployee = editSnapshot ?? employee
  const deactivationVerified = task === 'status' && editSnapshot?.isActive && write.observed?.isActive === false && sameId(write.observed.membershipId, editSnapshot.membershipId) && !write.pending && !write.busy
  const branchNames = (ids: readonly string[]) => ids.map(id => branches.data?.find(branch => sameId(branch.id, id))?.name ?? 'Sucursal no disponible').join(', ')
  const scheduleText = (count: number) => count ? `${count} ${count === 1 ? 'ventana' : 'ventanas'} · Lima` : 'Sin horario configurado'
  const allowedInvitations = w.session.preauthorizedEmployeeInvitations
  const rows = !employees.isError && employees.data ? [
    ...employees.data.designations.map(row => ({
      id: row.id, name: [row.givenNames, row.familyNames].filter(Boolean).join(' ') || row.email, email: row.email,
      role: roleLabels[row.role], state: <Badge tone={row.status === 'expired' ? 'neutral' : 'warning'}>{row.status === 'expired' ? 'Invitación vencida' : 'Pendiente de primer ingreso'}</Badge>,
      branches: branchNames(row.branches), schedule: scheduleText(row.windows.length),
      action: allowedInvitations && <ActionMenu label="Acciones" inline><Button variant="quiet" disabled={write.locked || !complete}
        onClick={() => setInvitation({ kind: 'edit', row })}>Editar invitación</Button><Button variant="quiet" disabled={write.locked}
        onClick={() => setInvitation({ kind: 'revoke', row })}>Cancelar invitación</Button></ActionMenu>,
    })),
    ...employees.data.employees.map(row => ({
      id: row.membershipId, name: row.displayName, email: row.email, role: roleLabels[row.role],
      state: <Badge tone={row.isActive ? 'success' : 'neutral'}>{row.isActive ? 'Activo' : 'Inactivo'}</Badge>,
      branches: row.role === 'owner' ? 'Todas las sucursales' : branchNames(row.branchIds) || 'Sin asignaciones',
      schedule: row.role === 'owner' ? 'Acceso administrativo' : scheduleText(row.schedule.length),
      action: <Button variant="quiet" disabled={write.busy || Boolean(write.pending && !sameId(row.membershipId, write.targetId))}
        aria-label={`Ver ${row.displayName}`} onClick={() => select(row.membershipId)}>Ver ficha</Button>,
    })),
  ] : []
  return <div className="operations"><PageHeader icon={UsersRound} eyebrow="" title="Personal" action={allowedInvitations && <Button disabled={!http || write.locked} onClick={() => setInvitation({ kind: 'add' })}>Añadir empleado</Button>} />
    {!http && <Notice tone="warning">Esta pantalla requiere conexión HTTPS real.</Notice>}
    {write.error != null && <ApiErrorState error={write.error} title="No pudimos completar el cambio de acceso" />}
    {write.notice && <p role="status">{write.notice}</p>}
    {write.pending && <Panel><div className="operation-body"><h2>Cambio pendiente de conciliación</h2><p>Consulta el cambio original antes de intentar otro. Que los datos coincidan no basta para confirmar que terminó.</p>
      <Button variant="secondary" disabled={write.busy} onClick={() => { setReviewed(false); void write.consult() }}>Consultar empleado de la operación</Button>
      {task && !taskOpen && <Button data-recovery-focus variant="secondary" disabled={write.busy} onClick={() => setTaskOpen(true)}>Revisar solicitud pendiente sin reenviar</Button>}
      {write.observed && <><p>Estado consultado: {write.observed.displayName} · {roleLabels[write.observed.role]} · {write.observed.isActive ? 'Activo' : 'Inactivo'}. Revisa sucursales y ventanas completas en el detalle.</p>
        {write.pending !== 'deactivate' && write.pending !== 'archive' && sameId(write.observed.membershipId, write.targetId) && <><label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué el empleado y el conjunto original solicitado, y concilié la finalización; no queda otra escritura en curso.</label>
          <Button variant="secondary" disabled={!reviewed || write.busy} onClick={() => { write.acknowledge(); setReviewed(false) }}>Continuar tras conciliación verificada</Button></>}
      </>}
      {write.pending === 'deactivate' && <p>Mientras la membresía siga activa no se repite la desactivación. Solo observarla inactiva permite verificar ese resultado terminal.</p>}
    </div></Panel>}
    {branches.isError && <ApiErrorState error={branches.error} retry={() => void branches.refetch()} title="No pudimos consultar las sucursales" />}
    {allowedInvitations && <GmailDesignationsPanel action={invitation} onClose={() => setInvitation(null)} branches={complete ? branches.data : []} />}
    <DataSection className="team-directory"
      toolbar={<PageToolbar actions={<div className="segmented-control" role="group" aria-label="Vista de personal"><Button variant="quiet" aria-pressed={viewMode === 'cards'} onClick={() => setViewMode('cards')}><LayoutGrid size={18} aria-hidden="true" />Tarjetas</Button><Button variant="quiet" aria-pressed={viewMode === 'list'} onClick={() => setViewMode('list')}><List size={18} aria-hidden="true" />Lista</Button></div>}>
        <SmartSearch label="Buscar personal" placeholder="Nombre, apellido o Gmail" maxLength={120} disabled={write.locked}
          onClear={() => setDraft('')} value={filter.draft} onChange={event => setDraft(event.target.value)} />
      </PageToolbar>}
      footer={<PageControls offset={offset} count={employees.data?.hasMore ? 20 : undefined} busy={employees.isFetching || write.locked} change={page} />}>
      {employees.isPending && http && <p role="status">Consultando personal…</p>}
      {employees.isError && <ApiErrorState error={employees.error} title="No pudimos consultar personal" retry={() => void employees.refetch()} />}
      {detail.isError && drawerOpen && <ApiErrorState error={detail.error} title="No pudimos consultar al integrante" />}
      {employees.isSuccess && !rows.length && <p role="status">{search ? 'No hay coincidencias.' : 'No hay integrantes en esta página.'}</p>}
      {rows.length > 0 && viewMode === 'cards' && <div className="team-grid">{rows.map(row => <article className="team-card" key={row.id}>
        <div className="operation-actions"><span className="member-avatar"><UserRound size={24} aria-hidden="true" /></span>
          <div><h3>{row.name}</h3>{row.email && row.email !== row.name && <p className="data-caption">{row.email}</p>}</div></div>
        <div className="operation-actions">{row.role}{row.state}</div>
        <dl><dt>Sucursales</dt><dd>{row.branches}</dd><dt>Horario</dt><dd>{row.schedule}</dd></dl>
        {row.action}
      </article>)}</div>}
      {rows.length > 0 && viewMode === 'list' && <DataTable label="Directorio del personal"><thead><tr>
        <th scope="col">Integrante y correo</th><th scope="col">Rol</th><th scope="col">Estado</th><th scope="col">Sucursales</th><th scope="col">Horario</th><th scope="col" className="table-action">Acciones</th>
      </tr></thead><tbody>{rows.map(row => <tr key={row.id}>
        <td><strong>{row.name}</strong>{row.email && row.email !== row.name && <div className="data-caption">{row.email}</div>}</td>
        <td>{row.role}</td><td>{row.state}</td><td>{row.branches}</td><td>{row.schedule}</td><td className="table-action">{row.action}</td>
      </tr>)}</tbody></DataTable>}
    </DataSection>
    <Drawer open={drawerOpen && Boolean(employee)} title={employee ? employee.displayName : 'Detalle del integrante'} onClose={closeDrawer}
      dockedActions busy={write.busy} recovery={Boolean(write.pending)} onRecoveryClose={closeDrawer}>
    {employee && <div className="operation-body employee-editor">
      {write.error != null && <ApiErrorState error={write.error} />}
      {write.notice && <p role="status">{write.notice}</p>}
      {write.pending && <Notice tone="warning"><p>Consulta el cambio original antes de intentar otro.</p>
        <Button disabled={write.busy} onClick={() => { closeDrawer(); void write.consult() }}>Ir a conciliación</Button>
      </Notice>}
      <nav className="task-tabs" aria-label="Ficha del integrante">{([['profile', 'Perfil'], ['branches', 'Sucursales'], ['schedule', 'Horarios'], ['status', 'Estado']] as const).map(([id, label]) => <Button key={id} variant="quiet" aria-pressed={tab === id} disabled={write.locked} onClick={() => setTab(id)}>{label}</Button>)}</nav>
      <div hidden={tab !== 'profile'}>{employee.role === 'owner' ? <p>{roleLabels[employee.role]} · {employee.email}</p>
        : <EmployeeProfileForm key={JSON.stringify([employee.membershipId, employee.givenNames, employee.familyNames, employee.role])}
          employee={employee} write={write} docked={tab === 'profile'} />}</div>
      <div hidden={tab !== 'branches'}>{employee.role === 'owner' ? <p>Todas las sucursales de la botica.</p>
        : <EmployeeBranchesForm key={JSON.stringify([employee.membershipId, employee.branchIds])} employee={employee}
          branches={branches.data ?? []} complete={complete} write={write} docked={tab === 'branches'} />}</div>
      <div hidden={tab !== 'schedule'}>{employee.role === 'owner' ? <p>Acceso administrativo.</p>
        : <EmployeeScheduleForm key={JSON.stringify([employee.membershipId, employee.schedule])} employee={employee}
          write={write} docked={tab === 'schedule'} />}</div>
      {tab === 'status' && (employee.role === 'owner' ? <p>El estado de un Owner se gestiona fuera de Personal.</p> : <>
        <EmployeeStatus key={employee.membershipId + '/' + employee.isActive} employee={employee} locked={write.locked}
          review={() => edit(employee.isActive ? 'status' : 'reactivate')} />
        <Button variant="quiet" disabled={write.locked} onClick={() => edit('archive')}>Retirar del directorio</Button></>)}
    </div>}
    </Drawer>
    <Modal dockedActions open={taskOpen && task !== null && !deactivationVerified} title={task === 'reactivate' ? 'Reactivar empleado' : task === 'archive' ? 'Retirar del directorio' : 'Estado del integrante'} onClose={closeTask} onRecoveryClose={() => setTaskOpen(false)} busy={write.busy} recovery={Boolean(write.pending)}>
      <div className="operation-body">
        {write.error != null && <ApiErrorState error={write.error} />}{write.notice && <p role="status">{write.notice}</p>}
        {!taskEmployee && <Notice tone="warning">El integrante no está disponible en esta consulta. Conserva la operación original y vuelve a consultarlo antes de editar.</Notice>}
        {write.pending && <Notice tone="warning"><p>No repitas el cambio. Consulta la misma membresía y compara todas las asignaciones y ventanas.</p><Button disabled={write.busy} onClick={() => { setReviewed(false); void write.consult() }}>Consultar integrante original</Button>
          {write.observed && <><p>{write.observed.displayName} · {roleLabels[write.observed.role]} · {write.observed.isActive ? 'Activo' : 'Inactivo'}</p>
            <ul>{write.observed.branchIds.map(id => <li key={id}>{branches.data?.find(branch => sameId(branch.id, id))?.name ?? 'Sucursal no disponible en la consulta'}</li>)}</ul>
            <ul>{write.observed.schedule.map(window => <li key={windowLabel(window)}>{windowLabel(window)}</li>)}</ul>
            {write.pending !== 'deactivate' && write.pending !== 'archive' && sameId(write.observed.membershipId, write.targetId) && <><label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué el conjunto solicitado y la finalización, sin otra escritura en curso.</label><Button disabled={!reviewed || write.busy} onClick={() => { write.acknowledge(); setReviewed(false); closeTask() }}>Continuar tras conciliación verificada</Button></>}
          </>}
        </Notice>}
        {taskEmployee && <div key={JSON.stringify(taskEmployee)}>
          {sameId(taskEmployee.userId, w.session.userId) && <Notice>Modificar tu propia membresía obliga a volver a verificar el acceso.</Notice>}
          {task === 'archive' && <EmployeeArchive employee={taskEmployee} write={write} onSaved={closeTask} />}
          {task === 'status' && <EmployeeDeactivation employee={taskEmployee} write={write} onSaved={closeTask} />}
          {task === 'reactivate' && <EmployeeProfileForm employee={taskEmployee} write={write} reactivate onSaved={closeTask} />}
        </div>}
      </div>
    </Modal>
    {drawerOpen && !write.pending && detail.isSuccess && !employee && <Notice>El integrante ya no está disponible en el directorio.</Notice>}
  </div>
}

function EmployeeStatus({ employee, locked, review }: { employee: Employee; locked: boolean; review: () => void }) {
  const [active, setActive] = useState(employee.isActive)
  return <div className="task-form">
    <SelectField label="Estado del integrante" value={active ? 'active' : 'inactive'} disabled={locked}
      onChange={event => setActive(event.target.value === 'active')}>
      <option value="active">Activo</option><option value="inactive">Inactivo</option>
    </SelectField>
    <FormFooter docked><Button disabled={locked || active === employee.isActive} onClick={review}>Revisar cambio de estado</Button></FormFooter>
  </div>
}
