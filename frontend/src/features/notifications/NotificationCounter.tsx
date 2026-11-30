import { useWorkspace } from '../access'
import { useNotificationCount } from './queries'

export function NotificationCounter() {
  const w = useWorkspace()
  const query = useNotificationCount(w.branchId)
  return query.data && !query.isError && !query.isFetching ? <small aria-label={`${query.data.literal} notificaciones no leídas en esta sucursal`}>{query.data.literal}</small> : null
}
