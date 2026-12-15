import { invalidateWorkspaceReads } from '../../shared/api/workspaceFreshness'
import { ApiError } from '../../shared/api/http'
import { checkoutStorageKey, isTransportLoss, legacyConfirmationKey, posOfflineEnabled } from '../../shared/api/posOffline'
import { OfflinePosFallback, lockOfflineAuthority, useAutomaticPosPreparation } from '../offline'
import { useContext, useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { scopedKey } from '../../shared/api/contracts'
import { ShoppingBasket } from 'lucide-react'
import { decimalLabel } from '../../shared/api/decimal'
import { isUuid, useRuntime, useWorkspace } from '../access'
import { CashAge, CashManagement, useCashSession } from '../cash'
import { Link, useSearchParams } from 'react-router'
import { Badge } from '../../shared/ui/Badge'
import { PosHeader } from './PosHeader'
import { VolatileCartContext, emptyCart, observeDrawer } from './volatileCart'
import { DirectPaymentPanel } from './DirectPaymentPanel'
import { usePostedDocument } from '../../shared/api/usePostedDocument'
import { salesApi } from './sales.api'
import { ProductSearchPanel } from './ProductSearchPanel'
import { SaleCartPanel } from './SaleCartPanel'
import type { ProductSelection } from './productSelection'
import { addSelection, cartError, estimateTotal, lineKey } from './cart'
import type { CartLine } from './cart'
import { useSaleDraft } from './useSaleDraft'
import { SaleDraftPanel } from './SaleDraftPanel'
import { SaleCheckoutPanel } from './SaleCheckoutPanel'
import './pos.css'

export function PosPage() {
  const { tenantId, branchId, session, access } = useWorkspace()
  return <PosWorkspace key={`${session.userId}/${access.membershipId}/${tenantId}/${branchId}`} />
}

function PosWorkspace() {
  const w = useWorkspace(); const { http } = useRuntime()
  const queries = useQueryClient()
  const [parameters, setParameters] = useSearchParams()
  const cash = useCashSession()
  const checkoutKey = checkoutStorageKey(w.session.userId, w.access.membershipId, w.tenantId, w.branchId)
  const direct = usePostedDocument(checkoutKey,
    (id, signal) => salesApi(http!).recoverCheckout(w, id, signal), Boolean(http) && (!posOfflineEnabled() || !isTransportLoss(cash.query.error)))
  const legacy = ['sale', 'draftPending', 'savingDraft', 'confirmPending', 'voidPending'].some(key => parameters.has(key))
  const useDirect = Boolean(direct.pending) || (!legacy && import.meta.env.VITE_MB02_DIRECT_POSTING === 'true')
  const legacyWrite = ['draftPending', 'savingDraft', 'confirmPending', 'voidPending'].some(key => parameters.has(key))
  const [localLines, setLocalLines] = useState<CartLine[]>([])
  const memory = useContext(VolatileCartContext)
  const isolated = useState(emptyCart)
  const [cart, setCart] = memory ?? isolated
  const drawer = cash.session?.cashSessionId ?? null
  const refetchCash = cash.query.refetch
  useEffect(() => {
    if (!posOfflineEnabled()) return
    const offline = () => void refetchCash()
    window.addEventListener('offline', offline)
    return () => window.removeEventListener('offline', offline)
  }, [refetchCash])
  const drawerKnown = cash.query.isSuccess && !cash.query.isFetching && !cash.pending && !cash.uncertain && !parameters.has('closingCash')
  useEffect(() => {
    if (useDirect && drawerKnown) setCart(previous => observeDrawer(previous, drawer))
  }, [useDirect, drawerKnown, drawer, setCart])
  const lines = useDirect ? (drawerKnown ? observeDrawer(cart, drawer) : cart).lines : localLines
  const setLines = useDirect ? (next: CartLine[]) => setCart({ cashId: drawer, lines: next }) : setLocalLines
  const [message, setMessage] = useState('')
  const cartIssue = cartError(lines)
  const total = cartIssue ? null : estimateTotal(lines)
  const closingCash = parameters.has('closingCash')
  let originalLegacySale: string | null = null
  if (posOfflineEnabled() && !legacy) {
    try { originalLegacySale = localStorage.getItem(legacyConfirmationKey(checkoutKey)) } catch { /* Denied storage cannot authorize a write. */ }
  }
  const canPrepare = !legacy && !cash.uncertain && !cash.pending && !closingCash && !direct.pending && !direct.busy
  const preparedUntil = useAutomaticPosPreparation(canPrepare ? drawer : null)
  const lockLease = posOfflineEnabled() && (drawerKnown && !drawer ||
    cash.query.error instanceof ApiError && [401, 403].includes(cash.query.error.status))
  useEffect(() => { if (lockLease) lockOfflineAuthority() }, [lockLease])
  const draft = useSaleDraft(localLines, setLocalLines, cash.query.isFetching || cash.pending || cash.uncertain || closingCash ? null : cash.session)
  const locked = useDirect ? Boolean(direct.pending) || direct.busy || !drawerKnown || !http : draft.locked
  function openConfirmedSale(id: string) {
    setCart(emptyCart)
    setParameters({ sale: id }, { replace: true })
    void invalidateWorkspaceReads(queries, w.tenantId, [w.branchId], ['stock-availability', 'home-dashboard', 'branch-overview'])
    for (const resource of ['stock', 'inventory-lots', 'inventory-expiring', 'product-search', 'current-cash']) {
      void queries.invalidateQueries({ queryKey: scopedKey(w, resource) })
    }
  }
  function changeCart(next: CartLine[]) {
    if (new Set(next.map(lineKey)).size !== next.length) { setMessage('Esta presentación ya está en el carrito. Ajusta su cantidad sin duplicar la línea.'); return }
    setLines(next); setMessage('Carrito actualizado.')
  }
  function select(selection: ProductSelection) {
    if (locked) return
    try { setLines(addSelection(lines, selection)); setMessage(`${selection.product.name} agregado al carrito.`) }
    catch (error) { setMessage(error instanceof Error ? error.message : 'Revisa el carrito antes de agregar.') }
  }
  return <OfflinePosFallback embedded error={!legacy && !cash.uncertain && !closingCash ? cash.query.error : null}
    userId={w.session.userId} membershipId={w.access.membershipId} onQueued={() => setCart(emptyCart)} retry={() => void refetchCash()} fallback={
    <section className="pos-workbench" aria-label="Venta en sucursal">
      {isUuid(originalLegacySale) && <Link to={w.base + '/ventas?sale=' + originalLegacySale + '&confirmPending=1'}>
        Consultar la confirmación original
      </Link>}
      <PosHeader status={<><Badge tone={cash.uncertain || cash.query.isError || closingCash ? 'warning' : cash.session ? 'success' : 'neutral'}>{cash.query.isPending ? 'Consultando caja' : closingCash ? 'Cierre por conciliar' : cash.uncertain ? 'Apertura por conciliar' : cash.query.isError ? 'Caja sin verificar' : cash.session ? 'Caja abierta' : 'Caja cerrada'}</Badge>{cash.session && <CashAge openedAt={cash.session.openedAt} compact />}{draft.checkoutPending && <Badge tone="warning">Venta por conciliar</Badge>}{preparedUntil && <Badge tone="neutral">Contingencia preparada</Badge>}</>} />
      <a href="#carrito" className="button secondary mobile-cart-link" onClick={event => { event.preventDefault(); document.getElementById('carrito')?.focus() }}><ShoppingBasket size={17} aria-hidden="true" /><span>Ver carrito · {lines.length} líneas</span>
        {lines.length > 0 && total && <strong>Estimado S/ {decimalLabel(total, 2)}</strong>}</a>
      <div className="pos-layout"><div id="buscador-pos" tabIndex={-1}><ProductSearchPanel onSelect={select} disabled={locked} /></div>
        <div className="pos-sale"><SaleCartPanel lines={lines} total={total} error={cartIssue} change={changeCart} disabled={locked} message={message} /><div className="ticket-actions"><CashManagement cash={cash} embedded blocked={Boolean(direct.pending) || direct.busy || draft.checkoutPending || draft.preparing} />{useDirect ? <DirectPaymentPanel key={drawer ?? 'closed'} direct={direct} lines={lines} cashId={drawer} cashVerified={drawerKnown} open={legacyWrite ? undefined : openConfirmedSale} /> : <><SaleCheckoutPanel draft={draft} canStartPayment={Boolean(cash.session && !cash.uncertain && !closingCash)} /><SaleDraftPanel draft={draft} /></>}</div></div></div>
    </section>} />
}
