import { useEffect, useId, useRef, useState } from 'react'
import { Bell } from 'lucide-react'
import { Link, useLocation } from 'react-router'
import { ApiErrorState, useWorkspace } from '../access'
import { Badge } from '../../shared/ui/Badge'
import { NotificationCounter } from './NotificationCounter'
import { notificationPriority, useNotifications } from './queries'
import '../../shared/styles/operations.css'

export function NotificationBell() {
  const w = useWorkspace()
  return <NotificationTray key={[w.session.userId, w.session.expiresAtUtc, w.access.membershipId, w.access.role, w.base].join('/')} />
}

function NotificationTray() {
  const w = useWorkspace()
  const { pathname } = useLocation()
  const [openedAt, setOpenedAt] = useState<string | null>(null)
  const open = openedAt === pathname
  const setOpen = (value: boolean) => setOpenedAt(value ? pathname : null)
  if (openedAt !== null && !open) setOpenedAt(null)
  const toggle = useRef<HTMLButtonElement>(null)
  const entry = useRef<HTMLAnchorElement>(null)
  const surface = useRef<HTMLDivElement>(null)
  const tray = useId()
  useEffect(() => {
    if (!open) return
    entry.current?.focus()
    function dismissOutside(event: PointerEvent) {
      if (surface.current?.contains(event.target as Node)) return
      if (surface.current?.contains(document.activeElement)) toggle.current?.focus()
      setOpenedAt(null)
    }
    document.addEventListener('pointerdown', dismissOutside)
    return () => document.removeEventListener('pointerdown', dismissOutside)
  }, [open])
  const notices = useNotifications(w.branchId, false, 0, open)

  return <div className="notification-bell" ref={surface} onBlur={event => {
    if (open && event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) setOpenedAt(null)
  }} onKeyDown={event => {
    if (event.key !== 'Escape' || !open) return
    event.stopPropagation()
    setOpen(false)
    toggle.current?.focus()
  }}>
    <button className="button quiet button-md" type="button" ref={toggle} aria-expanded={open} aria-controls={tray}
      onClick={() => setOpen(!open)}>
      <Bell size={18} aria-hidden="true" /><span className="notification-bell-label">Notificaciones recientes</span><NotificationCounter />
    </button>
    <section id={tray} className="notification-tray" aria-label="Avisos de esta sucursal" hidden={!open}>
      <h2>Avisos de esta sucursal</h2>
      {notices.isFetching && <p role="status">Consultando avisos…</p>}
      {notices.isError && <ApiErrorState error={notices.error} retry={() => void notices.refetch()} />}
      {notices.isSuccess && !notices.isFetching && (notices.data.rows.length === 0
        ? <p>No hay avisos en esta sucursal.</p>
        : <ul>{notices.data.rows.slice(0, 4).map(notice => {
          const priority = notificationPriority(notice)
          return <li key={notice.notificationId}><span>{notice.title}</span><Badge tone={priority.tone}>{priority.label}</Badge></li>
        })}</ul>)}
      <Link ref={entry} to={w.base + '/notificaciones'} onClick={() => setOpen(false)}>Ver notificaciones</Link>
    </section>
  </div>
}
