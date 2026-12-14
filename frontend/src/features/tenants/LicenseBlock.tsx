import { useEffect, useState } from 'react'
import { ShieldAlert } from 'lucide-react'
import { Link } from 'react-router'
import type { LicenseAccess, LicenseState } from '../access'
import { LogoutButton } from '../auth'
import { blockOfflineTenant } from '../offline'
import { Badge } from '../../shared/ui/Badge'
import { Button } from '../../shared/ui/Button'
import { DateText } from '../../shared/ui/DateText'
import { FormSection, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { Modal } from '../../shared/ui/Modal'
import { Notice } from '../../shared/ui/Notice'
import { Panel } from '../../shared/ui/Panel'

const labels: Record<LicenseState, string> = {
  current: 'Licencia vigente', expiring: 'Próximo vencimiento', expired: 'Licencia vencida',
  suspended: 'Licencia suspendida', scheduled: 'Licencia aún no iniciada', restricted: 'Licencia restringida',
}
const expiredMessage = 'Contacta al administrador de MediPOS para renovar tu licencia y continuar utilizando tu botica.'

export function LicenseBadge({ license }: { license: LicenseAccess }) {
  return <Badge tone={license.state === 'current' ? 'success' : 'error'}>{license.state === 'expiring'
    ? license.daysUntilExpiry === 1 ? 'Vence en 1 día' : `Vence en ${license.daysUntilExpiry} días`
    : labels[license.state]}</Badge>
}

export function LicenseExpiryNotice({ license }: { license?: LicenseAccess }) {
  if (license?.state !== 'expiring') return null
  const remaining = license.daysUntilExpiry === 1 ? '1 día' : `${license.daysUntilExpiry} días`
  return <Notice tone="error">Tu licencia vence en {remaining}. Contacta al administrador de MediPOS para renovarla.</Notice>
}

export function LicenseBlockDialog({ tenantId, license, tradingName, onClose }: {
  tenantId: string; license: LicenseAccess; tradingName?: string | null; onClose: () => void
}) {
  useEffect(() => { blockOfflineTenant(tenantId) }, [tenantId])
  const title = license.state === 'expired' ? 'Tu licencia ha vencido' : labels[license.state]
  const description = license.state === 'expired' ? expiredMessage : license.state === 'scheduled'
    ? 'Podrás acceder a tu botica cuando comience la vigencia de la licencia.'
    : 'Contacta al administrador de MediPOS para consultar el acceso a tu botica.'
  return <Modal open title={title} description={description} icon={ShieldAlert} onClose={onClose} size="sm" trackNavigation={false}
    footer={<><Link className="button primary" to="/seleccionar-botica?elegir=1" onClick={onClose}>Cambiar botica</Link><LogoutButton /></>}>
    <FormSection title="Licencia de la botica">
      <ReadOnlyFields entries={[
        ['Botica', tradingName ?? 'Botica seleccionada'],
        ['Estado', <LicenseBadge license={license} />],
        ...(license.state === 'scheduled' ? [['Inicio de vigencia', <DateText value={license.startsAt} />] as const] : []),
        ['Vencimiento', <DateText value={license.expiresAt} />],
      ]} />
    </FormSection>
  </Modal>
}

export function LicenseBlocked({ tenantId, license, tradingName }: { tenantId: string; license: LicenseAccess; tradingName?: string | null }) {
  const [open, setOpen] = useState(true)
  return <>
    <Panel className="state-block">
      <LicenseBadge license={license} />
      <h1>{tradingName ?? 'Botica seleccionada'}</h1>
      <Button variant="secondary" onClick={() => setOpen(true)}>Ver estado de la licencia</Button>
    </Panel>
    {open && <LicenseBlockDialog tenantId={tenantId} license={license} tradingName={tradingName} onClose={() => setOpen(false)} />}
  </>
}
