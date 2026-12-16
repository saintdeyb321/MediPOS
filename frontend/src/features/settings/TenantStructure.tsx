import { useEffect, useState } from 'react'
import type { ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, Navigate, useLocation, useSearchParams } from 'react-router'
import { ArrowRight, Building2, MapPin, Pencil, Plus, Settings2 } from 'lucide-react'
import { accessMessage, ApiErrorState, branchDirectoryKey, errorMessage, sessionAudience, useBranchDirectory, useRuntime, verifiedAccess } from '../access'
import type { AccessContext, Session } from '../access'
import { ApiError } from '../../shared/api/http'
import { Badge } from '../../shared/ui/Badge'
import { Button, IconButton } from '../../shared/ui/Button'
import { SelectField, SmartSearch, TextField } from '../../shared/ui/TextField'
import { RucField } from '../../shared/ui/IdentityFields'
import { isRuc, validLegalName, validRuc } from '../../shared/ui/identityInput'
import { DataTable } from '../../shared/ui/DataTable'
import { Panel } from '../../shared/ui/Panel'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { Notice } from '../../shared/ui/Notice'
import { Modal } from '../../shared/ui/Modal'
import { DateText } from '../../shared/ui/DateText'
import { FormFooter, FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { licenseExpired, licenseLabel } from '../../shared/ui/licenseLabel'
import { LoadingState } from '../../shared/ui/States'
import { SectionTabs } from '../../shared/ui/SectionTabs'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { useToast } from '../../shared/ui/toastContext'
import { settingsApi } from './api'
import type { BranchDetails, LegalEntity, ManagedBranch } from './api'
import { useSettingsCreation } from './useSettingsCreation'
import type { StructureRecord } from './useSettingsCreation'
import './structure.css'

const settingsSections = [{ id: 'fiscal', label: 'Datos fiscales' }, { id: 'sucursales', label: 'Sucursales' }, { id: 'plan', label: 'Licencia' }] as const

export function TenantStructure({ access, session, tenantName, workspaceBase, planActions }: {
  access: AccessContext; session: Session; tenantName?: string; workspaceBase?: string; planActions?: ReactNode
}) {
  const { tenantId, membershipId } = access
  const { hash } = useLocation()
  const [params, setParams] = useSearchParams()
  const requestedSection = params.get('seccion') ?? hash.slice(1)
  const section = requestedSection === 'sucursales' || requestedSection === 'plan' || requestedSection === 'fiscal'
    ? requestedSection : workspaceBase ? 'fiscal' : 'sucursales'
  const { http, service } = useRuntime()
  const scope = { tenantId }
  const root = `/boticas/${tenantId}/sucursales`
  const client = useQueryClient()
  const keys = ['tenant', tenantId, 'administration', ...sessionAudience(session) ?? [], membershipId] as const
  const branchKey = branchDirectoryKey(tenantId, session)
  const [offset, setOffset] = useState(0)
  const [legalName, setLegalName] = useState('')
  const [ruc, setRuc] = useState('')
  const [fiscalBranches, setFiscalBranches] = useState<string[]>([])
  const [name, setName] = useState('')
  const [chosen, setChosen] = useState<LegalEntity | null>(null)
  const [newEntity, setNewEntity] = useState(false)
  const [task, setTask] = useState<'legal' | 'branch' | null>(null)
  const [entry, setEntry] = useState<BranchDetails | null>(null)
  const [notice, setNotice] = useState('')
  const [reviewed, setReviewed] = useState(false)
  const [observedRows, setObservedRows] = useState<StructureRecord[] | null>(null)
  const [candidateId, setCandidateId] = useState('')
  const [maintenance, setMaintenance] = useState<{ kind: 'legal'; row: LegalEntity; name: string; ruc: string } |
    { kind: 'hub'; id: string; name: string } | { kind: 'branch'; row: ManagedBranch; name: string; active: boolean } | null>(null)
  const [branchSearch, setBranchSearch] = useState('')
  const [showInactive, setShowInactive] = useState(false)
  const [maintenanceError, setMaintenanceError] = useState<unknown>(null)
  const [maintenanceBusy, setMaintenanceBusy] = useState(false)
  const [maintenanceUnknown, setMaintenanceUnknown] = useState(false)
  useNavigationProtection({ busy: maintenanceBusy, pending: maintenanceUnknown })
  const api = http ? settingsApi(http) : null

  const branches = useBranchDirectory(api ? tenantId : '', session)
  const first = !workspaceBase && branches.isSuccess && !branches.data?.length && !entry
  const administration = useQuery({ queryKey: [...keys, 'branches'], queryFn: ({ signal }) => api!.branchAdministration(scope, signal),
    enabled: Boolean(api && branches.isSuccess && !first && access.role === 'owner'), refetchOnMount: 'always', refetchOnReconnect: 'always' })
  const branchRows = administration.data ?? branches.data?.map(row => ({ ...row, isActive: true, revision: 0 })) ?? []
  const visibleBranches = branchRows.filter(row => (showInactive || row.isActive !== false) &&
    row.name.toLocaleLowerCase('es-PE').includes(branchSearch.trim().toLocaleLowerCase('es-PE')))
  const write = useSettingsCreation(scope, session.userId, membershipId)
  const toast = useToast()
  useEffect(() => {
    if (write.error && !write.pending) toast('error', errorMessage(write.error) ?? 'No pudimos completar el alta.')
  }, [toast, write.error, write.pending])
  const license = useQuery({ queryKey: [...keys, 'license'], queryFn: ({ signal }) => api!.license(scope, signal), enabled: Boolean(api), retry: false })
  const legalKey = [...keys, 'legal', offset]
  const legal = useQuery({ queryKey: legalKey, queryFn: ({ signal }) => api!.legal(scope, offset, signal),
    enabled: Boolean(api && (workspaceBase || branches.isSuccess || write.pending?.kind === 'legal')), retry: false })
  const expired = license.isSuccess && licenseExpired(license.data.expiresAt, access.evaluatedAtUtc)
  const canUseLicense = license.isSuccess && !expired && ['trial', 'active', 'grace'].includes(license.data.status)
  const atLimit = license.isSuccess && branchRows.length >= license.data.maxBranches
  const locked = write.locked || Boolean(entry) || maintenanceBusy || maintenanceUnknown || !canUseLicense || access.role !== 'owner' || !access.membershipIsActive
  const entities = legal.data ?? []
  const selected = entities.find(item => item.id === write.entityId) ?? chosen ??
    (legal.isSuccess && offset === 0 && entities.length === 1 ? entities[0] : undefined)
  const createsLegal = first && !write.entityId && (newEntity || legal.isSuccess && offset === 0 && !entities.length && !selected)
  const needsFiscal = legal.isSuccess && offset === 0 && !entities.length && !selected
  const canCreate = !locked && !atLimit && (first || administration.isSuccess) && branches.isSuccess && legal.isSuccess && !legal.isFetching && !branches.isFetching
  const validLegal = validLegalName(legalName) && validRuc(ruc)
  const entering = useQuery({
    queryKey: [...keys, 'new-branch-access', entry?.id],
    queryFn: ({ signal }) => service.access(tenantId, entry!.id, signal),
    enabled: Boolean(entry && !write.busy) && !write.pending, staleTime: 0, retry: false,
    refetchOnWindowFocus: false,
  })
  const entered = entry && verifiedAccess(entering.data, session, tenantId, entry.id)

  const showManagement = !first && Boolean(workspaceBase || branches.isSuccess)

  function closeMaintenance() { setMaintenance(null); setMaintenanceError(null) }
  async function saveMaintenance(verify = false) {
    if (!api || !maintenance || maintenanceBusy || !verify && locked) return
    setMaintenanceBusy(true); setMaintenanceError(null); setNotice('')
    const legalUpdate = maintenance.kind === 'legal'
    const branchUpdate = maintenance.kind === 'branch'
    try {
      if (verify) {
        const observed = legalUpdate
          ? (await legal.refetch()).data?.find(row => row.id === maintenance.row.id && row.legalName === maintenance.name.trim() && row.ruc === maintenance.ruc.trim())
          : branchUpdate ? (await administration.refetch()).data?.find(row => row.id === maintenance.row.id && row.name === maintenance.name.trim() &&
            row.isActive === maintenance.active && row.revision === maintenance.row.revision + 1)
          : (await branches.refetch()).data?.find(row => row.id === maintenance.id && row.isMainHub)
        if (!observed) { setNotice('La consulta todavía no confirma el cambio solicitado.'); return }
      } else if (legalUpdate) await api.correctLegal(scope, maintenance.row, maintenance.name.trim(), maintenance.ruc.trim(),
        [...new Set([...branchRows.filter(branch => branch.legalEntityId === maintenance.row.id).map(branch => branch.id), ...fiscalBranches])])
      else if (branchUpdate) await api.maintainBranch(scope, maintenance.row, maintenance.name.trim(), maintenance.active)
      else await api.mainHub(scope, maintenance.id)
      setMaintenanceUnknown(false); closeMaintenance()
      toast('success', legalUpdate ? 'Datos fiscales actualizados.' : branchUpdate ? 'Sucursal actualizada.' : 'Sede principal actualizada.')
      await client.invalidateQueries({ queryKey: legalUpdate ? [...keys, 'legal'] : ['tenant', tenantId] })
    } catch (error) {
      if (error instanceof ApiError && error.outcomeUnknown) { setMaintenanceError(error); setMaintenanceUnknown(true) }
      else {
        if (error instanceof ApiError && error.code === 'branch.changed') void client.invalidateQueries({ queryKey: [...keys, 'branches'] })
        toast('error', errorMessage(error) ?? 'No pudimos guardar los cambios.')
      }
    } finally { setMaintenanceBusy(false) }
  }

  function clearForm() { setLegalName(''); setRuc(''); setFiscalBranches([]); setName(''); setChosen(null); setNewEntity(false); setTask(null) }
  async function saved(row: StructureRecord, continueWithBranch: boolean, enterAfter = continueWithBranch) {
    if ('legalName' in row) {
      toast('success', continueWithBranch ? 'Datos del negocio guardados. Falta crear tu sucursal.' : 'Datos guardados.')
      if (continueWithBranch) {
        setChosen(row)
        setLegalName('')
        setRuc('')
        setNewEntity(false)
      } else clearForm()
      await client.cancelQueries({ queryKey: [...keys, 'legal'] })
      client.setQueryData<LegalEntity[]>([...keys, 'legal', 0], old => old && old.length < 20 && !old.some(item => item.id === row.id) ? [...old, row] : old)
    } else {
      toast('success', 'Sucursal creada.')
      clearForm()
      if (enterAfter) setEntry(row)
      await client.cancelQueries({ queryKey: branchKey })
      client.setQueryData<BranchDetails[]>(branchKey, old => old?.some(item => item.id === row.id) ? old : [...(old ?? []), row])
      await client.invalidateQueries({ queryKey: [...keys, 'branches'] })
    }
    setReviewed(false)
    setObservedRows(null)
    setCandidateId('')
  }
  function submit(onboarding: boolean, kind: 'legal' | 'branch') {
    if (locked || !api || kind === 'branch' && (!canCreate || (needsFiscal ? !validLegal : !selected) || !name.trim()) || kind === 'legal' && !validLegal) return
    const nextBranchName = (onboarding || task === 'branch') && kind === 'legal' ? name.trim() : undefined
    if ((onboarding || task === 'branch') && (!canCreate || !name.trim())) return
    const input = kind === 'legal' ? { legalName: legalName.trim(), ruc: ruc.trim(), ...(fiscalBranches.length && { branchIds: fiscalBranches }) } : { legalEntityId: selected!.id, name: name.trim() }
    setNotice('')
    void write.run(input, {
      firstBranchName: nextBranchName,
      before: async signal => {
        await client.cancelQueries({ queryKey: kind === 'legal' ? [...keys, 'legal'] : branchKey })
        // A second tab can still hold an older “zero branches” view after the first tab releases the lock.
        if (onboarding) {
          const currentBranches = await service.branches(tenantId, signal)
          signal.throwIfAborted()
          client.setQueryData(branchKey, currentBranches)
          if (currentBranches.length) throw new ApiError(409, 'client.structure_changed')
        }
        if (nextBranchName && !newEntity) {
          const currentEntities = await api.legal(scope, 0, signal)
          signal.throwIfAborted()
          client.setQueryData([...keys, 'legal', 0], currentEntities)
          if (currentEntities.length) throw new ApiError(409, 'client.structure_changed')
        }
      },
      saved: row => saved(row, onboarding || Boolean(nextBranchName), onboarding),
    })
  }

  const eligible = (observedRows ?? []).filter(row => !write.pending?.legalEntityId || 'legalEntityId' in row && row.legalEntityId === write.pending.legalEntityId)
  const candidate = eligible.find(row => row.id === (write.pending?.acknowledgedId ?? candidateId))
  const recovery = write.pending && !write.busy && <Panel className="structure-recovery"><div className="operation-body">
    <h2>{write.pending.acknowledgedId ? 'Revisa el registro original' : 'No pudimos confirmar si se guardó'}</h2>
    <p>Revisa el resultado antes de volver a intentar. Comprueba el registro original y la fecha.</p>
    <Button data-recovery-focus variant="secondary" disabled={write.busy} onClick={() => {
      setObservedRows(null)
      setReviewed(false)
      void (write.pending?.kind === 'legal' ? legal.refetch() : branches.refetch()).then(result => setObservedRows(result.isSuccess ? result.data : null))
    }}>Consultar resultado</Button>
    {observedRows && !write.pending.acknowledgedId && <label>Registro que quieres verificar
      <select value={candidateId} onChange={event => { setCandidateId(event.target.value); setReviewed(false) }}>
        <option value="">Elige el registro original</option>
        {eligible.map(row => <option key={row.id} value={row.id}>{'legalName' in row ? row.legalName + ' · ' + row.ruc : row.name}</option>)}
      </select>
    </label>}
    {candidate && <>
      <p>Registro encontrado. {'legalName' in candidate ? candidate.legalName + ' · ' + candidate.ruc : candidate.name} · <DateText value={candidate.createdAt} /></p>
      <label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué que este es el registro de la solicitud original y que el envío terminó.</label>
      <Button disabled={!reviewed || write.busy || write.denied} onClick={() => void write.reconcile(candidate, !workspaceBase, row => saved(row, !workspaceBase))}>Confirmar resultado revisado</Button>
    </>}
  </div></Panel>
  const legalFields = <FormGrid>
    <TextField label="Razón social" hint="Nombre con el que estás registrado en SUNAT." required value={legalName} disabled={locked} onChange={e => setLegalName(e.target.value)} />
    <RucField label="RUC" required value={ruc} disabled={locked} onChange={e => setRuc(e.target.value)}
      error={isRuc(ruc) && !validRuc(ruc) ? 'Verifica el dígito de control del RUC.' : undefined} />
  </FormGrid>
  function fiscalBranchFields(entityId?: string) {
    if (!branches.isSuccess || !branchRows.length) return null
    return <fieldset><legend>Sucursales</legend>
      {branchRows.map(branch => {
        const assigned = branch.legalEntityId === entityId
        return <label className="form-choice" key={branch.id}><input type="checkbox" checked={assigned || fiscalBranches.includes(branch.id)}
          disabled={assigned || maintenanceBusy || maintenanceUnknown || write.busy || Boolean(write.pending)}
          onChange={event => setFiscalBranches(event.target.checked ? [...fiscalBranches, branch.id] : fiscalBranches.filter(id => id !== branch.id))} />
          {branch.name}{assigned ? ' · vinculada' : ' · tiene otro RUC'}</label>
      })}
      <p className="form-support">Las sucursales con otro RUC requieren una reasignación fiscal separada.</p>
    </fieldset>
  }
  const branchField = <TextField label="Nombre de la sucursal" placeholder={first ? 'Ej. Sede principal' : undefined} autoComplete="off" required value={name} disabled={locked || atLimit} onChange={e => setName(e.target.value)} />
  const entityPager = (offset > 0 || entities.length === 20) && <PageControls offset={offset} count={entities.length}
    busy={write.busy || legal.isFetching} change={value => { setOffset(value); setReviewed(false); setObservedRows(null); setCandidateId('') }} />
  const entitySelect = <label>Datos fiscales de esta sucursal
    <select value={selected?.id ?? ''} disabled={locked || !legal.isSuccess || legal.isFetching || first && Boolean(write.entityId)}
      onChange={e => setChosen(entities.find(row => row.id === e.target.value) ?? null)}>
      <option value="">Elige la razón social de esta sucursal</option>
      {selected && !entities.some(row => row.id === selected.id) && <option value={selected.id}>{selected.legalName} · {selected.ruc}</option>}
      {entities.map(row => <option key={row.id} value={row.id}>{row.legalName} · {row.ruc}</option>)}
    </select>
  </label>
  const feedback = write.pending && write.error != null && <p role="alert" className="form-support">{errorMessage(write.error) ?? 'Consulta el resultado de la solicitud original.'}</p>
  const licensePanel = <div className="operation-body">
    {license.isPending && api && <p role="status">Consultando licencia…</p>}
    {license.isError && <ApiErrorState error={license.error} retry={() => void license.refetch()} />}
    {license.data && <dl className="summary-grid">
      <div><dt>Estado</dt><dd>{expired && ['trial', 'active', 'grace'].includes(license.data.status) ? 'Vencida' :
        license.data.status === 'trial' || license.data.status === 'active'
          ? Date.parse(license.data.startsAt) > Date.parse(access.evaluatedAtUtc) ? 'Por iniciar' : 'Vigente'
          : licenseLabel(license.data.status, license.data.expiresAt, access.evaluatedAtUtc)}</dd></div>
      <div><dt>Inicio</dt><dd><DateText value={license.data.startsAt} /></dd></div>
      <div><dt>Vence</dt><dd><DateText value={license.data.expiresAt} /></dd></div>
      <div><dt>Cupo</dt><dd>Hasta {license.data.maxBranches} sucursales</dd></div>
    </dl>}
    <p className="structure-note">Para cambiar el plan o renovar, contacta con soporte de MediPOS.</p>
    {planActions}
  </div>

  if (entry && entering.isSuccess && entering.data.isAllowed && entered?.role === 'owner' && entered.membershipId === membershipId && !write.busy && !write.pending && !write.recoveryInAddress)
    return <Navigate to={`${root}/${entry.id}`} replace />

  return <div className={first ? 'operations structure structure-onboarding' : 'operations structure'}>
    <PageHeader icon={Settings2} eyebrow={first ? tenantName ?? '' : ''} title={first ? 'Configura tu botica' : workspaceBase ? 'Configuración' : 'Negocio y sucursales'} description={first ? 'Completa los datos del negocio y de tu primer local.' : undefined} />
    {!api && <Notice tone="warning">Se requiere conexión HTTPS real.</Notice>}
    {first && write.entityId && <p role="status" className="form-support">Datos del negocio guardados. Falta crear tu sucursal.</p>}
    {entry && <Notice>{entering.isPending || entering.isFetching ? 'Verificando acceso a la sucursal registrada…' :
      'Sucursal creada. Revisa el acceso para entrar.'}
      {entering.isError && <ApiErrorState error={entering.error} retry={() => void entering.refetch()} />}
      {entering.isSuccess && (!entering.data.isAllowed || entered?.membershipId !== membershipId || entered.role !== 'owner') && <>
        <p>{accessMessage(entering.data.isAllowed ? 'access.context_changed' : entering.data.code, 'owner')}</p>
        <Button variant="secondary" onClick={() => void entering.refetch()}>Comprobar acceso de nuevo</Button>
      </>}
    </Notice>}
    {!task && <>{feedback}{recovery}</>}
    {api && branches.isPending && <LoadingState label="Consultando sucursales…" />}
    {branches.isError && <ApiErrorState error={branches.error} retry={() => void branches.refetch()} />}
    {(first || section !== 'plan') && legal.isError && <ApiErrorState error={legal.error} retry={() => void legal.refetch()} />}
    {expired && <Notice tone="warning">La licencia venció. Puedes consultar la configuración, pero las altas requieren una licencia vigente.</Notice>}
    {first && <Panel><form className="operation-body structure-first" onSubmit={e => { e.preventDefault(); submit(true, createsLegal ? 'legal' : 'branch') }}>
      <div className="structure-first-fields">
        <fieldset><legend>Datos fiscales de tu negocio</legend>
          {legal.isPending ? <p role="status">Cargando datos fiscales…</p> : createsLegal ? legalFields : selected && (write.entityId || offset === 0 && entities.length === 1) ? <p><strong>{selected.legalName}</strong><br />RUC {selected.ruc}</p> : entitySelect}
          {entities.length > 0 && !write.entityId && <Button variant="quiet" disabled={locked} onClick={() => setNewEntity(!newEntity)}>{newEntity ? 'Usar datos fiscales guardados' : 'Registrar otros datos fiscales'}</Button>}
          {entityPager}
        </fieldset>
        <fieldset><legend>Tu primera sucursal</legend>{branchField}<p className="structure-note">Cada local tiene su propio inventario y caja.</p></fieldset>
      </div>
      <FormFooter>
        {license.data && <p className="structure-note">{licenseLabel(license.data.status, license.data.expiresAt, access.evaluatedAtUtc)} · Hasta {license.data.maxBranches} {license.data.maxBranches === 1 ? 'sucursal' : 'sucursales'}</p>}
        <Button type="submit" pending={write.busy} disabled={!canCreate || !name.trim() || (createsLegal ? !validLegal : !selected)}>
          {write.busy ? write.saving === 'branch' ? 'Creando tu sucursal…' : 'Guardando los datos…' : 'Crear sucursal y comenzar'}{!write.busy && <ArrowRight aria-hidden="true" size={18} />}
        </Button>
      </FormFooter>
    </form></Panel>}
    {showManagement && <Panel className="operation-body"><SectionTabs label="Secciones de configuración" items={settingsSections} value={section} change={next => setParams(current => {
      const value = new URLSearchParams(current); value.set('seccion', next); return value
    })}>
      {section === 'fiscal' && <div className="operation-body">
        <div className="structure-heading"><Button variant="secondary" disabled={locked || !legal.isSuccess} onClick={() => { setFiscalBranches([]); setTask('legal') }}>Añadir RUC</Button></div>
        {legal.isFetching && <p role="status">Cargando datos fiscales…</p>}
        {legal.isSuccess && !entities.length && <p>{offset ? 'Esta página está vacía.' : 'Aún no has registrado los datos fiscales de tu negocio.'}</p>}
        {entities.length > 0 && <DataTable label="Datos fiscales de la botica" layout="directory" density="compact">
          <thead><tr><th scope="col">Razón social</th><th scope="col">RUC</th><th scope="col">Sucursales</th><th scope="col" className="table-action">Acciones</th></tr></thead>
          <tbody>{entities.map(row => <tr key={row.id}><th scope="row">{row.legalName}</th>
            <td>{row.ruc}{!validRuc(row.ruc) && <Badge tone="warning">Requiere revisión</Badge>}</td>
            <td>{branches.isSuccess ? branchRows.filter(branch => branch.legalEntityId === row.id).map(branch => branch.name).join(', ') || 'Sin sucursales asignadas' : 'Sin verificar'}</td>
            <td className="table-action"><Button variant="quiet" disabled={locked} onClick={() => { setFiscalBranches([]); setMaintenance({ kind: 'legal', row, name: row.legalName, ruc: row.ruc }) }}>Corregir datos fiscales</Button></td>
          </tr>)}</tbody>
        </DataTable>}
        {entityPager}
      </div>}
      {section === 'sucursales' && <div className="operation-body">
        <PageHeader eyebrow="" icon={MapPin} title="Sucursales" level={2} action={<Button disabled={locked || !administration.isSuccess || !legal.isSuccess} onClick={() => {
          if (atLimit) toast('warning', `Tu licencia permite ${license.data?.maxBranches} sucursales. Alcanzaste el cupo disponible.`)
          else if (canCreate) setTask('branch')
        }}><Plus size={17} aria-hidden="true" />Añadir sucursal</Button>} />
        <div className="directory-filters"><SmartSearch label="Buscar sucursales" value={branchSearch} onChange={event => setBranchSearch(event.target.value)}
          onClear={() => setBranchSearch('')} />
          <label className="form-choice"><input type="checkbox" checked={showInactive} onChange={event => setShowInactive(event.target.checked)} /> Mostrar inactivas</label></div>
        {license.data && administration.isSuccess && branchRows.length < 100 && <p className="structure-note">{branchRows.length} de {license.data.maxBranches} sucursales</p>}
        {administration.isError && <ApiErrorState error={administration.error} retry={() => void administration.refetch()} />}
        {administration.isPending && <LoadingState label="Consultando sucursales…" />}
        {administration.isSuccess && !visibleBranches.length && <p role="status">No hay sucursales que coincidan.</p>}
        {!!visibleBranches.length && <ul className="structure-cards" aria-label="Sucursales de la botica">{visibleBranches.map(row => <li key={row.id}>
          <Panel className="structure-card"><div className="structure-card-heading"><MapPin size={20} aria-hidden="true" />
            <h3>{row.name}</h3>
            <IconButton label={`Editar ${row.name}`} disabled={locked || !administration.isSuccess}
              onClick={() => setMaintenance({ kind: 'branch', row, name: row.name, active: row.isActive !== false })}><Pencil size={17} aria-hidden="true" /></IconButton>
          </div><p>{entities.find(item => item.id === row.legalEntityId)?.legalName ?? 'Datos fiscales vinculados'}</p>
          <div className="structure-card-actions"><Badge tone={row.isActive !== false ? 'success' : 'neutral'}>{row.isActive !== false ? 'Activa' : 'Inactiva'}</Badge>
            {row.isMainHub && <Badge tone="info">Sede principal</Badge>}
            {workspaceBase === `${root}/${row.id}` && <Badge>Sede actual</Badge>}
          </div>
          {row.isActive !== false && <div className="structure-card-actions">
            {!workspaceBase && !locked && <Link className="button secondary button-sm" to={`${root}/${row.id}`}>Entrar</Link>}
            {!row.isMainHub && <Button variant="quiet" size="sm" disabled={locked} onClick={() => setMaintenance({ kind: 'hub', id: row.id, name: row.name })}>Designar como principal</Button>}
          </div>}</Panel></li>)}</ul>}
        {branchRows.length >= 100 && <p>Se muestran hasta 100 sucursales.</p>}
      </div>}
      {section === 'plan' && licensePanel}
    </SectionTabs></Panel>}
    {first && license.isError && <ApiErrorState error={license.error} retry={() => void license.refetch()} />}
    {task && <Modal open dockedActions icon={task === 'legal' ? Building2 : MapPin} title={task === 'legal' ? 'Registrar datos del negocio' : 'Crear sucursal'} busy={write.busy}
      recovery={Boolean(write.pending)} onRecoveryClose={() => setTask(null)} onClose={clearForm}>
      <form id="tenant-structure-task" onSubmit={e => { e.preventDefault(); submit(false, task === 'branch' && needsFiscal ? 'legal' : task) }} className="operation-body">
        {feedback}{recovery}
        {task === 'legal' ? <>{legalFields}{fiscalBranchFields()}</> : <>{needsFiscal ? legalFields : selected && offset === 0 && entities.length === 1 ? <ReadOnlyFields columns={2} entries={[[ 'Razón social', selected.legalName ], [ 'RUC', selected.ruc ]]} /> : entitySelect}{branchField}{entityPager}</>}
        <FormFooter docked><Button form="tenant-structure-task" type="submit" disabled={task === 'legal' ? locked || !validLegal : !canCreate || (needsFiscal ? !validLegal : !selected) || !name.trim()}>
          {task === 'legal' ? 'Guardar datos fiscales' : 'Crear sucursal'}
        </Button></FormFooter>
      </form>
    </Modal>}
    {maintenance && <Modal open dockedActions icon={maintenance.kind === 'legal' ? Building2 : MapPin}
      title={maintenance.kind === 'legal' ? 'Corregir datos fiscales' : maintenance.kind === 'branch' ? 'Editar sucursal' : 'Designar sede principal'} onClose={closeMaintenance}
      busy={maintenanceBusy} recovery={maintenanceUnknown}>
      <form id="tenant-maintenance" className="operation-body" onSubmit={event => { event.preventDefault(); void saveMaintenance(maintenanceUnknown) }}>
        {maintenance.kind === 'legal' ? <>
          <FormGrid><RucField label="RUC" required value={maintenance.ruc} disabled={maintenanceBusy || maintenanceUnknown}
            error={maintenance.ruc && !validRuc(maintenance.ruc) ? 'Verifica los 11 dígitos y el dígito de control.' : undefined}
            onChange={event => setMaintenance({ ...maintenance, ruc: event.target.value })} />
          <TextField label="Razón social" required maxLength={256} value={maintenance.name} disabled={maintenanceBusy || maintenanceUnknown}
            onChange={event => setMaintenance({ ...maintenance, name: event.target.value })} />
          </FormGrid>
          {fiscalBranchFields(maintenance.row.id)}
        </> : maintenance.kind === 'branch' ? <FormGrid>
          <TextField label="Nombre" required maxLength={256} value={maintenance.name} disabled={maintenanceBusy || maintenanceUnknown}
            onChange={event => setMaintenance({ ...maintenance, name: event.target.value })} />
          <SelectField label="Estado" value={maintenance.active ? 'active' : 'inactive'} disabled={maintenanceBusy || maintenanceUnknown || maintenance.row.isMainHub}
            hint={maintenance.row.isMainHub ? 'Designa otra sede principal para cambiar este estado.' : undefined}
            onChange={event => setMaintenance({ ...maintenance, active: event.target.value === 'active' })}>
            <option value="active">Activa</option><option value="inactive">Inactiva</option>
          </SelectField>
          {maintenance.row.isActive && !maintenance.active && <p className="form-support">Esta sede dejará de operar. Se conservarán sus existencias y su historial.</p>}
        </FormGrid> : <p>La sucursal <strong>{maintenance.name}</strong> quedará como sede principal de la botica.</p>}
        {maintenanceError != null && <ApiErrorState error={maintenanceError} />}
        {maintenanceUnknown && notice && <p role="status">{notice}</p>}
        <FormFooter docked><Button type="submit" form="tenant-maintenance" pending={maintenanceBusy}
          disabled={maintenanceBusy || !maintenanceUnknown && (locked || maintenance.kind === 'branch' &&
            (!maintenance.name.trim() || maintenance.name.trim() === maintenance.row.name && maintenance.active === maintenance.row.isActive) || maintenance.kind === 'legal' &&
            (!validLegalName(maintenance.name) || !validRuc(maintenance.ruc) ||
              !fiscalBranches.length && maintenance.name.trim() === maintenance.row.legalName && maintenance.ruc.trim() === maintenance.row.ruc))}>
          {maintenanceUnknown ? 'Consultar resultado' : maintenance.kind === 'legal' ? 'Guardar corrección' : maintenance.kind === 'branch' ? 'Guardar cambios' : 'Confirmar sede principal'}
        </Button></FormFooter>
      </form>
    </Modal>}
  </div>
}
