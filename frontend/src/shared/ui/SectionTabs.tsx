import { useId, useRef } from 'react'
import type { ReactNode } from 'react'

export function SectionTabs<T extends string>({ label, items, value, change, children }: {
  label: string; items: ReadonlyArray<{ id: T; label: string }>; value: T; change: (value: T) => void; children: ReactNode
}) {
  const id = useId()
  const buttons = useRef(new Map<T, HTMLButtonElement>())
  return <>
    <div className="segmented-control section-tabs" role="tablist" aria-label={label} aria-orientation="horizontal">{items.map((item, index) => <button
      className="button quiet" type="button" role="tab" key={item.id} id={`${id}-${item.id}`} aria-controls={`${id}-panel`}
      aria-selected={value === item.id} tabIndex={value === item.id ? 0 : -1}
      ref={element => { if (element) buttons.current.set(item.id, element); else buttons.current.delete(item.id) }}
      onClick={() => change(item.id)} onKeyDown={event => {
        const next = event.key === 'ArrowRight' ? (index + 1) % items.length : event.key === 'ArrowLeft'
          ? (index + items.length - 1) % items.length : event.key === 'Home' ? 0 : event.key === 'End' ? items.length - 1 : null
        const tab = next === null ? undefined : items[next]
        if (!tab) return
        event.preventDefault(); change(tab.id); buttons.current.get(tab.id)?.focus()
      }}>{item.label}</button>)}</div>
    <div className="section-tab-panel" id={`${id}-panel`} role="tabpanel" aria-labelledby={`${id}-${value}`} tabIndex={0}>{children}</div>
  </>
}
