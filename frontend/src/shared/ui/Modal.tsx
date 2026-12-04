import { useNavigationProtection } from './NavigationProtection'
import { useEffect, useId, useRef } from 'react'
import type { ReactNode } from 'react'
import { X } from 'lucide-react'
import { Button, IconButton } from './Button'
import { Dialog } from './Dialog'

export interface ModalProps {
  open: boolean
  title: string
  description?: string
  children: ReactNode
  footer?: ReactNode
  cancelLabel?: string
  onClose: () => void
  busy?: boolean
  recovery?: boolean
  // Hide only: retain the original request, form state and persistent recovery marker.
  onRecoveryClose?: () => void
  wide?: boolean
  trackNavigation?: boolean
}

// Children remain mounted: closing a surface must not discard an operation's hook,
// identity or reconciliation state. The feature owns those states and resets them.
export function Modal({ open, title, description, children, footer, cancelLabel, onClose, onRecoveryClose, busy = false, recovery = false, wide = false, trackNavigation = true, side = false }: ModalProps & { side?: boolean }) {
  useNavigationProtection({ busy: trackNavigation && open && busy, pending: trackNavigation && open && recovery })
  const dialog = useRef<HTMLDialogElement>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const trigger = useRef<HTMLElement | null>(null)
  const wasBusy = useRef(busy)
  const descriptionId = useId(); const titleId = useId()
  const blocked = busy || (recovery && !onRecoveryClose)
  function restoreFocus() {
    const source = trigger.current
    if (source?.isConnected && !source.matches(':disabled') && source.getClientRects().length) source.focus()
    else Array.from(document.querySelectorAll<HTMLElement>('[data-recovery-focus]')).find(element => !element.closest('dialog') && !element.matches(':disabled') && element.getClientRects().length)?.focus()
  }
  useEffect(() => {
    const element = dialog.current
    if (!element) return
    if (open && !element.open) {
      trigger.current = document.activeElement instanceof HTMLElement ? document.activeElement : null
      element.showModal()
      heading.current?.focus()
    } else if (!open && element.open) {
      element.close()
      restoreFocus()
    }
    return () => {
      if (element.open) {
        element.close()
        restoreFocus()
      }
    }
  }, [open])
  useEffect(() => {
    const finished = wasBusy.current && !busy
    wasBusy.current = busy
    if (!finished || !open) return
    const alert = Array.from(dialog.current?.querySelectorAll<HTMLElement>('[role="alert"]') ?? []).find(element => element.getClientRects().length && !element.closest('[inert]'))
    if (alert) { alert.setAttribute('tabindex', '-1'); alert.focus({ preventScroll: true }) }
  }, [busy, open])
  function requestClose() {
    if (blocked) return
    if (recovery) onRecoveryClose?.()
    else onClose()
  }
  return <Dialog dialogRef={dialog} label={title} labelledBy={titleId} describedBy={description ? descriptionId : undefined} className={`task-dialog${side ? ' task-drawer' : ''}${wide ? ' task-dialog-wide' : ''}`}
    closeDisabled={blocked} onRequestClose={requestClose}>
    <header className="task-dialog-heading">
      <div><h2 id={titleId} ref={heading} tabIndex={-1}>{title}</h2>
        {description && <p id={descriptionId}>{description}</p>}</div>
      <IconButton label={recovery && onRecoveryClose ? `Volver a la página conservando ${title}` : `Cerrar ${title}`} disabled={blocked} onClick={requestClose}><X size={20} /></IconButton>
    </header>
    <div className="task-dialog-body">
      <div className="task-dialog-content">{children}</div>
    </div>
    {(footer || cancelLabel || busy || recovery) && <footer className="task-dialog-footer">
      {(busy || recovery) && <p className="task-dialog-lock" role="status">{busy ? 'Petición en curso. Espera a que termine antes de salir.' : onRecoveryClose ? 'Resultado pendiente de conciliación. Volver a la página conserva la operación y no permite repetirla.' : 'Resultado pendiente de conciliación. Consulta la operación original antes de continuar.'}</p>}
      {recovery && onRecoveryClose && <Button variant="secondary" disabled={busy} onClick={requestClose}>Volver a la página</Button>}
      {cancelLabel && !recovery && <Button variant="secondary" disabled={blocked} onClick={requestClose}>{cancelLabel}</Button>}
      {footer}
    </footer>}
  </Dialog>
}

export function Drawer(props: ModalProps) {
  return <Modal {...props} side />
}
