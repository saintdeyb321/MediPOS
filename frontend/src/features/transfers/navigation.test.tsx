import { screen, within } from '@testing-library/react'
import { expect, it } from 'vitest'
import { WorkspaceNavigation } from '../../app/layouts/WorkspaceNavigation'
import { DashboardPage } from '../dashboard'
import { mountTransfers, transferServer, workspace } from './transfers.test.support'

it('exposes the real transfers route without inheriting an unavailable label in the workspace navigation', () => {
  const fake = transferServer(); mountTransfers(fake, <WorkspaceNavigation workspace={workspace} branches={[]} onBranchChange={() => {}} />)
  const link = screen.getByRole('link', { name: 'Transferencias' }); expect(link).toHaveAttribute('href', workspace.base + '/transferencias'); expect(link).not.toHaveAttribute('title')
  expect(within(link).queryByText('Pronto')).not.toBeInTheDocument(); expect(screen.getByRole('link', { name: 'Reportes' })).not.toHaveAttribute('title'); expect(fake.writes()).toHaveLength(0)
})
it('leaves access to transfers in the sidebar', () => {
  const fake = transferServer(); mountTransfers(fake, <DashboardPage />)
  expect(screen.queryByRole('link', { name: /^Transferencias/ })).not.toBeInTheDocument()
  expect(fake.writes()).toHaveLength(0)
})
