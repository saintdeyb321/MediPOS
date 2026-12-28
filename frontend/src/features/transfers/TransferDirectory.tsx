import type { ReactNode } from 'react'
import { ArrowLeftRight } from 'lucide-react'
import { DataSection } from '../../shared/ui/DataSection'
import { PageHeader } from '../../shared/ui/PageHeader'
import { FilterBar } from '../../shared/ui/PageToolbar'
import { SelectField } from '../../shared/ui/TextField'
import { TransferTabs } from './TransferTabs'

export function TransferDirectory({ cash, status, options, changeStatus, actions, queues, feedback, footer, children }: {
  cash?: boolean; status: string; options: ReactNode; changeStatus: (status: string) => void
  actions: ReactNode; queues?: ReactNode; feedback: ReactNode; footer: ReactNode; children: ReactNode
}) {
  return <>
    <PageHeader icon={ArrowLeftRight} eyebrow="" title="Transferencias"
      action={<div className="operation-actions">{actions}</div>} />
    {feedback}
    <DataSection className="transfer-directory" density="compact" tabs={<TransferTabs cash={cash} />}
      toolbar={<FilterBar><SelectField label="Estado" value={status} onChange={event => changeStatus(event.target.value)}>
        <option value="">Todos</option>{options}
      </SelectField>{queues}</FilterBar>}
      footer={footer}>
      {children}
    </DataSection>
  </>
}
