import type { KeyboardEvent, ReactNode, RefObject } from 'react'

// Native modal supplies an inert background and focus restoration.
// Cycle Tab within its controls instead of sending it to browser chrome at either end.
function containTab(event: KeyboardEvent<HTMLDialogElement>) {
  if (event.key !== 'Tab' || (event.target as HTMLElement).closest('dialog') !== event.currentTarget) return
  const controls = [...event.currentTarget.querySelectorAll<HTMLElement>('a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled), summary, [tabindex]')]
    .filter(element => element.closest('dialog') === event.currentTarget && element.tabIndex >= 0 && !element.matches(':disabled') && !element.closest('[inert]') && element.getClientRects().length > 0 && getComputedStyle(element).visibility !== 'hidden')
  const first = controls[0]
  const last = controls.at(-1)
  const activeIsControl = controls.some(element => element === document.activeElement)
  if (!first || !last) {
    event.preventDefault()
    event.currentTarget.focus()
  } else if (event.shiftKey && (document.activeElement === first || !activeIsControl)) {
    event.preventDefault()
    last.focus()
  } else if (!event.shiftKey && (document.activeElement === last || !activeIsControl)) {
    event.preventDefault()
    first.focus()
  }
}

export function Dialog({ dialogRef, label, labelledBy, describedBy, className, children, onClose, onCancel }: {
  dialogRef: RefObject<HTMLDialogElement | null>; label: string; className?: string; children: ReactNode
  labelledBy?: string; describedBy?: string
  onClose?: () => void
  onCancel?: () => void
}) {
  return (
    <dialog ref={dialogRef} aria-modal="true" aria-label={labelledBy ? undefined : label} aria-labelledby={labelledBy} aria-describedby={describedBy}
      className={className} tabIndex={-1} onKeyDown={containTab}
      onCancel={event => { event.preventDefault(); if (event.target === event.currentTarget) onCancel?.() }}
      onClose={event => { if (event.target === event.currentTarget) onClose?.() }}>
      {children}
    </dialog>
  )
}
