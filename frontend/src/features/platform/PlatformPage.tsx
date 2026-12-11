import { EmailField } from '../../shared/ui/IdentityFields'
import { useState } from 'react'
import { Link, Navigate, useSearchParams } from 'react-router'
import { Building2, KeyRound, Layers3, ShieldCheck, UserRoundCheck } from 'lucide-react'
import { Button } from '../../shared/ui/Button'
import { SelectField, TextField } from '../../shared/ui/TextField'
import { Notice } from '../../shared/ui/Notice'
import { PageHeader } from '../../shared/ui/PageHeader'
import { Modal } from '../../shared/ui/Modal'
import { DateText } from '../../shared/ui/DateText'
import { FormFooter, FormGrid, ReadOnlyFields } from '../../shared/ui/FormLayout'
import { licensePlanMonths } from './api'
import type { LicenseAction, LicenseChangeInput, PlanMonths } from './api'
import { usePlatformAdmission } from './usePlatformAdmission'
import { categoryNameKey, usePlatformConsole } from './usePlatformConsole'
import { NewTenantForm } from './NewTenantDialog'
import { PlatformCategories, PlatformHome } from './PlatformAreas'
import { PlatformReadError } from './PlatformAdmissionError'
import { PlatformTenantDirectory } from './PlatformTenantDirectory'
import { PlatformTenantDetails } from './PlatformTenantDetails'
import { PlatformGlobalCatalog } from './PlatformGlobalCatalog'
import { PlatformRecovery } from './PlatformRecovery'
import { licenseActions, platformDestination, platformLicenseLabel } from './presentation'
import '../../shared/styles/operations.css'

const sections = {
  home: { title: 'Inicio de plataforma', description: 'Revisa las boticas, sus asignaciones y los próximos vencimientos.', icon: ShieldCheck },
  businesses: { title: 'Boticas', description: 'Consulta cada negocio y gestiona su alta.', icon: Building2 },
  owners: { title: 'Propietarios pendientes', description: 'El propietario reclama el acceso al ingresar con el Gmail designado y verificado.', icon: UserRoundCheck },
  licenses: { title: 'Licencias', description: 'Consulta vigencia, estado y cupo de sucursales.', icon: KeyRound },
  catalog: { title: 'Catálogo global', description: 'Categorías compartidas como referencia por las boticas.', icon: Layers3 },
} as const
type Task = 'create' | 'category' | 'owner' | 'license'

