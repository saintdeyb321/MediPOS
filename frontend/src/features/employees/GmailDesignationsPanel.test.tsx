import { fireEvent, screen, waitFor } from '@testing-library/react'
import { expect, it } from 'vitest'
import { EmployeesPage } from './EmployeesPage'
import { employeeServer, id, json, mountEmployees, time, workspace } from './employees.test.support'

it('shows verified Gmail designations only when the server advertises support', () => {
  mountEmployees(employeeServer(), <EmployeesPage />)
  expect(screen.queryByRole('button', { name: 'Acceso por Gmail' })).not.toBeInTheDocument()
})

it('recovers the original designation by GET after losing the POST response and remounting', async () => {
  const fake = employeeServer()
  const base = fake.fetcher.getMockImplementation()!
  let issued: Record<string, unknown> | undefined
  fake.fetcher.mockImplementation(async (input, init) => {
    const url = new URL(String(input), 'https://unit.test')
    if (!url.pathname.endsWith('/employee-gmail-designations')) return base(input, init)
    if (init?.method === 'POST') {
      issued = { ...JSON.parse(String(init.body)), id: id(30), tenantId: workspace.tenantId, status: 'pending', expiresAt: time }
      throw new TypeError('Lost acknowledgement')
    }
    const intention = url.searchParams.get('intentionId')
    return json(issued && (!intention || issued.intentionId === intention) ? [issued] : [])
  })
  const context = { ...workspace, session: { ...workspace.session, preauthorizedEmployeeInvitations: true } }
  const page = mountEmployees(fake, <EmployeesPage />, '', context)
  fireEvent.click(screen.getByRole('button', { name: 'Invitar integrante' }))
  fireEvent.change(screen.getByLabelText('Gmail del integrante'), { target: { value: 'empleado@gmail.com' } })
  fireEvent.click(screen.getByRole('button', { name: 'Integrantes' }))
  expect(screen.queryByRole('textbox', { name: 'Gmail del integrante' })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
  fireEvent.click(screen.getByRole('button', { name: 'Acceso por Gmail' }))
  expect(screen.getByLabelText('Gmail del integrante')).toHaveValue('empleado@gmail.com')
  fireEvent.click(await screen.findByRole('checkbox', { name: 'Sede unitaria' }))
  fireEvent.change(screen.getByLabelText('Hora de inicio'), { target: { value: '22:00' } })
  fireEvent.change(screen.getByLabelText('Hora de fin'), { target: { value: '02:00' } })
  fireEvent.click(screen.getByRole('checkbox', { name: 'Termina al día siguiente' }))
  fireEvent.click(screen.getByRole('button', { name: 'Agregar ventana' }))
  fireEvent.click(screen.getByRole('button', { name: 'Autorizar acceso por Gmail' }))
  await screen.findByText('No pudimos completar la operación')
  expect(fake.writes()).toHaveLength(1)
  expect(issued?.windows).toEqual([{ dayOfWeek: 'monday', startTime: '22:00:00', endTime: '02:00:00', endsNextDay: true }])
  fireEvent.click(screen.getByRole('button', { name: 'Integrantes' }))
  expect(screen.getByRole('button', { name: 'Revisar designación Gmail pendiente' })).toBeVisible()
  expect(fake.writes()).toHaveLength(1)
  page.unmount()

  mountEmployees(fake, <EmployeesPage />, '', context)
  fireEvent.click(screen.getByRole('button', { name: 'Acceso por Gmail' }))
  const query = await screen.findByRole('button', { name: 'Consultar operación original' })
  expect(screen.getByRole('button', { name: 'Autorizar acceso por Gmail' })).toBeDisabled()
  fireEvent.click(query)
  await screen.findByText(/Designación encontrada/)
  expect(fake.writes()).toHaveLength(1)
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Consultar operación original' })).not.toBeInTheDocument())
})
