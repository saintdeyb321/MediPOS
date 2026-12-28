import { fireEvent, screen, waitFor, within } from '@testing-library/react'
import { useQueryClient } from '@tanstack/react-query'
import { expect, it } from 'vitest'
import { EmployeesPage } from './EmployeesPage'
import { employeeServer, id, json, mountEmployees, workspace } from './employees.test.support'

it('shows verified Gmail designations only when the server advertises support', () => {
  mountEmployees(employeeServer(), <EmployeesPage />)
  expect(screen.queryByRole('button', { name: 'Añadir empleado' })).not.toBeInTheDocument()
})

it('removes Gmail details from a cached directory when a new read is forbidden', async () => {
  const fake = employeeServer()
  const base = fake.fetcher.getMockImplementation()!
  let authorized = true
  fake.fetcher.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'https://unit.test')
    if (!url.pathname.endsWith('/personnel')) return base(input, init)
    return authorized
      ? json({ employees: [], hasMore: false, designations: [{ id: id(30), tenantId: workspace.tenantId, intentionId: id(31), email: 'pendiente@gmail.com',
        givenNames: 'Ana', familyNames: 'Simulada', role: 'cashier', status: 'pending', expiresAt: null, branches: [], windows: [] }] })
      : json({ code: 'access.role_denied' }, 403)
  })
  function Directory() {
    const client = useQueryClient()
    return <><button onClick={() => void client.invalidateQueries({ predicate: query => query.queryKey.includes('personnel') })}>Reconsultar en prueba</button><EmployeesPage /></>
  }
  const context = { ...workspace, session: { ...workspace.session, preauthorizedEmployeeInvitations: true } }
  mountEmployees(fake, <Directory />, '', context)
  await screen.findByText('Ana Simulada')
  authorized = false
  fireEvent.click(screen.getByRole('button', { name: 'Reconsultar en prueba' }))
  await screen.findByText('No pudimos consultar personal')
  expect(screen.queryByText('Ana Simulada')).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: /Cancelar invitación/ })).not.toBeInTheDocument()
})

