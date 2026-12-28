import { useNavigationProtection } from './NavigationProtection'
import { useEffect, useId, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { PanelTop, X } from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import { Button, IconButton } from './Button'
import { Dialog } from './Dialog'
import { DialogActions } from './dialogActions'

export interface ModalProps {
  open: boolean
  title: string
  description?: string
  children: ReactNode
  footer?: ReactNode
  headingActions?: ReactNode
  progress?: ReactNode
  dockedActions?: boolean
  cancelLabel?: string
  onClose: () => void
  dismissOnEscape?: boolean
  busy?: boolean
  recovery?: boolean
  // Hide only: retain the original request, form state and persistent recovery marker.
  onRecoveryClose?: () => void
  wide?: boolean
  size?: 'sm' | 'md' | 'lg' | 'editor'
  icon?: LucideIcon
  trackNavigation?: boolean
  compactFeedback?: boolean
}

// Children remain mounted: closing a surface must not discard an operation's hook,
// identity or reconciliation state. The feature owns those states and resets them.
export function Modal({ open, title, description, children, footer, headingActions, progress, dockedActions = false, cancelLabel = dockedActions ? 'Cancelar' : undefined,
  onClose, onRecoveryClose, dismissOnEscape = false, busy = false, recovery = false, wide = false, size = wide ? 'lg' : 'md', icon: Icon = PanelTop,
  trackNavigation = true, compactFeedback = false, side = false }: ModalProps & { side?: boolean }) {
  useNavigationProtection({ busy: trackNavigation && open && busy, pending: trackNavigation && open && recovery })
  const dialog = useRef<HTMLDialogElement>(null)
  const heading = useRef<HTMLHeadingElement>(null)
  const trigger = useRef<HTMLElement | null>(null)
  const wasBusy = useRef(busy)
  const [actions, setActions] = useState<HTMLDivElement | null>(null)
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
    const alert = Array.from(dialog.current?.querySelectorAll<HTMLElement>('[role="alert"]') ?? []).find(element => element.closest('dialog') === dialog.current && element.getClientRects().length && !element.closest('[inert]'))
    if (alert) { alert.setAttribute('tabindex', '-1'); alert.focus({ preventScroll: true }) }
  }, [busy, open])
  function requestClose() {
    if (blocked) return
    if (recovery) onRecoveryClose?.()
    else onClose()
  }
  return <Dialog dialogRef={dialog} label={title} labelledBy={titleId} describedBy={description ? descriptionId : undefined} onCancel={dismissOnEscape ? requestClose : undefined} className={`task-dialog task-dialog-${size}${side ? ' task-drawer' : ''}`}>
    <header className="task-dialog-heading">
      <Icon className="task-dialog-icon" size={20} aria-hidden="true" />
      <div><h2 id={titleId} ref={heading} tabIndex={-1}>{title}</h2>
        {description && <p id={descriptionId}>{description}</p>}</div>
      <div className="task-dialog-heading-actions">{headingActions}
        <IconButton label={recovery && onRecoveryClose ? `Volver a la página conservando ${title}` : `Cerrar ${title}`} disabled={blocked} onClick={requestClose}><X size={20} /></IconButton>
      </div>
    </header>
    {progress && <div className="task-dialog-progress">{progress}</div>}
    <div className="task-dialog-body">
      <DialogActions.Provider value={dockedActions ? actions : undefined}>
        <div className="task-dialog-content">{children}</div>
      </DialogActions.Provider>
    </div>
    {(footer || dockedActions || cancelLabel || busy || recovery) && <footer className="task-dialog-footer">
      {(busy || recovery) && <p className={compactFeedback ? 'sr-only' : 'task-dialog-lock'} role="status">{busy ? 'Petición en curso. Espera a que termine antes de salir.' : onRecoveryClose ? 'Resultado pendiente de conciliación. Volver a la página conserva la operación y no permite repetirla.' : 'Resultado pendiente de conciliación. Consulta la operación original antes de continuar.'}</p>}
      <div className="form-actions">
        {footer}
        {dockedActions && <div className="task-dialog-actions" ref={setActions} />}
        {recovery && onRecoveryClose && <Button variant="secondary" disabled={busy} onClick={requestClose}>Volver a la página</Button>}
        {cancelLabel && !recovery && <Button variant="secondary" disabled={blocked} onClick={requestClose}>{cancelLabel}</Button>}
      </div>
    </footer>}
  </Dialog>
}

export function Drawer(props: ModalProps) {
  return <Modal {...props} side />
}
