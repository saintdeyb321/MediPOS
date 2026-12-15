import { useMemo, useState } from 'react'
import { DataTable } from '../../shared/ui/DataTable'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { ProductLabel, ProductLookup } from '../catalog'
import { ApiError } from '../../shared/api/http'
import { tenantKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { Button } from '../../shared/ui/Button'
import { BadgePercent } from 'lucide-react'
import { DataSection } from '../../shared/ui/DataSection'
import { FilterBar } from '../../shared/ui/PageToolbar'
import { PageHeader } from '../../shared/ui/PageHeader'
import { PageControls } from '../../shared/ui/PageControls'
import { Notice } from '../../shared/ui/Notice'
import { Badge } from '../../shared/ui/Badge'
import { Panel } from '../../shared/ui/Panel'
import { Modal } from '../../shared/ui/Modal'
import { DateText } from '../../shared/ui/DateText'
import { FormFooter, ReadOnlyFields } from '../../shared/ui/FormLayout'
import type { Rule } from './api'
import { commissionsApi } from './api'
import { useCommissionWrite } from './useCommissionWrite'
import { RuleForm } from './RuleForm'
import { CommissionRecovery } from './CommissionRecovery'
import '../../shared/styles/operations.css'

export function CommissionsPage() {
  const w = useTenantWorkspace()
  if (w.access.role !== 'owner') return <Notice tone="warning">Configurar comisiones requiere Owner con acceso vigente.</Notice>
  return <CommissionsWorkspace key={`${w.session.userId}/${w.access.membershipId}/${w.tenantId}`} />
}
function CommissionsWorkspace() {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const api = useMemo(() => http ? commissionsApi(http) : null, [http])
  const [product, setProduct] = useState(''); const [productName, setProductName] = useState(''); const [inactive, setInactive] = useState(true); const [offset, setOffset] = useState(0); const [reconciled, setReconciled] = useState(false); const [recoveryOffset, setRecoveryOffset] = useState(0)
  const [ruleOpen, setRuleOpen] = useState(false); const [settingsOpen, setSettingsOpen] = useState(false); const [deactivation, setDeactivation] = useState<Rule | null>(null)
  const [ruleHidden, setRuleHidden] = useState(false); const [deactivationHidden, setDeactivationHidden] = useState(false)
  const write = useCommissionWrite(action => {
    if (action === 'settings') setSettingsOpen(false)
    if (action === 'rule') { setRuleOpen(false); setRuleHidden(false) }
    if (action === 'deactivate') { setDeactivation(null); setDeactivationHidden(false) }
  })
  const configuration = useQuery({ queryKey: tenantKey(w, 'commissions-settings', w.session.userId, w.access.membershipId), queryFn: ({ signal }) => { if (!api) throw new ApiError(0, 'client.https_required'); return api.settings(w, signal) }, enabled: Boolean(api), retry: false, staleTime: 30_000, refetchOnWindowFocus: true })
  const rules = useQuery({ queryKey: tenantKey(w, 'commission-rules', w.session.userId, w.access.membershipId, product, inactive, offset), queryFn: ({ signal }) => { if (!api) throw new ApiError(0, 'client.https_required'); return api.rules(w, product || undefined, inactive, offset, 20, signal) }, enabled: Boolean(api), retry: false, staleTime: 30_000, refetchOnWindowFocus: true })
  return <div className="operations"><PageHeader title="Comisiones" icon={BadgePercent} eyebrow="" action={<Link className="button secondary" to={w.base + '/reportes?tipo=comisiones'}>Ver comisiones devengadas</Link>} />
    {write.error != null && <ApiErrorState error={write.error} title="No pudimos completar el cambio de comisión" />}{write.notice && <p role="status">{write.notice}</p>}
    {write.pending && <Panel><div className="operation-body"><h2>Cambio pendiente de conciliación</h2><p>Consulta el cambio original antes de intentar otro. Que los valores coincidan no basta para confirmar que terminó.</p>
      <Button disabled={write.busy} onClick={() => { setReconciled(false); void write.consult(recoveryOffset) }}>Consultar operación de comisión original</Button>
      <Button data-recovery-focus variant="secondary" disabled={write.busy || (write.pending === 'deactivate' && !deactivation) || (write.pending === 'rule' && !ruleOpen)} onClick={() => { if (write.pending === 'settings') setSettingsOpen(true); else if (write.pending === 'deactivate') setDeactivationHidden(false); else setRuleHidden(false) }}>Revisar solicitud pendiente sin reenviar</Button>
      {write.observed?.settings && <p>Configuración consultada: {write.observed.settings.isEnabled ? 'Habilitada' : 'Deshabilitada'} · UTC {write.observed.settings.updatedAt ?? 'Sin configurar'}</p>}
      {write.observed?.rules && <><ul>{write.observed.rules.map(rule => <li key={rule.id}>{rule.ruleType === 'fixed' ? 'Fijo PEN/base' : 'Porcentaje'} {decimalLabel(rule.value)} · inicio UTC {rule.validFrom} · creada UTC {rule.createdAt} · {rule.isActive ? 'Activa' : 'Inactiva'}</li>)}</ul><PageControls size={100} offset={recoveryOffset} count={write.observed.rules.length} busy={write.busy} change={value => { setRecoveryOffset(value); setReconciled(false); void write.consult(value) }} /></>}
      {write.observed && write.pending !== 'deactivate' && <><label><input type="checkbox" checked={reconciled} onChange={event => setReconciled(event.target.checked)} /> Concilié inequívocamente la operación original y su finalización; no basta una coincidencia de valores y no queda escritura en curso.</label><Button disabled={!reconciled || write.busy} onClick={() => { write.acknowledge(); setReconciled(false) }}>Continuar tras conciliación verificada de comisión</Button></>}
      {write.pending === 'deactivate' && <p>Una desactivación incierta solo se concilia al observar inactiva la misma revisión original; no basta otra regla ni una lectura todavía activa.</p>}
    </div></Panel>}
    <DataSection className="commission-directory"
      toolbar={<FilterBar label="Reglas y revisiones"><ProductLookup administrative disabled={write.locked} onSelect={value => { setProduct(value.product.id); setProductName(value.product.name); setOffset(0) }} />{product && <Button variant="quiet" disabled={write.locked} onClick={() => { setProduct(''); setProductName(''); setOffset(0) }}>Quitar filtro de reglas · {productName}</Button>}<label><input type="checkbox" checked={inactive} disabled={write.locked} onChange={event => { setInactive(event.target.checked); setOffset(0) }} /> Incluir reglas inactivas e historial</label>
        <Button disabled={write.locked || !api} onClick={() => { setRuleHidden(false); setRuleOpen(true) }}>Nueva regla</Button>
      </FilterBar>}
      footer={<PageControls offset={offset} count={rules.isError ? undefined : rules.data?.length} busy={write.busy || rules.isFetching} change={setOffset} />}>
      {rules.isFetching && <p role="status">Consultando reglas…</p>}{rules.isError && <ApiErrorState error={rules.error} title="No pudimos consultar reglas" retry={() => void rules.refetch()} />}
      {rules.data && !rules.isError && <DataTable label="Listado de reglas de comisión" footer={!rules.data.length && <p>No hay reglas para esta consulta.</p>}><caption className="sr-only">Reglas y revisiones de comisión consultadas</caption><thead><tr><th scope="col">Producto</th><th scope="col">Tipo / valor</th><th scope="col">Vigencia · Lima</th><th scope="col">Estado</th><th scope="col">Creación</th><th scope="col">Acción</th></tr></thead><tbody>{rules.data.map(rule => <tr key={rule.id}><td><RuleProduct rule={rule} /></td><td>{rule.ruleType === 'fixed' ? 'S/ por unidad base' : '% del neto de línea'} {decimalLabel(rule.value)}</td><td><DateText value={rule.validFrom} /> → {rule.validUntil ? <DateText value={rule.validUntil} /> : 'Sin fin'}</td><td><Badge tone={rule.isActive ? 'info' : 'neutral'}>{rule.isActive ? 'Activa (según vigencia)' : 'Inactiva'}</Badge></td><td><DateText value={rule.createdAt} /></td><td>{rule.isActive ? <Button variant="quiet" disabled={write.locked} onClick={() => { setDeactivationHidden(false); setDeactivation(rule) }}>Desactivar revisión</Button> : 'Historial conservado'}</td></tr>)}</tbody></DataTable>}
    </DataSection>
    <Panel className="commission-settings"><div className="operation-body"><h2>Habilitación del negocio</h2>{configuration.isFetching && <p role="status">Consultando configuración…</p>}{configuration.isError && <ApiErrorState error={configuration.error} title="No pudimos consultar configuración de comisiones" retry={() => void configuration.refetch()} />}
      {configuration.data && (!configuration.isError || settingsOpen) && <><p>{configuration.data.isConfigured ? 'Configuración registrada' : 'Sin configurar'} · {configuration.data.isEnabled ? 'Comisiones habilitadas' : 'Comisiones deshabilitadas'} · <DateText value={configuration.data.updatedAt} /></p><Button variant="secondary" disabled={write.locked || configuration.isFetching || configuration.isError} onClick={() => setSettingsOpen(true)}>Cambiar habilitación</Button>
        <Modal open={settingsOpen} size="sm" icon={BadgePercent} dockedActions title="Habilitación de comisiones" onClose={() => { setSettingsOpen(false) }} onRecoveryClose={() => setSettingsOpen(false)} busy={write.busy} recovery={Boolean(write.pending)}>
          {write.error != null && <ApiErrorState error={write.error} />}<CommissionRecovery write={write} />{write.notice && <p role="status">{write.notice}</p>}
          {configuration.isError && <ApiErrorState error={configuration.error} retry={() => void configuration.refetch()} />}
          <p>{configuration.data.isEnabled ? 'Se dejarán de devengar comisiones en nuevas operaciones.' : 'Las nuevas operaciones podrán devengar comisiones según las reglas vigentes.'} El historial se conserva.</p>
          <FormFooter docked><Button disabled={write.locked || configuration.isFetching || configuration.isError} onClick={() => { if (configuration.data) { void write.run('settings', !configuration.data.isEnabled) } }}>Confirmar {configuration.data.isEnabled ? 'deshabilitación' : 'habilitación'} de comisiones</Button></FormFooter>
        </Modal></>}
    </div></Panel>
    <Modal open={ruleOpen && !ruleHidden} size="lg" icon={BadgePercent} dockedActions title="Nueva regla de comisión" onClose={() => { setRuleOpen(false); setRuleHidden(false) }} onRecoveryClose={() => setRuleHidden(true)} busy={write.busy} recovery={Boolean(write.pending)}>
      <div className="operation-body">{write.error != null && <ApiErrorState error={write.error} />}<CommissionRecovery write={write} />{write.notice && <p role="status">{write.notice}</p>}
        {ruleOpen && <RuleForm locked={write.locked || !api} save={(productId, rule) => void write.run('rule', { productId, rule })} />}
      </div>
    </Modal>
    <Modal open={deactivation !== null && !deactivationHidden} size="sm" icon={BadgePercent} dockedActions title="Desactivar revisión de comisión" onClose={() => { setDeactivation(null); setDeactivationHidden(false) }} onRecoveryClose={() => setDeactivationHidden(true)} busy={write.busy} recovery={Boolean(write.pending)}>
      {write.error != null && <ApiErrorState error={write.error} />}<CommissionRecovery write={write} />{write.notice && <p role="status">{write.notice}</p>}
      {deactivation && <div className="operation-body"><ReadOnlyFields columns={2} entries={[[ 'Producto', <RuleProduct rule={deactivation} /> ],
        [ 'Valor', `${deactivation.ruleType === 'fixed' ? 'S/ ' : ''}${decimalLabel(deactivation.value)}${deactivation.ruleType === 'percentage' ? ' %' : ''}` ],
        [ 'Inicio', <DateText value={deactivation.validFrom} /> ]]} /><p>Desactivar conserva esta revisión y los devengamientos registrados.</p>
        <FormFooter docked><Button variant="danger" disabled={write.locked} onClick={() => { void write.run('deactivate', deactivation) }}>Desactivar esta regla</Button></FormFooter></div>}
    </Modal>
  </div>
}

function RuleProduct({ rule }: { rule: Rule }) {
  return rule.productName === undefined ? <ProductLabel administrative id={rule.businessProductId} /> : rule.productName ?? 'Producto no disponible'
}
