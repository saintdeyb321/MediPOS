import { useState } from 'react'
import { Button } from '../../shared/ui/Button'
import { ConfirmDialog } from '../../shared/ui/ConfirmDialog'
import { Notice } from '../../shared/ui/Notice'
import { SelectField, TextField } from '../../shared/ui/TextField'
import type { OfficialCandidate, OfficialRefreshDecision, OfficialRefreshTarget } from './officialCatalogApi'

const blockMessages: Record<string, string> = {
  'official_catalog.refresh_source_order_unverified': 'Falta acreditar la fecha oficial de una de las versiones.',
  'official_catalog.refresh_source_version_stale': 'Ya existe una versión oficial posterior.',
  'official_catalog.refresh_source_version_conflict': 'Las versiones oficiales no se pueden ordenar con la evidencia disponible.',
  'official_catalog.source_checksum_unapproved': 'La versión y su fuente ya no están aprobadas para este cambio.',
}
type Props = {
  target: OfficialRefreshTarget; candidate: OfficialCandidate; canReview: boolean; canPublish: boolean; busy: boolean
  categories: readonly { id: string; name: string }[]
  decide: (decision: 'prepare' | 'apply' | OfficialRefreshDecision) => void
}

export function OfficialRefreshControls({ target, candidate, canReview, canPublish, busy, categories, decide }: Props) {
  const [reason, setReason] = useState('')
  const [action, setAction] = useState<OfficialRefreshDecision['action']>('approve')
  const [confirm, setConfirm] = useState(false)
  const current = target.refresh
  const verified = candidate.errors.length === 0 && candidate.proposal.identityVerified &&
    (candidate.proposal.productType !== 'medicine' || candidate.proposal.clinicalDataVerified)
  const reviewable = current && ['pending_review', 'requires_review'].includes(current.status)
  const canApprove = Boolean(current?.proposed && ['unchanged', 'metadata_changed'].includes(current.changeClassification))
  const category = (id: string | null) => categories.find(item => item.id === id)?.name ?? 'Sin categoría visible'
  return <section className="operation-body" aria-label="Actualizar referencia existente">
    <h4>Actualizar referencia existente</h4>
    {target.blockCode ? <Notice tone="warning">{blockMessages[target.blockCode] ?? 'El servidor no admite la actualización de esta versión.'}</Notice> :
      !current ? canReview && <Button variant="secondary" disabled={busy} onClick={() => decide('prepare')}>Preparar actualización</Button> :
      <>
        <p>Versión de origen {current.sourceVersion} · revisión {current.version}</p>
        {current.status === 'applied' && <Notice>La actualización ya está publicada.</Notice>}
        {current.status === 'kept_previous' && <Notice>Se conservó la versión anterior.</Notice>}
        {current.status === 'approved' && <Notice>Actualización aprobada y pendiente de aplicar.</Notice>}
        {current.proposed && <dl className="data-summary">
          <div><dt>Referencia actual</dt><dd>{current.previous.name} · {current.previous.laboratory} · {category(current.previous.categoryId)}</dd></div>
          <div><dt>Referencia propuesta</dt><dd>{current.proposed.name} · {current.proposed.laboratory} · {category(current.proposed.categoryId)}</dd></div>
        </dl>}
        {reviewable && !canApprove && <Notice tone="warning">La revisión actual requiere confirmar los datos documentados. Solo se pueden aprobar cambios que preservan la identidad y la composición.</Notice>}
        {reviewable && canReview && <form className="operation-body" onSubmit={event => {
          event.preventDefault()
          if (busy || !reason.trim() || action === 'approve' && !canApprove || action === 'save_correction' && !verified) return
          decide({ action, reason: reason.trim(), ...(action === 'save_correction' ? { correctedProposal: candidate.proposal } : {}) })
        }}>
          <SelectField label="Decisión sobre la actualización" value={action} disabled={busy}
            onChange={event => setAction(event.target.value as OfficialRefreshDecision['action'])}>
            <option value="approve" disabled={!canApprove}>Aprobar la revisión</option>
            <option value="save_correction" disabled={!verified}>Usar corrección documentada del candidato</option>
            <option value="keep_previous">Conservar la referencia actual</option>
          </SelectField>
          <TextField label="Motivo de la decisión" value={reason} onChange={event => setReason(event.target.value)} maxLength={512} required disabled={busy} />
          <Button type="submit" disabled={busy || !reason.trim() || action === 'approve' && !canApprove || action === 'save_correction' && !verified}>
            Registrar revisión
          </Button>
        </form>}
        {canPublish && current.status === 'approved' && current.approvedVersion !== null &&
          <Button disabled={busy} onClick={() => setConfirm(true)}>Aplicar actualización aprobada</Button>}
        <ConfirmDialog open={confirm} title="Aplicar actualización aprobada" confirmLabel="Aplicar actualización"
          disabled={busy} onClose={() => setConfirm(false)} onConfirm={() => { setConfirm(false); decide('apply') }}>
          <p>Referencia {current.proposed?.name ?? current.previous.name}, versión oficial {current.sourceVersion}.</p>
        </ConfirmDialog>
      </>}
  </section>
}
