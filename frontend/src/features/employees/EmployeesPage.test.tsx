import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import { useNavigate } from 'react-router'
import { expect, it } from 'vitest'
import { EmployeesPage } from './EmployeesPage'
import { employeeServer, id, json, mountEmployees, owner, worker, workspace } from './employees.test.support'

async function employeeDetails(name = worker.displayName) {
  const open = await waitFor(() => {
    const button = screen.getByRole('button', { name: 'Ver ' + name })
    expect(button).toBeEnabled()
    return button
  })
  fireEvent.click(open)
  return within(await screen.findByRole('dialog', { name }))
}
async function manage(name = worker.displayName, task: 'branches' | 'schedule' | 'status' = 'branches') {
  const details = await employeeDetails(name)
  const tab = { branches: 'Sucursales y horarios', schedule: 'Sucursales y horarios', status: 'Estado' }[task]
  fireEvent.click(details.getByRole('button', { name: tab }))
  if (task === 'status') {
    const button = details.getByRole('button', { name: 'Revisar cambio de estado' })
    expect(button).toBeDisabled()
    fireEvent.change(details.getByRole('combobox', { name: 'Estado del integrante' }), { target: { value: 'inactive' } })
    fireEvent.click(button)
  }
  return details
}
async function saveBranches() {
  const form = within(screen.getByRole('dialog', { name: worker.displayName }))
  fireEvent.click(form.getByRole('button', { name: 'Agregar sucursal' }))
  const second = form.getByRole('combobox', { name: 'Sucursal 2' })
  expect(within(second).queryByRole('option', { name: 'Sede unitaria' })).not.toBeInTheDocument()
  fireEvent.change(second, { target: { value: id(6) } })
  fireEvent.click(form.getAllByRole('checkbox', { name: 'Martes' })[1]!)
  const save = form.getByRole('button', { name: 'Guardar cambios' }); fireEvent.click(save); return save
}
async function expectSavedAccess(title: string) {
  await waitFor(() => {
    expect(screen.queryByRole('dialog', { name: title })).not.toBeInTheDocument()
    expect(screen.getByTestId('location')).not.toHaveTextContent('employeePending')
  })
  expect(screen.queryByText(/Cambio guardado y empleado consultado nuevamente/)).not.toBeInTheDocument()
}

