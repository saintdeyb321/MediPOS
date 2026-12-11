import { useContext, useId } from 'react'
import { createPortal } from 'react-dom'
import { HelpPopover } from './HelpPopover'
import { DialogActions } from './dialogActions'
import type { ReactNode } from 'react'

type Columns = 1 | 2 | 3

export function FormGrid({ columns = 2, layout = 'fields', children }: { columns?: Columns; layout?: 'fields' | 'sections'; children: ReactNode }) {
  return <div className="form-grid-frame"><div className="form-grid" data-columns={columns} data-layout={layout}>{children}</div></div>
}

export function ReadOnlyFields({ entries, columns = 3 }: { entries: readonly (readonly [string, ReactNode])[]; columns?: Columns }) {
  return <div className="form-grid-frame"><dl className="form-grid read-only-fields" data-columns={columns}>
    {entries.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}
  </dl></div>
}

export function FormSection({ title, description, columns = 1, children }: { title: string; description?: string; columns?: Columns; children: ReactNode }) {
  const id = useId()
  return <section className="form-section" aria-labelledby={id}>
    <div className="form-section-heading"><h3 id={id}>{title}</h3>{description && <p>{description}</p>}</div>
    <FormGrid columns={columns}>{children}</FormGrid>
  </section>
}

export function FormFooter({ children, docked = false }: { children: ReactNode; docked?: boolean }) {
  const target = useContext(DialogActions)
  if (docked && target !== undefined) return target && createPortal(children, target)
  return <div className="form-footer form-actions">{children}</div>
}

export function InlineHelp({ title = 'Más información', children }: { title?: string; children: ReactNode }) {
  return <HelpPopover label={title} variant="label">{children}</HelpPopover>
}
