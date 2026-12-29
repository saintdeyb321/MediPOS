import type { ReactNode } from 'react'
import { ArrowLeftRight } from 'lucide-react'
import { DataSection } from '../../shared/ui/DataSection'
import { PageHeader } from '../../shared/ui/PageHeader'
import { FilterBar } from '../../shared/ui/PageToolbar'
import { SelectField } from '../../shared/ui/TextField'
import { equalId } from './api'
import type { TransferGroup } from './api'
import { TransferTabs } from './TransferTabs'

export function TransferDirectory({ cash, status, changeStatus, actions, feedback, footer, children }: {
  cash?: boolean; status: TransferGroup; changeStatus: (status: TransferGroup) => void
  actions: ReactNode; feedback: ReactNode; footer: ReactNode; children: ReactNode
}) {
  return <>
    <PageHeader icon={ArrowLeftRight} eyebrow="" title="Transferencias"
      action={<div className="transfer-directory-actions" aria-label={cash ? "Operaciones de efectivo" : "Operaciones de productos"}>{actions}</div>} />
    {feedback}
    <DataSection className="transfer-directory" density="compact" tabs={<TransferTabs cash={cash} />}
      toolbar={<FilterBar><SelectField label="Estado" value={status} onChange={event => changeStatus(event.target.value === "completed" ? "completed" : "pending")}>
        <option value="pending">Pendientes</option><option value="completed">Completadas</option>
      </SelectField></FilterBar>}
      footer={footer}>
      {children}
    </DataSection>
  </>
}

export function nextTransferAction(row: { status: string; sourceBranchId: string; destinationBranchId: string },
  branchId: string | null | undefined, canOperate: boolean, canReceive: boolean) {
  if (!canOperate) return '—'
  if (row.status === 'in_transit' && canReceive && (!branchId || equalId(row.destinationBranchId, branchId))) return 'Recibir'
  if (!branchId || equalId(row.sourceBranchId, branchId)) {
    if (row.status === 'requested') return 'Aprobar'
    if (row.status === 'approved') return 'Enviar'
  }
  return '—'
}