// A switch of administrative area keeps the same operation coordinator mounted.
export function PlatformPage() {
  const { admission, http, session } = usePlatformAdmission('cached')
  return http && session.data ? <PlatformConsole key={session.data.userId + (session.data.expiresAtUtc ?? '')} http={http}
    userId={session.data.userId} serverTime={session.data.serverTimeUtc} expiresAt={session.data.expiresAtUtc ?? undefined} admitted={admission.isSuccess} /> : null
}
function PlatformConsole({ http, userId, expiresAt, serverTime, admitted }: { http: NonNullable<ReturnType<typeof usePlatformAdmission>['http']>; userId: string; expiresAt?: string; serverTime?: string; admitted: boolean }) {
  const [params] = useSearchParams()
  const area = params.get('area') ?? 'home'
  const catalogTab = params.get('tab') === 'categories' ? 'categories' : 'medicines'
  function catalogDestination(tab: 'medicines' | 'categories') {
    const next = new URLSearchParams(params)
    if (tab === 'medicines') next.delete('tab')
    else next.set('tab', 'categories')
    return '?' + next.toString()
  }
  const current = sections[area as keyof typeof sections]
  const inDirectory = ['home', 'businesses', 'owners', 'licenses'].includes(area)
  const selected = params.get('tenant')
  const [task, setTask] = useState<Task | null>(null)
  const [taskScope, setTaskScope] = useState<{ area: string; tenant: string | null } | null>(null)
  const [taskHidden, setTaskHidden] = useState(false)
  const taskInScope = taskScope?.area === area &&
    (task === 'category' || task === 'create' || taskScope.tenant === selected)
  const open = task !== null && taskInScope && !taskHidden
  const detailOpen = !(task && taskInScope) && inDirectory && Boolean(selected) && params.get('ficha') !== 'oculta'
  const p = { ...usePlatformConsole(http, userId, expiresAt, area, admitted, detailOpen || open && (task === 'owner' || task === 'license'), detailOpen || open && task === 'owner'), serverTime }
  const [createEpoch, setCreateEpoch] = useState(0)
  const [ownerEmail, setOwnerEmail] = useState('')
  const [revoking, setRevoking] = useState(false)
  const [action, setAction] = useState<LicenseAction>('renew')
  const [termMonths, setTermMonths] = useState<PlanMonths | ''>('')
  const [status, setStatus] = useState<'trial' | 'active' | 'grace'>('active')
  const [categoryName, setCategoryName] = useState('')

  function openTask(next: Task) {
    setTaskScope({ area, tenant: selected })
    setTask(next)
    setTaskHidden(false)
  }
  function dismissCreate() { setTask(null); setTaskHidden(false); setCreateEpoch(value => value + 1) }
  function created() { dismissCreate() }
  function operationRecovered() { setTask(null); setTaskHidden(false); setOwnerEmail(''); setTermMonths(''); setRevoking(false) }
  function categoryRecovered() { setTask(null); setTaskHidden(false); setCategoryName('') }
  function manage(next: 'owner' | 'license') {
    if (next === 'owner') {
      setOwnerEmail(p.initialOwner.data?.status === 'pending' ? p.initialOwner.data.email : '')
      setRevoking(false)
    } else if (p.data) {
      const allowed = licenseActions(p.data.license.status)
      setAction(allowed.reactivate ? 'reactivate' : 'renew')
      setStatus('active')
    }
    openTask(next)
  }
  const relevantError = <PlatformReadError error={p.error} failedAt={p.failedAt} fetching={p.busy} />
  const hydratedCategory = p.categoriesRead && p.categories.data && p.categories.data.length < 100
  const duplicate = p.categories.data?.some(row => categoryNameKey(row.name) === categoryNameKey(categoryName))
  const canCreateCategory = !p.locked && hydratedCategory && categoryName.trim().length > 0 && categoryName.trim().length <= 128 && !duplicate
  const owner = p.initialOwner.data
  const pendingOwner = owner?.status === 'pending'
  const canEditOwner = !p.locked && p.data && !p.data.initialOwnerUserId && p.initialOwner.isSuccess && !p.initialOwner.isFetching && owner?.status !== 'claimed'
  const changedAddress = Boolean(ownerEmail.trim() && (!pendingOwner || ownerEmail.trim().toLowerCase() !== owner.email.toLowerCase()))
  const actions = p.data && licenseActions(p.data.license.status)
  const canChange = !p.locked && actions?.[action] && (action !== 'renew' || Boolean(termMonths))
  if (area === 'account') return <Navigate replace to={platformDestination(params, area, 'home')} />
  if (p.denied) return <Notice tone="error">La autoridad de plataforma ya no está disponible. Vuelve a ingresar o solicita su revisión.</Notice>
  return <div className="operations platform-console">
    <PageHeader title={current?.title ?? 'Plataforma'} eyebrow="" icon={current?.icon}
      action={inDirectory && (area === 'home' || area === 'businesses' || p.emptyPlatform
        ? <Button disabled={p.locked} onClick={() => openTask('create')}>Nueva botica</Button>
        : <Link className="button secondary" to={platformDestination(params, area, 'businesses')}>Ver boticas</Link>)} />
    {p.notice && !detailOpen && <Notice><span role="status">{p.notice}</span></Notice>}
    {!open && !detailOpen && relevantError}
    {(!open || task !== 'create') && <PlatformRecovery key={p.creationKey ?? 'creation'} p={p} kind="creation" recovered={created} />}
    {(!open || task !== 'owner' && task !== 'license') && <PlatformRecovery key={(p.pending ?? '') + p.tenantId} p={p} kind="operation" recovered={operationRecovered} />}
    {(!open || task !== 'category') && <PlatformRecovery key={p.categoryPending ?? 'category'} p={p} kind="category" recovered={categoryRecovered} />}
    {task && taskInScope && taskHidden && (p.pending || p.creationKey || p.categoryPending) && <Button data-recovery-focus variant="secondary" disabled={p.busy} onClick={() => setTaskHidden(false)}>Mostrar la solicitud original</Button>}

    {area === 'home' && <PlatformHome p={p} destination={next => platformDestination(params, area, next)} />}
    {inDirectory && area !== 'home' && <PlatformTenantDirectory key={area} p={p} area={area} select={p.select} />}
    {area === 'catalog' && <>
      <nav className="task-tabs" aria-label="Vistas del catálogo global">
        <Link className={catalogTab === 'medicines' ? 'button primary' : 'button quiet'} aria-current={catalogTab === 'medicines' ? 'page' : undefined} to={catalogDestination('medicines')}>Medicamentos</Link>
        <Link className={catalogTab === 'categories' ? 'button primary' : 'button quiet'} aria-current={catalogTab === 'categories' ? 'page' : undefined} to={catalogDestination('categories')}>Categorías</Link>
      </nav>
      {catalogTab === 'categories' ? <PlatformCategories p={p} create={() => openTask('category')} /> :
        <PlatformGlobalCatalog http={http} identity={userId + '/' + (expiresAt ?? '')} admitted={p.admitted && !p.denied} disabled={p.locked} categories={p.categories.data ?? []} />}
    </>}
    {!current && <Notice>Selecciona un área desde el menú de plataforma.</Notice>}
    <PlatformTenantDetails p={p} open={detailOpen} close={p.closeDetails} manage={manage} />

    <Modal open={open && task === 'create'} icon={Building2} title="Nueva botica" cancelLabel="Cancelar" onClose={dismissCreate} onRecoveryClose={() => setTaskHidden(true)} busy={p.busy} recovery={Boolean(p.creationKey)}
      footer={<Button type="submit" form="platform-create-tenant" disabled={p.locked}>Crear botica y asignación pendiente</Button>}>
      {relevantError}<PlatformRecovery p={p} kind="creation" recovered={created} />
      <NewTenantForm id="platform-create-tenant" key={createEpoch} locked={p.locked} create={async input => { const saved = await p.create(input); if (saved) created(); return saved }} />
    </Modal>
    <Modal open={open && task === 'category'} size="sm" icon={Layers3} dockedActions title="Crear categoría global" onClose={categoryRecovered} onRecoveryClose={() => setTaskHidden(true)} busy={p.busy} recovery={Boolean(p.categoryPending)}>
      {relevantError}<PlatformRecovery p={p} kind="category" recovered={categoryRecovered} />
      <form id="platform-create-category" className="operation-body" onSubmit={event => { event.preventDefault(); if (canCreateCategory) { void p.createCategory(categoryName.trim()).then(saved => { if (saved) categoryRecovered() }) } }}>
        <TextField label="Nombre de la categoría global" value={categoryName} maxLength={128} disabled={p.locked} onChange={event => setCategoryName(event.target.value)} />
        {duplicate && <p>Esa categoría ya existe.</p>}
        <FormFooter docked><Button form="platform-create-category" type="submit" disabled={!canCreateCategory}>Crear categoría</Button></FormFooter>
      </form>
    </Modal>
    <Modal open={open && task === 'owner'} icon={UserRoundCheck} dockedActions title={pendingOwner ? 'Propietario pendiente' : 'Designar primer propietario'} onClose={operationRecovered} onRecoveryClose={() => setTaskHidden(true)} busy={p.busy} recovery={Boolean(p.pending)}>
      {relevantError}<PlatformRecovery p={p} kind="operation" recovered={operationRecovered} />
      <PlatformReadError error={p.detail.error} failedAt={p.detail.errorUpdatedAt} fetching={p.detail.isFetching} retry={admitted ? () => void p.detail.refetch() : undefined} />
      <PlatformReadError error={p.initialOwner.error} failedAt={p.initialOwner.errorUpdatedAt} fetching={p.initialOwner.isFetching} retry={admitted && p.detail.isSuccess ? () => void p.initialOwner.refetch() : undefined} />
      {p.initialOwner.isSuccess && <form id="platform-manage-owner" className="operation-body" onSubmit={event => { event.preventDefault(); if (canEditOwner && changedAddress && !revoking) { void p.changeOwner(ownerEmail.trim()).then(saved => { if (saved) operationRecovered() }) } }}>
        {revoking && pendingOwner ? <><Notice tone="warning">Revocarás el acceso pendiente de {owner.email} a {p.data?.tenant.tradingName ?? 'esta botica'}.</Notice>
          <FormFooter docked><Button variant="secondary" onClick={() => setRevoking(false)}>Volver a editar</Button><Button variant="danger" disabled={!canEditOwner} onClick={() => void p.changeOwner(null).then(saved => { if (saved) operationRecovered() })}>Confirmar revocación</Button></FormFooter></> :
          <><EmailField label={pendingOwner ? 'Gmail del propietario pendiente' : 'Gmail del propietario'} value={ownerEmail} maxLength={320} disabled={!canEditOwner} onChange={event => setOwnerEmail(event.target.value)} />
            <p>{pendingOwner ? 'La corrección o revocación está disponible hasta que el propietario reclame la asignación.' : 'El propietario reclamará esta nueva designación al ingresar con su Gmail verificado.'}</p>
            {pendingOwner && <div><Button variant="quiet" disabled={!canEditOwner} onClick={() => setRevoking(true)}>Revocar asignación pendiente</Button></div>}
            <FormFooter docked><Button form="platform-manage-owner" type="submit" disabled={!canEditOwner || !changedAddress}>{pendingOwner ? 'Guardar Gmail pendiente' : 'Registrar designación'}</Button></FormFooter></>}
      </form>}
    </Modal>
    <Modal open={open && task === 'license'} icon={KeyRound} dockedActions title="Gestionar licencia" onClose={operationRecovered} onRecoveryClose={() => setTaskHidden(true)} busy={p.busy} recovery={Boolean(p.pending)}>
      {relevantError}<PlatformRecovery p={p} kind="operation" recovered={operationRecovered} />
      <PlatformReadError error={p.detail.error} failedAt={p.detail.errorUpdatedAt} fetching={p.detail.isFetching} retry={admitted ? () => void p.detail.refetch() : undefined} />
      {p.data && actions && <form id="platform-manage-license" className="operation-body" onSubmit={event => {
        event.preventDefault()
        if (!canChange || !p.data) return
        const input: LicenseChangeInput = action === 'renew' && termMonths ? { termMonths, expectedExpiresAt: p.data.license.expiresAt } : action === 'reactivate' ? { status } : {}
        void p.change(action, input).then(saved => { if (saved) operationRecovered() })
      }}>
        <ReadOnlyFields entries={[[ 'Botica', p.data.tenant.tradingName ], [ 'Licencia', platformLicenseLabel(p.data.license.status, p.data.license.validity, p.data.license.expiresAt, serverTime) ],
          [ 'Vencimiento', <DateText value={p.data.license.expiresAt} /> ]]} />
        <FormGrid>
        <SelectField label="Operación de licencia" value={action} disabled={p.locked} onChange={event => setAction(event.target.value as LicenseAction)}>
          <option value="renew" disabled={!actions.renew}>Renovar</option><option value="suspend" disabled={!actions.suspend}>Suspender</option><option value="reactivate" disabled={!actions.reactivate}>Reactivar</option>
        </SelectField>
        {action === 'renew' && <SelectField label="Periodo de renovación" hint="El periodo se suma desde el vencimiento o desde hoy si ya venció. Se conserva el estado de la licencia." value={termMonths} required disabled={p.locked} onChange={event => {
          const value = event.target.value
          setTermMonths(value === '' ? '' : Number(value) as PlanMonths)
        }}>
          <option value="">Selecciona un periodo</option>
          {licensePlanMonths.map(months => <option key={months} value={months}>{months} {months === 1 ? 'mes' : 'meses'}</option>)}
        </SelectField>}
        {action === 'reactivate' && <SelectField label="Estado al reactivar" value={status} disabled={p.locked} onChange={event => setStatus(event.target.value as typeof status)}><option value="trial">Prueba gratuita</option><option value="active">Activa</option><option value="grace">Periodo de gracia</option></SelectField>}
        </FormGrid>
        {action === 'suspend' && <Notice tone="warning">Suspender {p.data.tenant.tradingName} restringe sus operaciones comerciales.</Notice>}
        <FormFooter docked><Button form="platform-manage-license" type="submit" disabled={!canChange}>{action === 'suspend' ? 'Suspender licencia' : action === 'renew' ? 'Renovar licencia' : 'Reactivar licencia'}</Button></FormFooter>
      </form>}
    </Modal>
  </div>
}
