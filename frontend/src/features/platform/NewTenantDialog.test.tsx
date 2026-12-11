import { fireEvent, render, screen } from '@testing-library/react'
import { expect, it, vi } from 'vitest'
import { NewTenantForm } from './NewTenantDialog'

function mountForm(locked: boolean, create: () => Promise<boolean | undefined>) {
  render(<>
    <NewTenantForm id="new-tenant-test" locked={locked} create={create} />
    <button type="submit" form="new-tenant-test" disabled={locked}>Crear botica y asignación pendiente</button>
  </>)
}

// Form/orchestration regression only; no real Google, PostgreSQL or commercial operation.
it('asks for the pending Gmail before creation, without a UUID or an invitation link', () => {
  const create = vi.fn().mockResolvedValue(undefined)
  mountForm(false, create)
  const submit = screen.getByRole('button', { name: 'Crear botica y asignación pendiente' })
  fireEvent.change(screen.getByLabelText('Nombre comercial'), { target: { value: 'Synthetic onboarding test' } })
  fireEvent.click(submit)
  expect(screen.getByText('Escribe el correo del propietario.')).toBeVisible()
  expect(screen.getByLabelText('Gmail del propietario')).toHaveFocus()
  expect(create).not.toHaveBeenCalled()
  fireEvent.change(screen.getByLabelText('Gmail del propietario'), { target: { value: 'future.owner+test@example.invalid' } })
  fireEvent.click(submit)
  expect(create).toHaveBeenCalledTimes(1)
  expect(create.mock.calls[0]![0]).toEqual({
    tradingName: 'Synthetic onboarding test', ownerEmail: 'future.owner+test@example.invalid',
    maxBranches: 2, termMonths: 0,
  })
  expect(screen.getByRole('option', { name: 'Prueba gratuita · 7 días' })).toBeInTheDocument()
  expect(screen.queryByLabelText(/Identificador interno/)).not.toBeInTheDocument()
})
it.each([1, 3, 6, 12])('submits a %i-month calendar period without a client-calculated date', months => {
  const create = vi.fn().mockResolvedValue(undefined)
  mountForm(false, create)
  fireEvent.change(screen.getByLabelText('Nombre comercial'), { target: { value: 'Synthetic botica' } })
  fireEvent.change(screen.getByLabelText('Gmail del propietario'), { target: { value: 'owner@example.invalid' } })
  fireEvent.change(screen.getByRole('combobox', { name: 'Plan de licencia' }), { target: { value: String(months) } })
  fireEvent.click(screen.getByRole('button', { name: 'Crear botica y asignación pendiente' }))
  expect(create.mock.calls[0]![0]).toEqual({
    tradingName: 'Synthetic botica', ownerEmail: 'owner@example.invalid',
    maxBranches: 2, termMonths: months,
  })
})

it('does not submit while the original creation is locked for recovery', () => {
  const create = vi.fn()
  mountForm(true, create)
  expect(screen.getByRole('button', { name: 'Crear botica y asignación pendiente' })).toBeDisabled()
  fireEvent.submit(screen.getByRole<HTMLButtonElement>('button', { name: 'Crear botica y asignación pendiente' }).form!)
  expect(create).not.toHaveBeenCalled()
})
