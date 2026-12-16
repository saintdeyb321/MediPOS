import { useCallback, useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { AlertCircle, CheckCircle2, X } from 'lucide-react'
import { IconButton } from './Button'
import { ToastContext } from './toastContext'
import type { ToastTone } from './toastContext'

type Message = { tone: ToastTone; text: string }

export function ToastProvider({ children }: { children: ReactNode }) {
  const [message, setMessage] = useState<Message | null>(null)
  const [target, setTarget] = useState((): HTMLElement => document.body)
  const show = useCallback((tone: ToastTone, text: string) => {
    setMessage(previous => previous?.text === text && previous.tone === tone ? previous : { tone, text })
  }, [])
  const dismiss = useCallback(() => setMessage(null), [])
  useEffect(() => {
    const update = () => setTarget([...document.querySelectorAll<HTMLDialogElement>('dialog[open]')].at(-1) ?? document.body)
    update()
    if (!message) return
    const observer = new MutationObserver(update)
    observer.observe(document.body, { attributes: true, attributeFilter: ['open'], childList: true, subtree: true })
    return () => observer.disconnect()
  }, [message])
  return <ToastContext.Provider value={show}>{children}
    {createPortal(<Toast message={message} dismiss={dismiss} />, target)}
  </ToastContext.Provider>
}

function Toast({ message, dismiss }: { message: Message | null; dismiss: () => void }) {
  const [hover, setHover] = useState(false)
  const [focused, setFocused] = useState(false)
  const region = useRef<HTMLDivElement>(null)
  const timer = useRef<{ message: Message; remaining: number } | null>(null)
  useEffect(() => {
    const surface = region.current
    if (message && surface?.showPopover && !surface.matches(':popover-open')) surface.showPopover()
    if (!message && surface?.hidePopover && surface.matches(':popover-open')) surface.hidePopover()
  }, [message])
  useEffect(() => {
    if (!message) { timer.current = null; return }
    if (timer.current?.message !== message) timer.current = { message, remaining: message.tone === 'success' ? 3000 : 5000 }
    if (hover || focused) return
    const current = timer.current
    const start = performance.now()
    const handle = window.setTimeout(dismiss, current.remaining)
    return () => { window.clearTimeout(handle); current.remaining -= performance.now() - start }
  }, [message, hover, focused, dismiss])
  const Icon = message?.tone === 'success' ? CheckCircle2 : AlertCircle
  return <div className="toast-region" ref={region} popover={typeof HTMLElement.prototype.showPopover === 'function' ? 'manual' : undefined}
    onPointerEnter={() => setHover(true)} onPointerLeave={() => setHover(false)}
    onFocus={() => setFocused(true)} onBlur={event => { if (!event.currentTarget.contains(event.relatedTarget)) setFocused(false) }}>
    {message && <div className={`toast-surface toast-${message.tone}`}>
      <Icon size={19} aria-hidden="true" /><span role={message.tone === 'success' ? 'status' : 'alert'} aria-atomic="true">{message.text}</span>
      <IconButton label="Cerrar notificación" size="sm" onClick={() => { setFocused(false); setHover(false); dismiss() }}><X size={17} aria-hidden="true" /></IconButton>
    </div>}
  </div>
}
