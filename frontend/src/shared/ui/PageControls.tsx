import { ChevronFirst, ChevronLast, ChevronLeft, ChevronRight } from 'lucide-react'
import { Button } from './Button'

export function PageControls({ offset, count, total, busy, change, size = 20, maxOffset = 10_000 }: { offset: number; count?: number; total?: number; busy: boolean; change: (offset: number) => void; size?: number; maxOffset?: number }) {
  if (total !== undefined) {
    const last = Math.max(1, Math.ceil(total / size))
    const page = Math.min(last, Math.floor(offset / size) + 1)
    const visible = [...new Set([1, page - 1, page, page + 1, last])].filter(value => value >= 1 && value <= last).sort((a, b) => a - b)
    const go = (value: number) => change((value - 1) * size)
    return <nav className="page-controls page-controls-numbered" aria-label="Paginación" aria-busy={busy || undefined}>
      <span className="page-controls-summary" aria-live="polite">{total} {total === 1 ? 'registro' : 'registros'} · Página {page} de {last}</span>
      {last > 1 && <div className="page-controls-buttons">
        <Button variant="quiet" size="sm" aria-label="Primera página" disabled={busy || page === 1} onClick={() => go(1)}><ChevronFirst size={17} /></Button>
        <Button variant="quiet" size="sm" aria-label="Página anterior" disabled={busy || page === 1} onClick={() => go(page - 1)}><ChevronLeft size={17} /></Button>
        {visible.map((value, index) => <span key={value} className="page-controls-item">
          {value - (visible[index - 1] ?? value) > 1 && <span aria-hidden="true">…</span>}
          <Button variant={page === value ? 'secondary' : 'quiet'} size="sm" aria-label={`Página ${value}`} aria-current={page === value ? 'page' : undefined}
            disabled={busy} onClick={() => go(value)}>{value}</Button>
        </span>)}
        <Button variant="quiet" size="sm" aria-label="Página siguiente" disabled={busy || page === last} onClick={() => go(page + 1)}><ChevronRight size={17} /></Button>
        <Button variant="quiet" size="sm" aria-label="Última página" disabled={busy || page === last} onClick={() => go(last)}><ChevronLast size={17} /></Button>
      </div>}
    </nav>
  }
  const canAdvance = count === size && offset + size <= maxOffset
  if (offset === 0 && !canAdvance) return null
  return <nav className="page-controls" aria-label="Paginación" aria-busy={busy || undefined}>
    {offset > 0 && <Button variant="quiet" disabled={busy} onClick={() => change(Math.max(0, offset - size))}><ChevronLeft size={16} aria-hidden="true" />Página anterior</Button>}
    <span aria-current="page">Página {offset / size + 1}</span>
    {canAdvance && <Button variant="quiet" disabled={busy} onClick={() => change(offset + size)}>Página siguiente<ChevronRight size={16} aria-hidden="true" /></Button>}
  </nav>
}
