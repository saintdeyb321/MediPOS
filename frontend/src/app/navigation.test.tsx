import { screen, within } from '@testing-library/react'
import { expect, it } from 'vitest'
import { navigation } from './navigation'
import { WorkspaceNavigation } from './layouts/WorkspaceNavigation'
import { DashboardPage } from '../features/dashboard'
import { ApiErrorState } from '../features/access'
import { ApiError } from '../shared/api/http'
import { managementServer, mountTransfers, workspace } from '../features/notifications/management.test.support'

it.each(['owner', 'pharmacist', 'cashier'] as const)('shows implemented or partial modules for actual %s access without obsolete unavailable badges', role => {
  const w = { ...workspace, access: { ...workspace.access, role } }; const fake = managementServer(); mountTransfers(fake, <WorkspaceNavigation workspace={w} branches={[]} onBranchChange={() => {}} />, '', w)
  const nav = within(screen.getByRole('navigation', { name: 'Navegación principal' }))
  for (const item of navigation) {
    const accessibleName = item.availability === 'partial' ? item.label + ' · Parcial' : item.id === 'caja' ? 'Arqueos y cajas' : item.label
    if (item.roles.includes(role) && !(role === 'owner' && item.id === 'inventario')) {
      const link = nav.getByRole('link', { name: accessibleName }); expect(link).toHaveAttribute('href', item.id ? w.base + '/' + item.id : w.base)
      if (item.availability === 'partial') expect(link).toHaveAttribute('title', item.description)
      else expect(link).not.toHaveAttribute('title')
    } else expect(nav.queryByRole('link', { name: accessibleName })).not.toBeInTheDocument()
  }
  expect(nav.queryByText(/Pronto|Próximamente/)).not.toBeInTheDocument(); expect(fake.writes()).toHaveLength(0)
})
it('shows commercial metrics in Inicio and leaves navigation in the sidebar', () => {
  const fake = managementServer(); mountTransfers(fake, <DashboardPage metrics={<p>Ventas del día</p>} />)
  expect(screen.getByText('Ventas del día')).toBeVisible()
  expect(screen.queryByRole('link')).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
it('translates the new last-Owner error without revealing internal state or treating conflict as success', () => {
  const fake = managementServer(); mountTransfers(fake, <ApiErrorState error={new ApiError(409, 'membership.last_active_owner')} />); expect(screen.getByRole('alert')).toHaveTextContent('No se puede desactivar al último propietario activo de la botica.'); expect(fake.writes()).toHaveLength(0)
})
it('describes the implemented sales and purchasing modules in commercial language', () => {
  for (const id of ['ventas', 'compras', 'abastecimiento']) expect(navigation.find(item => item.id === id)?.description).not.toMatch(/borrador/i)
})
