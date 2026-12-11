import { useId, useRef, useState } from 'react'
import { Button } from '../../shared/ui/Button'
import { FormFooter, FormGrid, FormSection } from '../../shared/ui/FormLayout'
import { SelectField, TextField } from '../../shared/ui/TextField'
import type { OfficialCandidate, OfficialReview } from './officialCatalogApi'

type Props = { candidate: OfficialCandidate; categories: readonly { id: string; name: string; isActive: boolean }[]
  busy: boolean; review: (input: OfficialReview) => void }

export function OfficialCatalogReview({ candidate, categories, busy, review }: Props) {
  const form = useId()
  const [proposal, setProposal] = useState(candidate.proposal)
  const [components, setComponents] = useState(() => proposal.components.map((value, id) => ({ ...value, id })))
  const nextComponent = useRef(components.length)
  const [reason, setReason] = useState('')
  const [action, setAction] = useState<OfficialReview['action']>('save_correction')
  const [resolution, setResolution] = useState('unresolved')
  const exactMatches = candidate.duplicateEvidence.filter(item => item.kind === 'exact')
  const corrected = action === 'save_correction'
  const knownComponent = components.map(row => ({ ingredient: row.ingredient.trim(), strength: row.strength.trim() }))
  const validComponents = proposal.productType !== 'medicine' || knownComponent.length > 0 && knownComponent.length <= 32 &&
    knownComponent.every(row => row.ingredient && row.strength)
  return <form id={form} aria-label="Revisión de registro oficial" onSubmit={event => {
    event.preventDefault()
    if (busy || !reason.trim() || corrected && !validComponents) return
    const report: OfficialReview = { expectedVersion: candidate.version, action, reason: reason.trim() }
    if (corrected) report.correctedProposal = { ...proposal, components: proposal.productType === 'medicine'
      ? knownComponent : [] }
    if (action === 'approve') {
      report.duplicateResolution = resolution === 'unresolved' || resolution === 'distinct' ? resolution : 'link_existing'
      if (report.duplicateResolution === 'link_existing') report.existingGlobalProductId = resolution
    }
    review(report)
  }}>
    <fieldset disabled={busy}><legend>Revisión de la versión {candidate.version}</legend>
      <SelectField label="Decisión" value={action} onChange={event => setAction(event.target.value as OfficialReview['action'])}>
        <option value="save_correction">Guardar corrección</option>
        <option value="request_correction">Pedir corrección</option>
        <option value="reject">Rechazar</option>
        <option value="approve" disabled={candidate.errors.length > 0 || candidate.status === 'approved'}>Aprobar versión revisada</option>
      </SelectField>
      {corrected && <>
        <FormSection title="Datos de la referencia" columns={2}>
          <TextField label="Nombre documentado" value={proposal.name} onChange={e => setProposal({ ...proposal, name: e.target.value })} required maxLength={256} />
          <TextField label="Marca o laboratorio documentado" value={proposal.laboratory} onChange={e => setProposal({ ...proposal, laboratory: e.target.value })} required maxLength={200} />
          <TextField label="Identidad en la fuente" value={proposal.officialIdentity ?? ''} onChange={e => setProposal({ ...proposal, officialIdentity: e.target.value || null })} required maxLength={256} />
          <TextField label="Presentación documentada" value={proposal.presentation} onChange={e => setProposal({ ...proposal, presentation: e.target.value })} required maxLength={1024} />
          {proposal.productType === 'medicine' && <>
            <TextField label="Registro documentado" value={proposal.registration ?? ''} onChange={e => setProposal({ ...proposal, registration: e.target.value || null })} maxLength={128} />
            <TextField label="Forma farmacéutica" value={proposal.dosageForm} onChange={e => setProposal({ ...proposal, dosageForm: e.target.value })} required maxLength={128} />
            <TextField label="Vía documentada" value={proposal.route ?? ''} onChange={e => setProposal({ ...proposal, route: e.target.value || null })} maxLength={128} />
          </>}
          <SelectField label="Categoría" value={proposal.categoryId ?? ''} required onChange={e => setProposal({ ...proposal, categoryId: e.target.value || null })}>
            <option value="">Seleccionar</option>{categories.filter(item => item.isActive).map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
          </SelectField>
        </FormSection>
        {proposal.productType === 'medicine' && <FormSection title="Principios activos">
          {components.map((component, index) => <fieldset key={component.id}>
            <legend>Principio activo {index + 1}</legend>
            <FormGrid>
              <TextField label="Ingrediente documentado" required maxLength={200} value={component.ingredient} onChange={event => {
                const ingredient = event.target.value
                setComponents(current => current.map(row => row.id === component.id ? { ...row, ingredient } : row))
              }} />
              <TextField label="Concentración documentada" required maxLength={128} value={component.strength} onChange={event => {
                const strength = event.target.value
                setComponents(current => current.map(row => row.id === component.id ? { ...row, strength } : row))
              }} />
            </FormGrid>
            <Button variant="quiet" aria-label={`Quitar principio activo ${index + 1}`}
              onClick={() => setComponents(current => current.filter(row => row.id !== component.id))}>Quitar</Button>
          </fieldset>)}
          {!components.length && <p>Agrega al menos un principio activo documentado.</p>}
          <Button variant="secondary" disabled={components.length >= 32} onClick={() => {
            const id = nextComponent.current++
            setComponents(current => [...current, { id, ingredient: '', strength: '' }])
          }}>Añadir principio activo</Button>
        </FormSection>}
        <label><input type="checkbox" checked={proposal.identityVerified} onChange={e => setProposal({ ...proposal, identityVerified: e.target.checked })} /> Verifiqué la identidad en la fuente aprobada.</label>
        {proposal.productType === 'medicine' && <label><input type="checkbox" checked={proposal.clinicalDataVerified} onChange={e => setProposal({ ...proposal, clinicalDataVerified: e.target.checked })} /> Verifiqué los datos farmacéuticos en la documentación.</label>}
      </>}
      {action === 'approve' && candidate.duplicateEvidence.length > 0 && <SelectField label="Resolución de coincidencias" value={resolution} onChange={event => setResolution(event.target.value)}>
        <option value="unresolved">Dejar pendiente</option><option value="distinct">Registro distinto</option>
        {exactMatches.map(item => <option key={item.globalProductId} value={item.globalProductId}>Vincular a {item.name}</option>)}
      </SelectField>}
      <TextField label="Motivo de la decisión" value={reason} onChange={e => setReason(e.target.value)} required maxLength={2048} />
    </fieldset>
    <FormFooter docked><Button form={form} type="submit" pending={busy} disabled={!reason.trim() || corrected && !validComponents ||
      action === 'approve' && candidate.duplicateEvidence.length > 0 && resolution === 'unresolved'}>Registrar decisión</Button></FormFooter>
  </form>
}
