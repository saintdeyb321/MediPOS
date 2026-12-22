import type { ReactNode } from 'react'

export function DataTable({ label, children, footer, density = 'comfortable', layout = 'auto', tableClassName, contained = false }: {
  label: string
  children: ReactNode
  footer?: ReactNode
  density?: 'comfortable' | 'compact'
  layout?: 'auto' | 'directory'
  tableClassName?: string
  contained?: boolean
}) {
  return <div className="data-table" data-density={density} data-layout={layout} data-contained={contained || undefined} role="region" aria-label={label} tabIndex={0}>
    <table className={tableClassName}>{children}</table>
    {footer && <div className="data-table-footer">{footer}</div>}
  </div>
}
