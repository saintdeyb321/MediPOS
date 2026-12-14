import { Clock4 } from 'lucide-react'
import { Link } from 'react-router'
import { DateText } from '../../shared/ui/DateText'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Panel } from '../../shared/ui/Panel'
import type { AccessContext } from './contracts'

const weekdays: Record<string, string> = { monday: 'Lunes', tuesday: 'Martes', wednesday: 'Miércoles', thursday: 'Jueves', friday: 'Viernes', saturday: 'Sábado', sunday: 'Domingo' }

export function OutsideSchedule({ context, branchName }: { context: AccessContext; branchName?: string }) {
  return <Panel><div className="operation-body">
    <PageHeader title="Estás fuera de tu horario" icon={Clock4} description={[context.tradingName, branchName].filter(Boolean).join(' · ')} />
    <p>Podrás ingresar cuando comience tu turno autorizado.</p>
    {context.nextScheduleStartsAtUtc && <p><strong>Próximo ingreso</strong> <DateText value={context.nextScheduleStartsAtUtc} /></p>}
    <h2>Horario autorizado en Lima</h2>
    {context.workSchedule?.length ? <ul>{context.workSchedule.map(window => <li key={window.dayOfWeek + window.startTime}>
      {weekdays[window.dayOfWeek]} · {window.startTime.slice(0, 5)} a {window.endTime.slice(0, 5)}{window.endsNextDay ? ' del día siguiente' : ''}
    </li>)}</ul> : <p>Pide al propietario que confirme tu horario.</p>}
    <Link className="button secondary" to="/seleccionar-botica?elegir=1">Cambiar botica</Link>
  </div></Panel>
}
