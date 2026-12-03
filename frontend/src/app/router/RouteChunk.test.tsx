import { act, fireEvent, render, screen } from '@testing-library/react'
import { Link, MemoryRouter, Route, Routes } from 'react-router'
import { expect, it } from 'vitest'
import { RouteChunk } from './RouteChunk'
import { lazyRoute } from './lazyRoute'

it('keeps the surrounding workspace mounted when route assets cannot load', async () => {
  let rejectAssets!: (reason: Error) => void
  const assets = new Promise<never>((_, reject) => { rejectAssets = reject })
  const Unavailable = lazyRoute(() => assets)
  render(<MemoryRouter initialEntries={['/secundaria']}>
    <input aria-label="Edición en el espacio de trabajo" defaultValue="original" />
    <Link to="/">Volver a inicio</Link>
    <Routes>
      <Route path="/" element={<h1>Inicio</h1>} />
      <Route path="/secundaria" element={<RouteChunk><Unavailable /></RouteChunk>} />
    </Routes>
  </MemoryRouter>)
  expect(screen.getByRole('status')).toHaveTextContent('Abriendo sección')
  fireEvent.change(screen.getByRole('textbox'), { target: { value: 'sigue en memoria' } })
  await act(async () => { rejectAssets(new TypeError('Synthetic module fetch rejection')) })
  expect(await screen.findByRole('alert')).toHaveTextContent('Puedes seguir trabajando desde el menú')
  fireEvent.click(screen.getByRole('link', { name: 'Volver a inicio' }))
  expect(await screen.findByRole('heading', { name: 'Inicio' })).toBeVisible()
  expect(screen.getByRole('textbox')).toHaveValue('sigue en memoria')
})
