import type { ComponentPropsWithoutRef, ReactNode } from 'react'
import { ChevronDown, Info } from 'lucide-react'
import type { LucideIcon } from 'lucide-react'

export function InfoAccordion({ heading, description, icon: Icon = Info, children, className, ...props }:
  Omit<ComponentPropsWithoutRef<'details'>, 'children'> & { heading: ReactNode; description: string; icon?: LucideIcon; children: ReactNode }) {
  return <details {...props} className={className ? `info-accordion ${className}` : 'info-accordion'}>
    <summary>
      <Icon size={18} aria-hidden="true" />
      <span><strong>{heading}</strong><small>{description}</small></span>
      <ChevronDown size={18} className="info-accordion-chevron" aria-hidden="true" />
    </summary>
    <div className="info-accordion-content">{children}</div>
  </details>
}
