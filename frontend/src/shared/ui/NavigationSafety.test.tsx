// @vitest-environment jsdom
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react'
import { createMemoryRouter, Link, RouterProvider, useLocation, useNavigate } from 'react-router'
import { beforeEach, expect, it } from 'vitest'
import { NavigationSafety } from './NavigationSafety'
import { useNavigationProtection } from './NavigationProtection'
import { Drawer, Modal } from './Modal'

const base = '/boticas/019a0162-0000-7000-8000-000000000002/sucursales/019a0162-0000-7000-8000-000000000005'
const purchase = base + '/compras'; const inventory = base + '/inventario'
beforeEach(() => sessionStorage.clear())
function mount(search = '', busyInitially = false) {
  let finish = () => {}
  function Editor() {
    const [busy, setBusy] = React.useState(busyInitially)
    finish = () => setBusy(false); useNavigationProtection({ busy })
    const navigate = useNavigate()
    return <><input aria-label="Línea local" /><button onClick={() => navigate(purchase, { replace: true })}>Conciliar sin escritura</button></>
  }
  function Content() {
    const location = useLocation()
    return <><output data-testid="path">{location.pathname + location.search}</output><Link to={inventory}>Ir a inventario</Link><Link to={purchase}>Ir a compras sin parámetros</Link>{location.pathname === purchase && <Editor />}</>
  }
  const router = createMemoryRouter([{ path: '*', element: <NavigationSafety identity="synthetic-owner"><Content /></NavigationSafety> }], { initialEntries: [purchase + search] })
  const view = render(<RouterProvider router={router} />)
  return { router, ...view, finish: () => finish() }
}
import * as React from 'react'
it.each([['Cancelar', Modal], ['Cerrar Prueba', Drawer]] as const)('closes an edited surface through %s without posting', (action, Surface) => {
  function Editor() {
    const [open, setOpen] = React.useState(true)
    return <Surface open={open} title="Prueba" cancelLabel="Cancelar" onClose={() => setOpen(false)}><input aria-label="Dato local" /></Surface>
  }
  render(<Editor />)
  fireEvent.change(screen.getByRole('textbox', { name: 'Dato local' }), { target: { value: 'Texto local' } })
  fireEvent.click(screen.getByRole('button', { name: action }))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})
it('keeps nested modal drafts on Escape and backdrop presses', () => {
  function Editor() {
    const [open, setOpen] = React.useState(false)
    return <Modal open title="Ingreso" onClose={() => { throw new Error('parent closed') }}>
      <input aria-label="Partida" defaultValue="Partida local" />
      <button onClick={() => setOpen(true)}>Nuevo producto</button>
      <Modal open={open} title="Producto" onClose={() => setOpen(false)}>
        <input aria-label="Nombre" defaultValue="Nombre local" />
      </Modal>
    </Modal>
  }
  render(<Editor />)
  fireEvent.click(screen.getByRole('button', { name: 'Nuevo producto' }))
  const child = screen.getByRole('dialog', { name: 'Producto' })
  const escape = new Event('cancel', { cancelable: true })
  fireEvent(child, escape)
  fireEvent.pointerDown(screen.getByRole('textbox', { name: 'Nombre' }))
  fireEvent.pointerUp(child, { clientX: -1, clientY: -1 })
  fireEvent.click(child, { clientX: -1, clientY: -1 })
  expect(escape.defaultPrevented).toBe(true)
  expect(child).toHaveAttribute('open')
  expect(screen.getByRole('textbox', { name: 'Nombre' })).toHaveValue('Nombre local')
  fireEvent.click(screen.getByRole('button', { name: 'Cerrar Producto' }))
  expect(child).not.toHaveAttribute('open')
  expect(screen.getByRole('dialog', { name: 'Ingreso' })).toHaveAttribute('open')
  expect(screen.getByRole('textbox', { name: 'Partida' })).toHaveValue('Partida local')
})
it('leaves an ordinary edited form and allows unload without an operation', async () => {
  mount()
  fireEvent.change(screen.getByRole('textbox', { name: 'Línea local' }), { target: { value: 'Texto local' } })
  const unload = new Event('beforeunload', { cancelable: true })
  window.dispatchEvent(unload)
  expect(unload.defaultPrevented).toBe(false)
  fireEvent.click(screen.getByText('Ir a inventario'))
  await waitFor(() => expect(screen.getByTestId('path')).toHaveTextContent(inventory))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})
