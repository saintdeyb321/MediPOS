import { MoneyField, QuantityField } from '../../shared/ui/NumericFields'
import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { HardDriveDownload } from 'lucide-react'
import { EditorLayout } from '../../shared/ui/EditorLayout'
import { FormFooter } from '../../shared/ui/FormLayout'
import { Badge } from '../../shared/ui/Badge'
import { DataSection } from '../../shared/ui/DataSection'
import { DateText } from '../../shared/ui/DateText'
import { PageHeader } from '../../shared/ui/PageHeader'
import { EmptyState } from '../../shared/ui/States'
import { useRuntime } from '../access'
import { checkoutStorageKey, legacyConfirmationKey, posOfflineEnabled } from '../../shared/api/posOffline'
import { Button } from '../../shared/ui/Button'
import { Panel } from '../../shared/ui/Panel'
import { Notice } from '../../shared/ui/Notice'
import { SmartSearch } from '../../shared/ui/TextField'
import { priceFor } from '../../shared/api/presentationPricing'
import { decimalLabel } from '../../shared/api/decimal'
import type { CatalogItem } from './api'
import { leaseValid, offlineStorage, offlineWritesAllowed, subscribeToOutbox } from './storage'
import type { OfflineLease, OutboxRow } from './storage'
import { offlineAmounts, queueOfflineSale, queuePosOfflineSale, synchronizeOutbox } from './workflow'
import type { OfflineCartLine } from './workflow'
import { OutboxTable } from './OfflinePage'
import { useOnlineStatus } from './useOnlineStatus'
import '../../shared/styles/operations.css'

