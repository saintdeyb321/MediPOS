import { expirationBand } from '../../shared/api/expiration'
import { useQuery } from '@tanstack/react-query'
import { useRuntime, useWorkspace } from '../access'
import { scopedKey } from '../../shared/api/contracts'
import { notificationStaleTime, notificationsApi, type NotificationDetails } from './api'

export function useNotificationCount(branchId: string) {
  const w = useWorkspace()
  const { http } = useRuntime()
  return useQuery({
    queryKey: scopedKey(w, 'notification-count', w.session.userId, w.session.expiresAtUtc, w.access.membershipId, w.access.role, branchId),
    queryFn: ({ signal }) => notificationsApi(http!).count(w, branchId, signal),
    enabled: Boolean(http),
    retry: false,
    staleTime: notificationStaleTime,
  })
}

export function useNotifications(branchId: string, onlyUnread: boolean, offset: number, enabled = true) {
  const w = useWorkspace()
  const { http } = useRuntime()
  return useQuery({
    queryKey: scopedKey(w, 'notifications', w.session.userId, w.session.expiresAtUtc, w.access.membershipId, w.access.role, branchId, onlyUnread, offset),
    queryFn: ({ signal }) => notificationsApi(http!).list(w, branchId, onlyUnread, offset, signal),
    enabled: enabled && Boolean(http),
    retry: false,
    staleTime: notificationStaleTime,
  })
}

export function notificationPriority(notification: NotificationDetails) {
  if (notification.resolvedAt) return { label: 'Resuelta', tone: 'neutral' } as const
  if (!notification.isCurrentlyActionable) return { label: 'Histórica', tone: 'neutral' } as const
  if (notification.type === 'branch_stock_critical') return { label: 'Detectada en el escaneo', tone: 'warning' } as const
  return expirationBand(notification.daysUntilExpiration) ?? { label: 'Advertencia', tone: 'warning' } as const
}
