import { Menu } from 'lucide-react'
import type { TenantWorkspace } from '../../features/access'
import { NotificationBell } from '../../features/notifications'
import { IconButton } from '../../shared/ui/Button'

export function WorkspaceHeader({ workspace: w, ready, openMenu }: { workspace: TenantWorkspace; ready: boolean; openMenu: () => void }) {
  return (
    <header className="workspace-header">
      <div className="header-location">
        <IconButton className="mobile-menu-toggle" label="Abrir navegación" aria-haspopup="dialog" onClick={openMenu}><Menu /></IconButton>
        <span className="header-context">{w.tenantName}<span aria-hidden="true"> / </span><strong>{w.branch?.name ?? (ready ? 'Vista global' : 'Verificando acceso')}</strong></span>
      </div>
      {ready && w.branch && <NotificationBell />}
    </header>
  )
}
