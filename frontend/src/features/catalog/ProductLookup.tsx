import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { scopedKey, tenantKey } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { SmartSearch } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { catalogApi } from './api'
import type { ProductDetail } from './api'
import type { ProductChoice } from './InlineProductLookup'

// Purchases may select an active product with zero stock; no POS availability guard here.
function useProductDetail(id: string, administrative = false) {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const scope = w.branchId ? { tenantId: w.tenantId, branchId: w.branchId } : null
  const keys = [w.session.userId, w.access.membershipId, id]
  return useQuery({ queryKey: !administrative && scope ? scopedKey(scope, 'catalog-detail', ...keys) : tenantKey(w, 'catalog-detail', ...keys),
    queryFn: ({ signal }) => {
      if (!http) throw new ApiError(0, 'client.https_required')
      if (administrative) return catalogApi(http).ownerDetail(w, id, signal)
      if (!scope) throw new ApiError(403, 'access.branch_required')
      return catalogApi(http).detail(scope, id, signal)
    },
    enabled: Boolean(http && id && (administrative || scope)), retry: false, staleTime: 30_000, refetchOnWindowFocus: false })
}
function ProductName({ id, name, onSelect }: { id: string; name: string; onSelect?: (product: ProductChoice) => void }) {
  return onSelect ? <button type="button" className="text-link" onClick={() => onSelect({ id, name })}
    aria-label={`Filtrar por ${name}`}>{name}</button> : <span>{name}</span>
}

type ProductLabelProps = { id: string; name?: string | null; administrative?: boolean; onSelect?: (product: ProductChoice) => void }

export function ProductLabel({ name, ...props }: ProductLabelProps) {
  if (name === undefined) return <LegacyProductLabel {...props} />
  return name === null ? <span>Nombre no disponible</span> : <ProductName {...props} name={name} />
}

function LegacyProductLabel({ id, administrative, onSelect }: ProductLabelProps) {
  const detail = useProductDetail(id, administrative)
  if (detail.isError) return <span>Nombre no disponible <Button variant="quiet" onClick={() => void detail.refetch()}>Consultar nombre</Button></span>
  const product = detail.data?.product
  return product ? <ProductName id={id} name={product.name} onSelect={onSelect} /> : <span>Consultando nombre…</span>
}
export function ProductLookup({ onSelect, disabled = false, administrative = false, initialProductId = '' }: {
  onSelect: (detail: ProductDetail) => void; disabled?: boolean; administrative?: boolean; initialProductId?: string
}) {
  const w = useTenantWorkspace(); const { http } = useRuntime()
  const [text, setText] = useState(''); const [query, setQuery] = useState(''); const [selected, setSelected] = useState(initialProductId)
  const draft = text.trim()
  const target = draft.length >= 2 ? draft : ''
  const searching = target !== query
  useDebouncedCommit(target, query, () => setQuery(target), Boolean(http) && !disabled)
  const scope = w.branchId ? { tenantId: w.tenantId, branchId: w.branchId } : null
  const keys = [w.session.userId, w.access.membershipId, target]
  const results = useQuery({ queryKey: !administrative && scope ? scopedKey(scope, 'product-search', ...keys, 'receipt-picker') : tenantKey(w, 'catalog-lookup', ...keys),
    queryFn: async ({ signal }) => {
      if (!http) throw new ApiError(0, 'client.https_required')
      const api = catalogApi(http)
      if (administrative) return (await api.list(w, 0, 20, signal, { text: query, categoryId: '', status: 'active' }))
        .map(product => ({ businessProductId: product.id, name: product.name, internalCode: product.internalCode }))
      if (!scope) throw new ApiError(403, 'access.branch_required')
      return (await api.search(scope, query, 20, signal)).directMatches
    },
    enabled: Boolean(http && target && !searching && (administrative || scope)), retry: false, staleTime: 30_000, refetchOnWindowFocus: false })
  const detail = useProductDetail(selected, administrative)
  return <section aria-label="Buscar producto existente">
    <form onSubmit={event => { event.preventDefault(); if (!disabled && http && searching) setQuery(target) }}>
      <SmartSearch label="Buscar producto por nombre, ingrediente o código" placeholder="Nombre, ingrediente o código" value={text} maxLength={256}
        onChange={event => { setSelected(''); setText(event.target.value) }} onClear={() => { setSelected(''); setText('') }} disabled={disabled || !http} />
    </form>
    {target && (searching || results.isFetching) && <p role="status">Buscando productos…</p>}
    {!searching && results.isError && <ApiErrorState error={results.error} title="No pudimos buscar productos" retry={() => void results.refetch()} />}
    {target && !searching && results.data && !results.isError && <>
      {!results.data.length && <p role="status">Sin coincidencias directas.</p>}
      <ul>{results.data.map(row => <li key={row.businessProductId}>{row.name} · {row.internalCode} <Button variant="quiet" disabled={disabled} onClick={() => setSelected(row.businessProductId)}>Consultar {row.name}</Button></li>)}</ul></>}
    {selected && detail.isFetching && <p>Consultando producto…</p>}
    {selected && detail.isError && <ApiErrorState error={detail.error} retry={() => void detail.refetch()} title="No pudimos consultar el producto" />}
    {detail.data && !detail.isError && !detail.isFetching && <><p>{detail.data.product.name} · {detail.data.product.internalCode}</p>
      <Button disabled={disabled || !detail.data.product.isActive} onClick={() => onSelect(detail.data)}>Usar producto consultado</Button></>}
  </section>
}