it('recovers the original designation by GET after losing the POST response and remounting', async () => {
  const fake = employeeServer()
  const base = fake.fetcher.getMockImplementation()!
  let issued: Record<string, unknown> | undefined
  fake.fetcher.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'https://unit.test')
    if (url.pathname.endsWith('/personnel')) return json({ employees: [], hasMore: false, designations: issued ? [issued] : [] })
    if (!url.pathname.endsWith('/employee-gmail-designations')) return base(input, init)
    if (init?.method === 'POST') {
      issued = { ...JSON.parse(String(init.body)), id: id(30), tenantId: workspace.tenantId, status: 'pending', expiresAt: null }
      throw new TypeError('Lost acknowledgement')
    }
    const intention = url.searchParams.get('intentionId')
    return json(issued && (!intention || issued.intentionId === intention) ? [issued] : [])
  })
  const context = { ...workspace, session: { ...workspace.session, preauthorizedEmployeeInvitations: true } }
  const page = mountEmployees(fake, <EmployeesPage />, '', context)
  const open = screen.getByRole('button', { name: 'Añadir empleado' })
  await waitFor(() => expect(open).toBeEnabled())
  fireEvent.click(open)
  fireEvent.change(screen.getByLabelText('Gmail del integrante'), { target: { value: 'empleado@gmail.com' } })
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar Añadir empleado' }))
  expect(screen.queryByRole('textbox', { name: 'Gmail del integrante' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
  fireEvent.click(open)
  const dialog = within(screen.getByRole('dialog', { name: 'Añadir empleado' }))
  expect(screen.getByLabelText('Gmail del integrante')).toHaveValue('empleado@gmail.com')
  expect(dialog.getByRole('combobox', { name: 'Sucursal 1' })).toHaveValue(id(5))
  fireEvent.change(dialog.getByLabelText('Nombres'), { target: { value: 'Ana' } })
  fireEvent.change(dialog.getByLabelText('Apellidos'), { target: { value: 'Simulada' } })
  fireEvent.click(dialog.getByRole('checkbox', { name: 'Lunes' }))
  fireEvent.change(screen.getByLabelText('Hora de inicio'), { target: { value: '22:00' } })
  fireEvent.change(screen.getByLabelText('Hora de fin'), { target: { value: '02:00' } })
  expect(dialog.getByText('El turno termina al día siguiente.')).toBeVisible()
  fireEvent.click(dialog.getByRole('button', { name: 'Añadir empleado' }))
  const recovery = within(await screen.findByRole('dialog', { name: 'Resultado de la invitación' }))
  await recovery.findByText('No pudimos completar la operación')
  expect(fake.writes()).toHaveLength(1)
  expect(issued?.windows).toEqual([{ dayOfWeek: 'monday', startTime: '22:00:00', endTime: '02:00:00', endsNextDay: true, branchId: id(5) }])
  fireEvent.click(screen.getByRole('button', { name: 'Volver a la página' }))
  expect(screen.getByRole('button', { name: 'Comprobar resultado' })).toBeVisible()
  expect(fake.writes()).toHaveLength(1)
  page.unmount()

  mountEmployees(fake, <EmployeesPage />, '', context)
  const query = await within(await screen.findByRole('dialog', { name: 'Resultado de la invitación' })).findByRole('button', { name: 'Comprobar resultado' })
  fireEvent.click(query)
  await screen.findByText('Ana Simulada')
  expect(fake.writes()).toHaveLength(1)
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Comprobar resultado' })).not.toBeInTheDocument())
})

it('explains incomplete fields and saves a same-day schedule in one submit from the native clock', async () => {
  const fake = employeeServer()
  const base = fake.fetcher.getMockImplementation()!
  let issued: Record<string, unknown> | undefined
  fake.fetcher.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'https://unit.test')
    if (url.pathname.endsWith('/personnel')) return json({ employees: [], hasMore: false, designations: issued ? [issued] : [] })
    if (!url.pathname.endsWith('/employee-gmail-designations')) return base(input, init)
    if (init?.method === 'POST') {
      issued = { ...JSON.parse(String(init.body)), id: id(32), tenantId: workspace.tenantId, status: 'pending', expiresAt: null }
      return json(issued, 201)
    }
    return json(issued ? [issued] : [])
  })
  const context = { ...workspace, session: { ...workspace.session, preauthorizedEmployeeInvitations: true } }
  mountEmployees(fake, <EmployeesPage />, '', context)
  const open = screen.getByRole('button', { name: 'Añadir empleado' })
  await waitFor(() => expect(open).toBeEnabled())
  fireEvent.click(open)
  const modal = screen.getByRole('dialog', { name: 'Añadir empleado' })
  const dialog = within(modal)
  const submit = dialog.getByRole('button', { name: 'Añadir empleado' })
  expect(submit.closest('footer')).not.toBeNull()
  expect(submit).toBeDisabled()
  expect(fake.writes()).toHaveLength(0)
  fireEvent.change(dialog.getByLabelText('Nombres'), { target: { value: 'Ana' } })
  fireEvent.change(dialog.getByLabelText('Apellidos'), { target: { value: 'Simulada' } })
  fireEvent.change(dialog.getByLabelText('Gmail del integrante'), { target: { value: 'prueba@gmail.com' } })
  fireEvent.click(dialog.getByRole('button', { name: 'Todos' }))
  fireEvent.change(dialog.getByLabelText('Hora de inicio'), { target: { value: '08:00' } })
  fireEvent.change(dialog.getByLabelText('Hora de fin'), { target: { value: '23:59' } })
  expect(dialog.queryByText('El turno termina al día siguiente.')).not.toBeInTheDocument()
  fireEvent.click(submit)
  await screen.findByText('Ana Simulada')
  expect(fake.writes()).toHaveLength(1)
  expect(issued?.windows).toHaveLength(7)
  expect(issued?.windows).toEqual(expect.arrayContaining([{ dayOfWeek: 'monday', startTime: '08:00:00', endTime: '23:59:00', endsNextDay: false, branchId: id(5) }]))
})

it('revokes a pending designation with one request from its confirmation dialog', async () => {
  const fake = employeeServer()
  const base = fake.fetcher.getMockImplementation()!
  const row = { id: id(30), tenantId: workspace.tenantId, intentionId: id(31), email: 'pendiente@gmail.com',
    givenNames: 'Ana', familyNames: 'Simulada', role: 'cashier', status: 'pending', expiresAt: null, branches: [], windows: [] }
  fake.fetcher.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'https://unit.test')
    if (url.pathname.endsWith('/personnel')) return json({ employees: [], hasMore: false, designations: row.status === 'pending' ? [row] : [] })
    if (url.pathname.endsWith(`/employee-gmail-designations/${row.id}/revoke`) && init?.method === 'POST') {
      row.status = 'revoked'
      return json(row)
    }
    return base(input, init)
  })
  mountEmployees(fake, <EmployeesPage />, '', { ...workspace, session: { ...workspace.session, preauthorizedEmployeeInvitations: true } })
  const pending = within(await screen.findByRole('row', { name: /pendiente@gmail.com/ }))
  fireEvent.click(pending.getByText('Acciones'))
  fireEvent.click(pending.getByRole('button', { name: 'Cancelar invitación' }))
  const dialog = within(await screen.findByRole('dialog', { name: 'Cancelar invitación' }))
  fireEvent.click(dialog.getByRole('button', { name: 'Confirmar cancelación' }))
  await waitFor(() => expect(screen.queryByRole('row', { name: /pendiente@gmail.com/ })).not.toBeInTheDocument())
  expect(fake.writes()).toHaveLength(1)
})