type PosScope = { tenantId: string; branchId: string; userId?: string; membershipId?: string }
export function ContingencyPage({ posScope, onQueued, embedded = false }: { posScope?: PosScope; onQueued?: () => void; embedded?: boolean } = {}) {
  const { http, service } = useRuntime()
  const online = useOnlineStatus()
  const Container = embedded ? 'section' : 'main'
  const { tenantId, branchId, userId, membershipId } = posScope ?? {}
  const integrated = posOfflineEnabled()
  const submit = useRef<AbortController | null>(null)
  const [lease, setLease] = useState<OfflineLease | null>(null); const [items, setItems] = useState<CatalogItem[]>([]); const [rows, setRows] = useState<OutboxRow[]>([])
  const [ready, setReady] = useState(false); const [error, setError] = useState(''); const [query, setQuery] = useState(''); const [lines, setLines] = useState<OfflineCartLine[]>([])
  const [writeAllowed, setWriteAllowed] = useState(false)
  const [method, setMethod] = useState('cash'); const [payment, setPayment] = useState(''); const [reviewed, setReviewed] = useState(false); const [busy, setBusy] = useState(false); const writing = useRef(false); const alive = useRef(true)
  const observedNonce = useRef('')
  useEffect(() => {
    alive.current = true; let running = false; let active = true
    async function refresh() {
      if (running) return; running = true
      try {
        const current = await offlineStorage.lease()
        if (!active) return
        if (!current || !leaseValid(current)) {
          if (current) await offlineStorage.lock()
          if (active) { setLease(null); setItems([]); setRows([]); setLines([]); setWriteAllowed(false) }
          return
        }
        if (tenantId && (current.tenantId !== tenantId || current.branchId !== branchId ||
          userId && current.userId !== userId || membershipId && current.membershipId !== membershipId)) {
          setLease(null); setItems([]); setRows([]); setLines([]); setWriteAllowed(false)
          return
        }
        await offlineStorage.touch(current)
        const catalog = await offlineStorage.catalog(current); const outbox = await offlineStorage.outbox(current)
        if (active) {
          if (observedNonce.current && observedNonce.current !== current.nonce) { setLines([]); setPayment(''); setReviewed(false) }
          observedNonce.current = current.nonce; setLease(current); setItems(catalog); setRows(outbox); setWriteAllowed(offlineWritesAllowed(current))
        }
      } catch { if (active) { setLease(null); setItems([]); setRows([]); setLines([]); setError('No se pudo leer de forma segura la contingencia local. Reconecta y verifica tu sesión.') } }
      finally { running = false; if (active) setReady(true) }
    }
    void refresh(); const timer = window.setInterval(() => void refresh(), 2000)
    const unsubscribe = subscribeToOutbox(() => void refresh())
    return () => { active = false; alive.current = false; submit.current?.abort(); clearInterval(timer); unsubscribe() }
  }, [tenantId, branchId, userId, membershipId])
  useEffect(() => {
    if (!lease || !http || posScope) return
    const abort = new AbortController(); let running = false
    const sync = async () => {
      if (!navigator.onLine || running || abort.signal.aborted) return
      running = true
      try { await synchronizeOutbox(lease, service, http, abort.signal); const updated = await offlineStorage.outbox(lease, true); if (!abort.signal.aborted) setRows(updated) }
      catch { if (!abort.signal.aborted) setError('La cola conserva sus UUID. La sincronización no se pudo confirmar; reconecta, verifica tu sesión y consulta los eventos originales.') }
      finally { running = false }
    }
    const timer = window.setInterval(() => void sync(), 10_000); window.addEventListener('online', sync)
    return () => { abort.abort(); clearInterval(timer); window.removeEventListener('online', sync) }
  // Lease identity stays fixed while touch refreshes its observed clock.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [lease?.nonce, http, service, posScope])
  let total = ''; let invalid = ''
  try { if (lines.length) total = decimalLabel(offlineAmounts(lines, lease?.catalogVersion ?? 1).total, 2) } catch (failure) { invalid = failure instanceof Error ? failure.message : 'Carrito inválido.' }
  const matches = items.filter(item => {
    const p = item.product; if (!p?.isActive) return false
    const text = [p.name, p.internalCode, p.barcode, p.brandOrLaboratory, p.medicine?.normalizedStrength, p.medicine?.dosageForm, ...(p.medicine?.activeIngredients ?? [])].join(' ').toLocaleLowerCase('es-PE')
    return query.trim().length >= 2 && text.includes(query.trim().toLocaleLowerCase('es-PE'))
  }).slice(0, 20)
  async function queue() {
    if (!lease || !writeAllowed || writing.current || !reviewed || !lines.length || invalid) return
    writing.current = true; setBusy(true); setError('')
    try {
      const controller = new AbortController(); submit.current = controller
      if (integrated) await queuePosOfflineSale(lease, lines, method, payment, service, controller.signal)
      else {
        if (navigator.onLine) {
          const access = await service.access(lease.tenantId, lease.branchId, controller.signal)
          if (!access.isAllowed || access.context?.userId !== lease.userId || access.context.membershipId !== lease.membershipId) {
            await offlineStorage.lock()
            throw new Error('El acceso ya no está vigente. La cola original se conserva.')
          }
        }
        await queueOfflineSale(lease, lines, method, payment)
      }
      // The durable event already exists. A later read error must never leave the form ready to resend it.
      if (alive.current) { setLines([]); setPayment(''); setReviewed(false); onQueued?.() }
      try {
        const pending = await offlineStorage.outbox(lease)
        if (alive.current) setRows(pending)
      } catch {
        if (alive.current) setError('La venta quedó guardada como pendiente. Consulta la cola local antes de continuar.')
      }
    } catch (failure) { if (alive.current) setError(failure instanceof Error ? failure.message : 'No se pudo guardar en la cola local.') }
    finally { submit.current = null; writing.current = false; if (alive.current) setBusy(false) }
  }
  const key = lease && checkoutStorageKey(lease.userId, lease.membershipId, lease.tenantId, lease.branchId)
  let pendingOnline = false
  if (integrated && key) {
    try { pendingOnline = localStorage.getItem(key) !== null || localStorage.getItem(legacyConfirmationKey(key)) !== null }
    catch { pendingOnline = true }
  }
  return <Container className="operations contingency-workspace"><PageHeader title={posScope ? 'Punto de venta sin conexión' : 'POS de contingencia'} icon={HardDriveDownload} eyebrow="" />
    <div className="section-heading" role="status">
      <Badge tone={online ? 'info' : 'warning'}>{online ? 'Red detectada · confirmación pendiente del servidor' : 'Sin conexión de red'}</Badge>
      {lease && <span>Preparación hasta <DateText value={new Date(lease.expiresAt).toISOString()} /></span>}
    </div>
    {pendingOnline && <Notice tone="warning">Cobro original por conciliar. Reconecta antes de guardar otra venta.</Notice>}
    {lease && !writeAllowed && <Notice tone="warning">Reconecta para verificar la vigencia antes de guardar otra venta. Los eventos pendientes se conservan.</Notice>}
    {lease && <Notice tone="warning">Las ventas guardadas aquí quedan pendientes. El servidor verifica permisos, caja y existencias al sincronizar. El registro local no es un comprobante fiscal.</Notice>}
    {!ready && <p role="status">Leyendo preparación local…</p>}{error && <p role="alert">{error}</p>}
    {ready && !lease && <DataSection><EmptyState title="No hay una preparación vigente"
      description={posScope ? "Reconecta, verifica tu cuenta y abre tu caja para que el POS prepare la contingencia." : "Ingresa con Google, abre tu caja y prepara la contingencia en la sucursal."}
      action={<Link to="/" className="button primary">Ingresar con conexión</Link>} /></DataSection>}
    {lease && <><Panel><div className="operation-body"><h2>{lease.tenantName} · {lease.branchName}</h2><p>Catálogo preparado <DateText value={new Date(lease.preparedAt).toISOString()} />. Los precios y las cantidades reflejan esa descarga.</p>{!posScope && <Link to={`/boticas/${lease.tenantId}/sucursales/${lease.branchId}/sincronizacion`}>Volver a sincronización</Link>}<Button variant="quiet" disabled={busy} onClick={() => { void offlineStorage.lock().then(() => { setLease(null); setItems([]); setRows([]); setLines([]) }) }}>Bloquear contingencia local</Button></div></Panel>
      <EditorLayout summary={<Panel><div className="operation-body"><h2>Carrito local de contingencia</h2>{!lines.length && <p>Agrega una presentación del catálogo descargado.</p>}{lines.map((line, index) => <section key={line.item.businessProductId + '/' + line.unitId + '/' + (line.priceKind ?? 'retail')}><p>{line.item.product?.name} · {line.item.product?.units.find(unit => unit.productUnitId === line.unitId)?.name}</p><QuantityField label={`Cantidad ${index + 1}`} value={line.quantity} disabled={busy} onChange={event => { setReviewed(false); setLines(current => current.map((row, i) => i === index ? { ...row, quantity: event.target.value } : row)) }} /><Button variant="quiet" disabled={busy} onClick={() => { setReviewed(false); setLines(current => current.filter((_, i) => i !== index)) }}>Quitar línea {index + 1}</Button></section>)}
        {invalid && <p role="alert">{invalid}</p>}{total && <p>Total provisional: S/ {total}</p>}<label>Medio declarado<select value={method} disabled={busy} onChange={event => { setMethod(event.target.value); setReviewed(false) }}>{[['cash', 'Efectivo'], ['yape', 'Yape'], ['plin', 'Plin'], ['card', 'Tarjeta'], ['transfer', 'Transferencia']].map(([v, label]) => <option key={v} value={v}>{label}</option>)}</select></label>
        <MoneyField label="Importe declarado, sin procesamiento externo" value={payment} disabled={busy} onChange={event => { setPayment(event.target.value); setReviewed(false) }} /><label><input type="checkbox" disabled={busy} checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Revisé el importe y autorizo guardar este evento pendiente y sincronizarlo al recuperar conexión con esta misma cuenta verificada. No es una confirmación del servidor.</label><FormFooter><Button disabled={busy || !writeAllowed || pendingOnline || !reviewed || !total || Boolean(invalid)} onClick={() => void queue()}>Guardar una vez en outbox local</Button></FormFooter>
      </div></Panel>}>
      <Panel><div className="operation-body offline-catalog"><h2>Catálogo descargado</h2><SmartSearch label="Buscar en catálogo descargado" placeholder="Nombre o código en este equipo" onClear={() => setQuery('')} value={query} onChange={event => setQuery(event.target.value)} />
        {query.trim().length >= 2 && !matches.length && <p>No hay coincidencias en el catálogo descargado.</p>}
        <div className="offline-catalog-list">{matches.map(item => <section className="workflow-context" key={item.businessProductId}><h3>{item.product?.name}</h3>{item.product?.medicine && <p>{item.product.medicine.activeIngredients.join(' + ')} · {item.product.medicine.normalizedStrength} · {item.product.medicine.dosageForm}</p>}<p>Precio por unidad base: S/ {decimalLabel(item.product!.retailPrice, 2)} · stock orientativo base: {item.stock && decimalLabel(item.stock.sellableStockBase)}</p>
          {item.product?.units.filter(unit => unit.isActive).flatMap(unit => (lease.catalogVersion === 2 ? ['retail', 'wholesale'] as const : ['retail'] as const).flatMap(priceKind => {
            const price = priceFor(priceKind, lease.catalogVersion === 2 ? unit.presentationPrice : undefined, unit.conversionToBase,
              priceKind === 'retail' ? item.product!.retailPrice : item.product!.wholesalePrice)
            if (!price) return []
            return <Button key={unit.productUnitId + '/' + priceKind} variant="secondary"
              disabled={busy || lines.some(line => line.item.businessProductId === item.businessProductId && line.unitId === unit.productUnitId && (line.priceKind ?? 'retail') === priceKind)}
              onClick={() => { setReviewed(false); setLines(current => [...current, { item, unitId: unit.productUnitId, quantity: '1', priceKind }]) }}>
              {unit.name}{lease.catalogVersion === 2 && ` · ${priceKind === 'retail' ? 'minorista' : 'mayorista'} · S/ ${decimalLabel(price.amount)} / ${price.review ? 'presentación' : 'base'}`}
            </Button>
          }))}</section>)}</div>
      </div></Panel>
      </EditorLayout>
      <DataSection tabs={<h2>Cola de esta cuenta y sucursal</h2>}><OutboxTable rows={rows} /></DataSection></>}
  </Container>
}
