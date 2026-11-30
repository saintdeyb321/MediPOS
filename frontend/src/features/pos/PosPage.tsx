import { useContext, useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { scopedKey } from '../../shared/api/contracts'
import { ShoppingBasket } from 'lucide-react'
import { decimalLabel } from '../../shared/api/decimal'
import { useRuntime, useWorkspace } from '../access'
import { CashAge, CashManagement, useCashSession } from '../cash'
import { useSearchParams } from 'react-router'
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
  const direct = usePostedDocument(`medipos-checkout-v1/${w.session.userId}/${w.access.membershipId}/${w.tenantId}/${w.branchId}`,
    (id, signal) => salesApi(http!).recoverCheckout(w, id, signal), Boolean(http))
  const legacy = ['sale', 'draftPending', 'savingDraft', 'confirmPending', 'voidPending'].some(key => parameters.has(key))
  const useDirect = Boolean(direct.pending) || (!legacy && import.meta.env.VITE_MB02_DIRECT_POSTING === 'true')
  const legacyWrite = ['draftPending', 'savingDraft', 'confirmPending', 'voidPending'].some(key => parameters.has(key))
  const [localLines, setLocalLines] = useState<CartLine[]>([])
  const memory = useContext(VolatileCartContext)
  const isolated = useState(emptyCart)
  const [cart, setCart] = memory ?? isolated
  const cash = useCashSession()
  const drawer = cash.session?.cashSessionId ?? null
  const drawerKnown = cash.query.isSuccess && !cash.query.isFetching && !cash.uncertain && !parameters.has('closingCash')
  useEffect(() => {
    if (useDirect && drawerKnown) setCart(previous => observeDrawer(previous, drawer))
  }, [useDirect, drawerKnown, drawer, setCart])
  const lines = useDirect ? (drawerKnown ? observeDrawer(cart, drawer) : cart).lines : localLines
  const setLines = useDirect ? (next: CartLine[]) => setCart({ cashId: drawer, lines: next }) : setLocalLines
  const [message, setMessage] = useState('')
  const cartIssue = cartError(lines)
  const total = cartIssue ? null : estimateTotal(lines)
  const closingCash = parameters.has('closingCash')
  const draft = useSaleDraft(localLines, setLocalLines, cash.query.isFetching || cash.pending || cash.uncertain || closingCash ? null : cash.session)
  const locked = useDirect ? Boolean(direct.pending) || direct.busy || !drawerKnown || !http : draft.locked
  function openConfirmedSale(id: string) {
    setCart(emptyCart)
    setParameters({ sale: id }, { replace: true })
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
  return (
    <section className="pos-workbench" aria-label="Venta en sucursal">
      <PosHeader status={<><Badge tone={cash.uncertain || cash.query.isError || closingCash ? 'warning' : cash.session ? 'success' : 'neutral'}>{cash.query.isPending ? 'Consultando caja' : closingCash ? 'Cierre por conciliar' : cash.uncertain ? 'Apertura por conciliar' : cash.query.isError ? 'Caja sin verificar' : cash.session ? 'Caja abierta' : 'Caja cerrada'}</Badge>{cash.session && <CashAge openedAt={cash.session.openedAt} compact />}{draft.checkoutPending && <Badge tone="warning">Venta por conciliar</Badge>}</>} />
      <a href="#carrito" className="button secondary mobile-cart-link"><ShoppingBasket size={17} aria-hidden="true" /><span>Ver carrito · {lines.length} líneas</span>
        {lines.length > 0 && total && <strong>Estimado S/ {decimalLabel(total, 2)}</strong>}</a>
      <div className="pos-layout"><div id="buscador-pos"><ProductSearchPanel onSelect={select} disabled={locked} /></div>
        <div className="pos-sale"><SaleCartPanel lines={lines} total={total} error={cartIssue} change={changeCart} disabled={locked} message={message} /><div className="ticket-actions"><CashManagement cash={cash} embedded blocked={Boolean(direct.pending) || direct.busy || draft.checkoutPending || draft.preparing} />{useDirect ? <DirectPaymentPanel key={drawer ?? 'closed'} direct={direct} lines={lines} cashId={drawerKnown && !cash.query.isFetching ? drawer : null} open={legacyWrite ? undefined : openConfirmedSale} /> : <><SaleCheckoutPanel draft={draft} canStartPayment={Boolean(cash.session && !cash.uncertain && !closingCash)} /><SaleDraftPanel draft={draft} /></>}</div></div></div>
    </section>
  )
}