it('does not permit navigation while a request is active and unblocks when it finishes', async () => {
  const view = mount('', true); fireEvent.click(screen.getByText('Ir a inventario'))
  expect(await screen.findByRole('button', { name: 'Continuar' })).toBeDisabled()
  act(() => view.finish()); await waitFor(() => expect(screen.getByRole('button', { name: 'Continuar' })).toBeEnabled())
  fireEvent.click(screen.getByRole('button', { name: 'Continuar' })); await waitFor(() => expect(screen.getByTestId('path')).toHaveTextContent(inventory))
})
it('preserves the original pending address through navigation and a reload on the same module', async () => {
  const search = '?receiptPending=lines&purchase=019a0162-0000-7000-8000-000000000020'
  const view = mount(search); fireEvent.click(screen.getByText('Ir a compras sin parámetros'))
  fireEvent.click(await screen.findByRole('button', { name: 'Salir conservando recuperación' }))
  const recovery = await screen.findByRole('link', { name: 'Volver a la operación original sin reenviar' }); expect(recovery).toHaveAttribute('href', purchase + search)
  view.unmount(); mount(); expect(await screen.findByRole('link', { name: 'Volver a la operación original sin reenviar' })).toHaveAttribute('href', purchase + search)
})
it('finishes navigation after logout revokes the identity without asking to continue', async () => {
  let revoke = () => {}
  function Shell() {
    const [identity, setIdentity] = React.useState<string | undefined>('synthetic-admin')
    revoke = () => setIdentity(undefined)
    return <NavigationSafety identity={identity}><Content /></NavigationSafety>
  }
  function Content() {
    const location = useLocation()
    useNavigationProtection({ busy: location.pathname === '/plataforma' })
    return <><Link to="/">Salir</Link><output data-testid="logout-path">{location.pathname}</output></>
  }
  const router = createMemoryRouter([{ path: '*', element: <Shell /> }], { initialEntries: ['/plataforma'] })
  render(<RouterProvider router={router} />)
  fireEvent.click(screen.getByRole('link', { name: 'Salir' }))
  expect(await screen.findByRole('dialog')).toBeInTheDocument()
  act(() => revoke())
  await waitFor(() => expect(screen.getByTestId('logout-path')).toHaveTextContent(/^\/$/))
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
})
it('removes the pointer only when the original module clears its marker with replace', async () => {
  mount('?receiptPending=lines'); fireEvent.click(screen.getByText('Conciliar sin escritura'))
  await waitFor(() => expect(JSON.parse(sessionStorage.getItem('medipos-operation-addresses-v1/synthetic-owner')!)).toEqual([]))
})
it('retains an invitation intention instead of treating it as a disposable filter', async () => {
  const search = '?invitationRequest=019a0162-0000-7000-8000-000000000021&invitationAction=create'
  mount(search); fireEvent.click(screen.getByText('Ir a inventario'))
  fireEvent.click(await screen.findByRole('button', { name: 'Salir conservando recuperación' }))
  expect(await screen.findByRole('link', { name: 'Volver a la operación original sin reenviar' })).toHaveAttribute('href', purchase + search)
})
it('retains a platform recovery address across context navigation, scoped to the same identity', async () => {
  const address = '/plataforma?creationKey=019a0162-0000-7000-8000-000000000021&platformPending=create'
  function Content() { return <><Link to="/seleccionar-botica">Cambiar de contexto</Link><output>{useLocation().pathname}</output></> }
  const router = createMemoryRouter([{ path: '*', element: <NavigationSafety identity="synthetic-admin"><Content /></NavigationSafety> }], { initialEntries: [address] })
  render(<RouterProvider router={router} />)
  fireEvent.click(screen.getByRole('link', { name: 'Cambiar de contexto' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Salir conservando recuperación' }))
  expect(await screen.findByRole('link', { name: 'Volver a la operación original sin reenviar' })).toHaveAttribute('href', address)
  expect(sessionStorage.getItem('medipos-operation-addresses-v1/synthetic-admin')).toContain('creationKey')
  expect(sessionStorage.getItem('medipos-operation-addresses-v1/another-user')).toBeNull()
})
