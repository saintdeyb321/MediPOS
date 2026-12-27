import { Clock4 } from 'lucide-react'
import { Link } from 'react-router'
import { DateText } from '../../shared/ui/DateText'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'
import { Button } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import type { AccessContext, Session } from './contracts'
import { useAlternativeTenant } from './useAccessDirectories'

const weekdays = { monday: 'Lun', tuesday: 'Mar', wednesday: 'Mié', thursday: 'Jue', friday: 'Vie', saturday: 'Sáb', sunday: 'Dom' }

export function OutsideSchedule({ context, branchName, session, retry, checking }: {
  context: AccessContext; branchName?: string; session?: Session | null; retry?: () => void; checking?: boolean
}) {
  const canSwitch = useAlternativeTenant(session?.userId === context.userId ? session : null, context.tenantId)
  const windows = context.workSchedule ?? []
  const groups = new Map<string, string[]>()
  for (const [day, label] of Object.entries(weekdays)) {
    const shifts = windows.filter(window => window.dayOfWeek === day).sort((left, right) => left.startTime.localeCompare(right.startTime))
      .map(window => window.startTime + '–' + window.endTime + (window.endsNextDay ? ' del día siguiente' : ''))
    if (!shifts.length) continue
    const times = shifts.join(' · ')
    const labels = groups.get(times) ?? []
    groups.set(times, [...labels, label])
  }
  return <Panel><div className="operation-body">
    <PageHeader title="Estás fuera de tu horario" icon={Clock4} description={[context.tradingName, context.branchName ?? branchName].filter(Boolean).join(' · ')} />
    {context.nextScheduleStartsAtUtc && <div><h2>Próximo ingreso</h2><p><DateText value={context.nextScheduleStartsAtUtc} /> · Hora de Lima</p></div>}
    {groups.size ? <DataTable label="Horario autorizado en Lima" density="compact">
      <thead><tr><th scope="col">Días</th><th scope="col">Turnos (Lima)</th></tr></thead>
      <tbody>{[...groups].map(([times, labels]) => <tr key={times}><th scope="row">{labels.join(', ')}</th>
        <td>{times.replace(/(:\d\d):00(?=–| |$)/g, '$1')}</td></tr>)}</tbody>
    </DataTable> : <p>Pide al propietario que confirme tu horario.</p>}
    <div className="operation-actions">
      {retry && <Button variant="secondary" pending={checking} onClick={retry}>Comprobar acceso</Button>}
      {canSwitch && <Link className="button secondary" to="/seleccionar-botica?elegir=1">Cambiar botica</Link>}
    </div>
  </div></Panel>
}
