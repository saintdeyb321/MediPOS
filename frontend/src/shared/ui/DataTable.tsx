import type { ReactNode } from 'react'

export function DataTable({ label, children, footer, density = 'comfortable', tableClassName }: {
  label: string
  children: ReactNode
  footer?: ReactNode
  density?: 'comfortable' | 'compact'
  tableClassName?: string
}) {
  return <div className="data-table" data-density={density} role="region" aria-label={label} tabIndex={0}>
    <table className={tableClassName}>{children}</table>
    {footer && <div className="data-table-footer">{footer}</div>}
  </div>
}
