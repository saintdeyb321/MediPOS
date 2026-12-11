import { useEffect, useId, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Pill, Package } from 'lucide-react'
import { catalogApi } from '../catalog'
import type { ProductMatch } from '../catalog'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { scopedKey } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { Panel } from '../../shared/ui/Panel'
import { SmartSearch } from '../../shared/ui/TextField'
import { EmptyState, LoadingState } from '../../shared/ui/States'
import { Notice } from '../../shared/ui/Notice'
import type { ProductSelection } from './productSelection'
import { useProductSearch } from './useProductSearch'
import { PosCatalogBrowser } from './PosCatalogBrowser'
import { PosProductCard } from './PosProductCard'
import { ProductChoice } from './ProductChoice'
import { Modal } from '../../shared/ui/Modal'

function focusBarcodeResult(products: readonly ProductMatch[], barcode: string, searchId: string) {
  const exact = products.filter(product => product.barcode === barcode)
  if (exact.length !== 1) return ''
  const id = exact[0]!.businessProductId
  const button = document.getElementById(`${searchId}-${id}`)
  button?.focus()
  return button && document.activeElement === button ? id : ''
}

export function ProductSearchPanel({ onSelect, disabled }: { onSelect: (selection: ProductSelection) => void; disabled?: boolean }) {
  const [input, setInput] = useState('')
  const searchId = useId()
  const focusAfterScan = useRef('')
  const scanProduct = useRef('')
  const resumeScanning = useRef(false)
  useEffect(() => {
    const frame = window.requestAnimationFrame(() => {
      const field = document.getElementById(searchId)
      if (field && document.activeElement === document.body && !field.matches(':disabled') && !document.querySelector('dialog[open]')) field.focus({ preventScroll: true })
    })
    return () => window.cancelAnimationFrame(frame)
  }, [searchId])
  const [choice, setChoice] = useState<ProductMatch | null>(null)
  const w = useWorkspace()
  const { http } = useRuntime()
  const availability = useQuery({
    queryKey: scopedKey(w, 'product-search', w.session.userId, w.access.membershipId, 'sale-selection', choice?.businessProductId ?? ''),
    queryFn: ({ signal }) => catalogApi(http!).posProduct(w, choice!.businessProductId, signal),
    enabled: choice !== null && Boolean(http),
    staleTime: 0,
    retry: false,
    refetchOnWindowFocus: false,
  })
  const { query, ready, text, connected, searchNow } = useProductSearch(input)
  const matches = query.data?.directMatches ?? []
  useEffect(() => {
    if (!ready || query.isFetching || !query.isSuccess || focusAfterScan.current !== text) return
    focusAfterScan.current = ''
    if (document.activeElement?.id !== searchId || document.querySelector('dialog[open]')) return
    scanProduct.current = focusBarcodeResult(query.data.directMatches, text, searchId)
  }, [query.data, query.isFetching, query.isSuccess, ready, searchId, text])
  useEffect(() => {
    if (choice || !resumeScanning.current) return
    resumeScanning.current = false
    const frame = window.requestAnimationFrame(() => {
      const field = document.getElementById(searchId)
      if (field instanceof HTMLInputElement && !field.disabled && !document.querySelector('dialog[open]')) {
        field.focus({ preventScroll: true })
        field.select()
      }
    })
    return () => window.cancelAnimationFrame(frame)
  }, [choice, searchId])
  function addToTicket(selection: ProductSelection) {
    onSelect(selection)
    resumeScanning.current = scanProduct.current === selection.product.businessProductId
    scanProduct.current = ''
    setChoice(null)
  }
  return (
    <Panel className="product-workspace" aria-label="Búsqueda y resultados">
      <div className="pos-search"><SmartSearch id={searchId} label="Buscar producto" placeholder="Nombre, principio activo o código de barras" maxLength={128} value={input} onClear={() => { focusAfterScan.current = ''; scanProduct.current = ''; setInput('') }}
        disabled={!connected || disabled} onChange={event => { focusAfterScan.current = ''; scanProduct.current = ''; setInput(event.target.value) }}
        onKeyDown={event => {
          if (event.key !== 'Enter' || event.nativeEvent.isComposing || !text || disabled) return
          event.preventDefault()
          if (ready && query.isSuccess && !query.isFetching) scanProduct.current = focusBarcodeResult(matches, text, searchId)
          else { focusAfterScan.current = text; searchNow() }
        }}
        hint={!connected ? 'Requiere conexión HTTPS.' : undefined} /></div>
      <div className="product-results" aria-busy={Boolean(text) && (!ready || query.isFetching)}>
        {!text ? <PosCatalogBrowser select={setChoice} disabled={disabled} /> :
          !ready || query.isPending || query.isFetching ? <LoadingState label="Buscando productos…" /> :
          query.isError ? <ApiErrorState error={query.error} title="No pudimos buscar productos" retry={() => void query.refetch()} /> :
          matches.length === 0 ? <EmptyState title="Sin coincidencias en esta sucursal" description="No encontramos productos del negocio para esta búsqueda. Prueba otro nombre o código." /> :
          <><p className="product-count" role="status">{matches.length} {matches.length === 1 ? 'coincidencia directa' : 'coincidencias directas'} en esta sucursal</p>
            <ul className="pos-product-grid">{matches.map(product => <PosProductCard key={product.businessProductId}
              product={product} actionId={`${searchId}-${product.businessProductId}`} disabled={disabled} select={setChoice} />)}</ul></>}
      </div>
      {ready && query.isSuccess && !query.isFetching && text && query.data.equivalentInBranch.length > 0 && <section aria-label="Coincidencias estructuradas en esta sucursal">
        <h3>Coincidencias estructuradas · misma sucursal</h3><p>No son recomendaciones médicas ni sustitución terapéutica automática. Revisa composición, forma y concentración documentadas.</p>
        <ul className="pos-product-grid">{query.data.equivalentInBranch.map(({ product }) => <PosProductCard key={product.businessProductId}
          product={product} disabled={disabled} select={setChoice} />)}</ul>
      </section>}
      {ready && query.isSuccess && !query.isFetching && text && query.data.otherBranchAvailability.length > 0 && <section aria-label="Disponibilidad en otras sucursales"><h3>Otras sucursales · solo consulta</h3><ul>{query.data.otherBranchAvailability.map(row => <li key={row.branchId + row.businessProductId}>{[...matches, ...query.data.equivalentInBranch.map(v => v.product)].find(p => p.businessProductId === row.businessProductId)?.name ?? 'Producto relacionado'} · {row.branchName} · {decimalLabel(row.quantityAvailableBase)} base. No se puede agregar este stock al ticket de la sede actual.</li>)}</ul></section>}
      <Modal open={choice !== null} size="lg" dockedActions icon={choice?.productType === 'medicine' ? Pill : Package} title="Agregar al ticket" onClose={() => setChoice(null)}>
        {choice && (availability.isFetching && !availability.data ? <LoadingState label="Verificando disponibilidad en esta sucursal…" />
          : availability.isError ? <ApiErrorState error={availability.error} title="Disponibilidad no confirmada" retry={http ? () => void availability.refetch() : undefined} />
          : availability.data ? <ProductChoice key={choice.businessProductId} product={availability.data} disabled={disabled} verifying={availability.isFetching} onSelect={addToTicket} />
          : availability.isSuccess ? <Notice tone="warning">El producto ya no está activo en esta sucursal.</Notice>
          : <Notice tone="warning">Disponibilidad no confirmada.</Notice>)}
      </Modal>
    </Panel>
  )
}
