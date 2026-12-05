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
    if (!url.pathname.endsWith('/employee-gmail-designations')) return base(input, init)
    return authorized
      ? json([{ id: id(30), tenantId: workspace.tenantId, intentionId: id(31), email: 'pendiente@gmail.com',
        givenNames: 'Ana', familyNames: 'Simulada', role: 'cashier', status: 'pending', expiresAt: null, branches: [], windows: [] }])
      : json({ code: 'access.role_denied' }, 403)
  })
  function Directory() {
    const client = useQueryClient()
    return <><button onClick={() => void client.invalidateQueries({ predicate: query => query.queryKey.includes('gmail-designations') })}>Reconsultar en prueba</button><EmployeesPage /></>
  }
  const context = { ...workspace, session: { ...workspace.session, preauthorizedEmployeeInvitations: true } }
  mountEmployees(fake, <Directory />, '', context)
  await screen.findByText('Ana Simulada')
  authorized = false
  fireEvent.click(screen.getByRole('button', { name: 'Reconsultar en prueba' }))
  await screen.findByText('No pudimos consultar designaciones')
  expect(screen.queryByText('Ana Simulada')).not.toBeInTheDocument()
  expect(screen.queryByRole('button', { name: /Revocar designación/ })).not.toBeInTheDocument()
})

it('recovers the original designation by GET after losing the POST response and remounting', async () => {
  const fake = employeeServer()
  const base = fake.fetcher.getMockImplementation()!
  let issued: Record<string, unknown> | undefined
  fake.fetcher.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'https://unit.test')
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
  expect(dialog.getByRole('checkbox', { name: 'Sede unitaria' })).toBeChecked()
  fireEvent.change(dialog.getByLabelText('Nombres'), { target: { value: 'Ana' } })
  fireEvent.change(dialog.getByLabelText('Apellidos'), { target: { value: 'Simulada' } })
  fireEvent.click(dialog.getByRole('checkbox', { name: 'Lunes' }))
  fireEvent.change(screen.getByLabelText('Hora de inicio'), { target: { value: '22:00' } })
  fireEvent.change(screen.getByLabelText('Hora de fin'), { target: { value: '02:00' } })
  fireEvent.click(screen.getByRole('checkbox', { name: 'Termina al día siguiente' }))
  fireEvent.click(screen.getByRole('button', { name: 'Aplicar horario a los días seleccionados' }))
  fireEvent.click(dialog.getByRole('button', { name: 'Añadir empleado' }))
  await screen.findByText('No pudimos completar la operación')
  expect(fake.writes()).toHaveLength(1)
  expect(issued?.windows).toEqual([{ dayOfWeek: 'monday', startTime: '22:00:00', endTime: '02:00:00', endsNextDay: true }])
  fireEvent.click(screen.getByRole('button', { name: 'Volver a la página' }))
  expect(screen.getByRole('button', { name: 'Consultar operación original' })).toBeVisible()
  expect(fake.writes()).toHaveLength(1)
  page.unmount()

  mountEmployees(fake, <EmployeesPage />, '', context)
  const query = await screen.findByRole('button', { name: 'Consultar operación original' })
  fireEvent.click(query)
  await screen.findByText(/Empleado añadido/)
  await screen.findByText('Ana Simulada')
  expect(fake.writes()).toHaveLength(1)
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Consultar operación original' })).not.toBeInTheDocument())
})
