import type { ReactNode } from 'react'

export function DataTable({ label, children, footer, density = 'comfortable', layout = 'auto', tableClassName }: {
  label: string
  children: ReactNode
  footer?: ReactNode
  density?: 'comfortable' | 'compact'
  layout?: 'auto' | 'directory'
  tableClassName?: string
}) {
  return <div className="data-table" data-density={density} data-layout={layout} role="region" aria-label={label} tabIndex={0}>
    <table className={tableClassName}>{children}</table>
    {footer && <div className="data-table-footer">{footer}</div>}
  </div>
}
