import { ChevronLeft, ChevronRight } from 'lucide-react'
import { Button } from './Button'

export function PageControls({ offset, count, busy, change, size = 20, maxOffset = 10_000 }: { offset: number; count?: number; busy: boolean; change: (offset: number) => void; size?: number; maxOffset?: number }) {
  const canAdvance = count === size && offset + size <= maxOffset
  if (offset === 0 && !canAdvance) return null
  return <nav className="page-controls" aria-label="Paginación" aria-busy={busy || undefined}>
    {offset > 0 && <Button variant="quiet" disabled={busy} onClick={() => change(Math.max(0, offset - size))}><ChevronLeft size={16} aria-hidden="true" />Página anterior</Button>}
    <span aria-current="page">Página {offset / size + 1}</span>
    {canAdvance && <Button variant="quiet" disabled={busy} onClick={() => change(offset + size)}>Página siguiente<ChevronRight size={16} aria-hidden="true" /></Button>}
  </nav>
}