it('lists names, roles, state, assigned branches, schedules and registration from the server without creating users', async () => {
  const fake = employeeServer(); mountEmployees(fake, <EmployeesPage />)
  const row = within(await screen.findByRole('row', { name: /Trabajador unitario/ }))
  expect(row.getByText('Químico farmacéutico')).toBeInTheDocument(); expect(row.getByText('Activo')).toBeInTheDocument()
  await row.findByText('Sede unitaria')
  const details = await employeeDetails(); expect(details.getByRole('textbox', { name: 'Correo registrado' })).toHaveAttribute('readonly')
  expect(details.getByRole('button', { name: 'Guardar perfil' })).toBeDisabled()
  fireEvent.click(details.getByRole('button', { name: 'Sucursales y horarios' })); expect(details.getByLabelText('Hora de inicio')).toHaveValue('09:00')
  fireEvent.click(details.getByRole('button', { name: /Cerrar/ }))
  expect(screen.queryByRole('button', { name: 'Invitaciones' })).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Invitar integrante' })).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: 'Crear enlace temporal' })).not.toBeInTheDocument()
  expect(screen.queryByRole('textbox', { name: /correo|UUID|UserId/i })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('paginates on the server and distinguishes empty pages from failed queries', async () => {
  const fake = employeeServer(); fake.state.employees = Array.from({ length: 21 }, (_, index) => ({ ...worker, membershipId: id(100 + index), userId: id(200 + index), displayName: 'Empleado ' + index }))
  const view = mountEmployees(fake, <EmployeesPage />)
  await screen.findByRole('button', { name: 'Ver Empleado 0' })
  const next = screen.getAllByRole('button', { name: 'Página siguiente' }).find(button => !button.hasAttribute('disabled'))!
  expect(next).toBeEnabled(); fireEvent.click(next)
  await screen.findByRole('button', { name: 'Ver Empleado 20' }); expect(screen.queryByRole('button', { name: 'Ver Empleado 0' })).not.toBeInTheDocument()
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).endsWith('/personnel?offset=20&limit=20'))).toBe(true)
  view.unmount(); fake.state.employees = []; const empty = mountEmployees(fake, <EmployeesPage />)
  await screen.findByText(/No hay integrantes en esta página/); empty.unmount(); fake.state.failList = true; mountEmployees(fake, <EmployeesPage />)
  await screen.findByText('No pudimos consultar personal'); expect(screen.queryByText(/No hay integrantes en esta página/)).not.toBeInTheDocument()
})
it.each(['pharmacist', 'cashier'] as const)('denies %s before querying or exposing employee administration', role => {
  const fake = employeeServer(); mountEmployees(fake, <EmployeesPage />, '', { ...workspace, access: { ...workspace.access, role } })
  expect(screen.getByText(/Administrar empleados requiere Owner/)).toBeInTheDocument(); expect(fake.fetcher).not.toHaveBeenCalled()
})
it('replaces the complete branch set using 204, checks review and rereads after one write', async () => {
  const fake = employeeServer(); mountEmployees(fake, <EmployeesPage />); await manage()
  const form = within(screen.getByRole('dialog', { name: worker.displayName }))
  expect(form.getByRole('combobox', { name: 'Sucursal 1' })).toHaveValue(id(5)); expect(form.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled()
  const button = await saveBranches(); fireEvent.click(button)
  await expectSavedAccess('Asignar sucursales')
  expect(fake.writes()).toHaveLength(1)
  expect(String(fake.writes()[0]?.[0])).toMatch(/\/branch-schedules$/)
  expect(JSON.parse(String(fake.writes()[0]?.[1]?.body))).toMatchObject({
    branchIds: [id(5), id(6)], windows: [{ branchId: id(5) }, { branchId: id(6) }],
  })
  expect(fake.fetcher.mock.calls.filter(([path, init]) => init?.method === 'GET' && String(path).includes('/employees?')).length).toBeGreaterThanOrEqual(1)
  const saved = within(await screen.findByRole('form', { name: 'Configurar sucursales y horarios' }))
  await waitFor(() => expect(saved.getByRole('combobox', { name: 'Sucursal 2' })).toHaveValue(id(6)))
})
it('never erases an unconsultable assignment or invents branch names when lookup fails', async () => {
  const fake = employeeServer(); fake.state.employees[1]!.branchIds = [id(99)]
  const view = mountEmployees(fake, <EmployeesPage />); await manage()
  const form = within(screen.getByRole('dialog', { name: worker.displayName }))
  await waitFor(() => expect(form.getByRole('combobox', { name: 'Sucursal 1' })).toHaveValue(id(99)))
  expect(form.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled()
  view.unmount(); fake.state.failBranches = true; mountEmployees(fake, <EmployeesPage />); await manage()
  await screen.findByText('No pudimos consultar las sucursales'); expect(screen.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled(); expect(fake.writes()).toHaveLength(0)
})
it('refuses a foreign-tenant branch response and leaves the full replacement disabled', async () => {
  const fake = employeeServer(); fake.state.branches = [{ ...fake.state.branches[0]!, tenantId: id(99) }]
  mountEmployees(fake, <EmployeesPage />); await manage(); await screen.findByText('No pudimos consultar las sucursales')
  expect(screen.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled(); expect(fake.writes()).toHaveLength(0)
})
it('keeps microseconds, supports overnight shifts and prevents exact duplicates', async () => {
  const fake = employeeServer()
  fake.state.employees[1]!.schedule = [{ dayOfWeek: 'monday', startTime: '09:00:00.000001', endTime: '18:00:00' }]
  mountEmployees(fake, <EmployeesPage />); await manage(worker.displayName, 'schedule')
  const form = within(screen.getByRole('dialog', { name: worker.displayName }))
  fireEvent.click(form.getByRole('button', { name: 'Añadir otro horario' }))
  fireEvent.click(form.getAllByRole('checkbox', { name: 'Martes' })[1]!)
  expect(form.queryByText('Segundos y precisión')).not.toBeInTheDocument()
  expect(form.getAllByLabelText('Hora de inicio')[1]).toHaveValue('08:00')
  expect(form.getAllByLabelText('Hora de fin')[1]).toHaveValue('20:00')
  fireEvent.change(form.getAllByLabelText('Hora de inicio')[1]!, { target: { value: '23:00' } })
  fireEvent.change(form.getAllByLabelText('Hora de fin')[1]!, { target: { value: '01:00' } })
  expect(form.getByText('El turno termina al día siguiente.')).toBeVisible()
  fireEvent.click(form.getByRole('button', { name: 'Añadir otro horario' }))
  fireEvent.click(form.getAllByRole('checkbox', { name: 'Martes' })[2]!)
  fireEvent.change(form.getAllByLabelText('Hora de inicio')[2]!, { target: { value: '23:30' } })
  fireEvent.change(form.getAllByLabelText('Hora de fin')[2]!, { target: { value: '01:00' } })
  fireEvent.click(form.getByRole('button', { name: 'Guardar cambios' }))
  expect(form.getByText('Hay horarios que se superponen.')).toBeVisible()
  expect(fake.writes()).toHaveLength(0)
  fireEvent.click(form.getByRole('button', { name: 'Quitar horario 3' }))
  fireEvent.click(form.getByRole('button', { name: 'Guardar cambios' }))
  await expectSavedAccess('Configurar horario')
  expect(fake.writes()).toHaveLength(1)
  const windows = JSON.parse(String(fake.writes()[0]![1]?.body)).windows
  expect(windows).toContainEqual(expect.objectContaining({ dayOfWeek: 'monday', startTime: '09:00:00.000001', endTime: '18:00:00', branchId: id(5) }))
  expect(windows).toContainEqual(expect.objectContaining({
    dayOfWeek: 'tuesday', startTime: '23:00:00', endTime: '01:00:00', endsNextDay: true,
  }))
})
it('requires an explicit save for an empty schedule and never labels it as permanent access', async () => {
  const fake = employeeServer(); mountEmployees(fake, <EmployeesPage />); await manage(worker.displayName, 'schedule')
  const form = within(screen.getByRole('dialog', { name: worker.displayName }))
  fireEvent.click(form.getByRole('button', { name: 'Quitar horario 1' }))
  expect(form.getByText(/Sin horario, el trabajador no puede operar/)).toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
  fireEvent.click(form.getByRole('button', { name: 'Guardar cambios' }))
  await expectSavedAccess('Configurar horario'); expect(JSON.parse(String(fake.writes()[0]?.[1]?.body))).toEqual({ branchIds: [id(5)], windows: [] })
})
it.each([1, 2])('blocks deactivating any Owner even with %s Owners visible, without trusting a paginated count', async count => {
  const fake = employeeServer(); fake.state.employees = count === 1 ? [owner] : [owner, { ...owner, userId: id(90), membershipId: id(91), displayName: 'Otro Owner unitario' }]
  mountEmployees(fake, <EmployeesPage />)
  const details = await employeeDetails(owner.displayName)
  fireEvent.click(details.getByRole('button', { name: 'Estado' }))
  expect(details.queryByRole('button', { name: /desactivar|reactivar/i })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('deactivates an active non-Owner only after explicit activation, then rereads without deleting history', async () => {
  const fake = employeeServer(); mountEmployees(fake, <EmployeesPage />); await manage(worker.displayName, 'status')
  const form = within(screen.getByRole('dialog', { name: 'Estado del integrante' })); const button = form.getByRole('button', { name: 'Desactivar empleado una vez' }); expect(fake.writes()).toHaveLength(0)
  fireEvent.click(button); fireEvent.click(button)
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Estado del integrante' })).not.toBeInTheDocument())
  await within(screen.getByRole('row', { name: /Trabajador unitario/ })).findByText('Inactivo'); expect(fake.writes()).toHaveLength(1); expect(fake.state.employees).toHaveLength(2)
  expect(screen.queryByRole('form', { name: 'Desactivar empleado' })).not.toBeInTheDocument()
  await waitFor(() => expect(screen.getByTestId('location')).not.toHaveTextContent('employeePending'))
  const details = within(screen.getByRole('dialog', { name: worker.displayName }))
  fireEvent.click(details.getByRole('button', { name: 'Sucursales y horarios' })); expect(details.getByRole('button', { name: 'Guardar cambios' })).toBeDisabled()
})
it('keeps lost branch writes blocked even if the read matches, including reload and consultation', async () => {
  const fake = employeeServer(); fake.state.loseBranches = true; const view = mountEmployees(fake, <EmployeesPage />); await manage(); await saveBranches()
  fireEvent.click(await screen.findByRole('button', { name: 'Volver a la página' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Comprobar resultado' }))
  const recovery = within(await screen.findByRole('dialog', { name: 'Resultado del cambio' }))
  expect(await recovery.findByRole('button', { name: 'Continuar' })).toBeDisabled()
  expect(screen.getByTestId('location').textContent).toContain('employeePending=branch-schedules'); expect(fake.writes()).toHaveLength(1)
  view.unmount(); mountEmployees(fake, <EmployeesPage />, `?employee=${id(20)}&employeePage=0&employeePending=branches`)
  expect(await screen.findByRole('button', { name: 'Comprobar resultado' })).toBeEnabled()
  const details = await employeeDetails()
  expect(details.getByRole('button', { name: 'Sucursales y horarios' })).toBeDisabled()
  expect(fake.writes()).toHaveLength(1)
})
it('requires verified reconciliation to unlock an uncertain schedule rather than retrying it', async () => {
  const fake = employeeServer(); fake.state.loseSchedule = true; mountEmployees(fake, <EmployeesPage />); await manage(worker.displayName, 'schedule')
  const form = within(screen.getByRole('dialog', { name: worker.displayName }));
  fireEvent.click(form.getByRole('button', { name: 'Quitar horario 1' }))
  fireEvent.click(form.getByRole('button', { name: 'Guardar cambios' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Volver a la página' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Comprobar resultado' }))
  const recovery = within(await screen.findByRole('dialog', { name: 'Resultado del cambio' }))
  const acknowledge = await recovery.findByRole('button', { name: 'Continuar' }); expect(acknowledge).toBeDisabled()
  fireEvent.click(recovery.getByRole('checkbox', { name: /Verifiqué el cambio solicitado/ })); fireEvent.click(acknowledge)
  await waitFor(() => expect(screen.getByTestId('location').textContent).not.toContain('employeePending'))
  expect(fake.writes()).toHaveLength(1)
})
it.each([true, false])('reconciles a lost deactivation only when the same membership is inactive (active=%s)', async active => {
  const fake = employeeServer(); fake.state.loseDeactivate = true; fake.state.remainActive = active; mountEmployees(fake, <EmployeesPage />); await manage(worker.displayName, 'status')
  const form = within(screen.getByRole('dialog', { name: 'Estado del integrante' })); fireEvent.click(form.getByRole('button', { name: 'Desactivar empleado una vez' }))
  if (active) {
    await waitFor(() => expect(form.getByRole('button', { name: 'Comprobar resultado' })).toBeEnabled())
    fireEvent.click(form.getByRole('button', { name: 'Comprobar resultado' }))
    const recovery = within(await screen.findByRole('dialog', { name: 'Resultado del cambio' }))
    await recovery.findByText(/Trabajador unitario.*Activo/)
    expect(recovery.queryByRole('button', { name: 'Continuar' })).not.toBeInTheDocument()
    expect(screen.getByTestId('location').textContent).toContain('employeePending=deactivate')
  } else { await within(screen.getByRole('row', { name: /Trabajador unitario/ })).findByText('Inactivo'); await waitFor(() => expect(screen.getByTestId('location').textContent).not.toContain('employeePending')) }
  expect(fake.writes()).toHaveLength(1)
})
it('shows actual administrative reach for Owner in the directory and the detail', async () => {
  const fake = employeeServer(); mountEmployees(fake, <EmployeesPage />)
  const row = within(await screen.findByRole('row', { name: /Owner unitario/ }))
  expect(row.getByText('Todas las sucursales')).toBeVisible()
  expect(row.getByText('Acceso administrativo')).toBeVisible()
  const details = await employeeDetails(owner.displayName)
  fireEvent.click(details.getByRole('button', { name: 'Sucursales y horarios' }))
  expect(details.getByText('Todas las sucursales de la botica · Acceso administrativo.')).toBeVisible()
  expect(details.queryByRole('button', { name: 'Editar horario' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it.each([400, 401, 403, 404, 409, 429])('shows HTTP %s without automatic retry or false administrative success', async status => {
  const fake = employeeServer(); fake.state.reject = status; mountEmployees(fake, <EmployeesPage />); await manage(); await saveBranches()
  await screen.findByText('No pudimos completar el cambio de acceso'); expect(fake.writes()).toHaveLength(1)
  expect(screen.queryByText(/Cambio guardado y empleado consultado nuevamente/)).not.toBeInTheDocument()
})
it('aborts an in-flight mutation on context change and ignores its late response', async () => {
  const fake = employeeServer(); let finish!: () => void; let signal: AbortSignal | null = null
  const normal = fake.fetcher.getMockImplementation()!
  fake.fetcher.mockImplementation(async (path, init) => {
    if (init?.method === 'PUT') { signal = init.signal as AbortSignal; await new Promise<void>(resolve => { finish = resolve }); return new Response(null, { status: 204 }) }
    if (String(path).includes('/tenants/' + id(99))) return json([])
    return normal(path, init)
  })
  const view = mountEmployees(fake, <EmployeesPage />); await manage(); await saveBranches(); await waitFor(() => expect(finish).toBeTypeOf('function'))
  view.changeContext({ ...workspace, tenantId: id(99), branchId: id(98), branch: { ...workspace.branch, tenantId: id(99), id: id(98) }, access: { ...workspace.access, tenantId: id(99), branchId: id(98) } })
  expect(signal!.aborted).toBe(true); await act(async () => { finish() })
  expect(screen.queryByText(/Cambio guardado y empleado consultado nuevamente/)).not.toBeInTheDocument(); expect(screen.queryByRole('dialog', { name: 'Asignar sucursales' })).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(1)
})
it('restores a direct employee detail and keeps the directory page after closing it', async () => {
  const fake = employeeServer()
  mountEmployees(fake, <EmployeesPage />, '?employee=' + id(20) + '&employeePage=0')
  const dialog = await screen.findByRole('dialog', { name: 'Trabajador unitario' })
  fireEvent.click(within(dialog).getByRole('button', { name: 'Cerrar Trabajador unitario' }))
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  expect(screen.getByTestId('location')).not.toHaveTextContent('employee=')
  expect(screen.getByTestId('location')).toHaveTextContent('employeePage=0')
  expect(fake.writes()).toHaveLength(0)
})

it('tracks detail links and browser history within the mounted directory', async () => {
  const fake = employeeServer()
  function History() {
    const go = useNavigate()
    return <>
      <button onClick={() => void go('?employee=' + id(20))}>Enlace al integrante</button>
      <button onClick={() => void go('?employee=' + id(999) + '&employeePage=20')}>Enlace fuera de página</button>
      <button onClick={() => void go(-1)}>Atrás</button>
      <button onClick={() => void go(1)}>Adelante</button>
    </>
  }
  mountEmployees(fake, <><History /><EmployeesPage /></>)
  fireEvent.click(screen.getByRole('button', { name: 'Enlace al integrante' }))
  await screen.findByRole('dialog', { name: 'Trabajador unitario' })
  fireEvent.click(screen.getByRole('button', { name: 'Atrás' }))
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  fireEvent.click(screen.getByRole('button', { name: 'Adelante' }))
  const dialog = await screen.findByRole('dialog', { name: 'Trabajador unitario' })
  fireEvent.click(within(dialog).getByRole('button', { name: 'Cerrar Trabajador unitario' }))
  fireEvent.click(screen.getByRole('button', { name: 'Enlace fuera de página' }))
  await screen.findByText('El integrante ya no está disponible en el directorio.')
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})

it('searches before server pagination and clears the query without writing', async () => {
  const fake = employeeServer()
  fake.state.employees = Array.from({ length: 21 }, (_, index) => ({ ...worker, membershipId: id(100 + index), userId: id(200 + index), displayName: 'Empleado ' + index }))
  mountEmployees(fake, <EmployeesPage />)
  await screen.findByRole('button', { name: 'Ver Empleado 0' })
  expect(screen.queryByRole('button', { name: 'Ver Empleado 20' })).not.toBeInTheDocument()
  fireEvent.change(screen.getByRole('searchbox', { name: 'Buscar personal' }), { target: { value: ' Empleado 20 ' } })
  await screen.findByRole('button', { name: 'Ver Empleado 20' })
  expect(fake.fetcher.mock.calls.some(([path]) => String(path).endsWith('/personnel?offset=0&limit=20&q=Empleado+20'))).toBe(true)
  fireEvent.click(screen.getByRole('button', { name: 'Limpiar búsqueda' }))
  await screen.findByRole('button', { name: 'Ver Empleado 0' })
  expect(fake.writes()).toHaveLength(0)
})
