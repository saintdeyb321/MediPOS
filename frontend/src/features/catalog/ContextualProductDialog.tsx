import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { PackagePlus } from 'lucide-react'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { tenantKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { Modal } from '../../shared/ui/Modal'
import { PageControls } from '../../shared/ui/PageControls'
import { SmartSearch, TextField } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { catalogApi } from './api'
import type { GlobalProduct, ProductDetail } from './api'
import { AdoptProductForm, CreateProductForm } from './CreateProductForm'
import { GlobalReferenceCards } from './GlobalReferenceTable'
import { UnitEditor } from './ProductDetailPanel'
import { useCatalogWrite } from './useCatalogWrite'
import { useCategories } from './useCategories'
import './catalog.css'

export function ContextualProductDialog({ open, close, onSelectProduct, initialSearch = '' }: {
  open: boolean; close: () => void; onSelectProduct: (detail: ProductDetail) => void; initialSearch?: string
}) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [mode, setMode] = useState<'digemid' | 'medicine' | 'retail'>('digemid')
  const [reference, setReference] = useState<GlobalProduct | null>(null)
  const [draft, setDraft] = useState(initialSearch)
  const [search, setSearch] = useState(initialSearch.trim())
  const [offset, setOffset] = useState(0)
  const [recoveryCode, setRecoveryCode] = useState('')
  const [epoch, setEpoch] = useState(0)
  const write = useCatalogWrite(() => undefined, () => setEpoch(value => value + 1))
  const categories = useCategories()
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) }, open)
  const results = useQuery({ queryKey: tenantKey(w, 'digemid-unadopted', w.session.userId, w.access.membershipId, search, offset),
    queryFn: ({ signal }) => catalogApi(http!).global(w, offset, 20, signal, search, true),
    enabled: Boolean(http && open && mode === 'digemid' && !reference && search.length >= 2), staleTime: 0 })
  const saved = write.notice && !write.pending ? write.observed : null

  function reset() {
    write.clearFeedback(); setReference(null); setMode('digemid'); setEpoch(value => value + 1); setRecoveryCode(''); close()
  }
  return <Modal open={open || write.pending} title="Incorporar producto al catálogo" icon={PackagePlus} size="lg"
    dockedActions onClose={reset} busy={write.busy} recovery={write.pending}>
    <div className="catalog-body">
      <p className="form-support">El alta guarda el producto en el catálogo. Las existencias se registran al confirmar la compra.</p>
      {write.error != null && <ApiErrorState error={write.error} />}
      {write.pending && !write.busy && <div className="operation-body">
        <Button variant="secondary" onClick={() => void write.consult()}>Consultar operación original</Button>
        {write.canAcknowledge && write.observed && <>
          <p>{write.observed.product.name} · {write.observed.product.internalCode}</p>
          <TextField label="Código interno verificado" value={recoveryCode} onChange={event => setRecoveryCode(event.target.value)} />
          <Button disabled={recoveryCode.trim() !== write.observed.product.internalCode} onClick={() => write.acknowledge(recoveryCode)}>Confirmar conciliación del producto</Button>
        </>}
      </div>}
      {saved ? <>
        <h3>{saved.product.name}</h3>
        {!saved.units.some(unit => unit.isActive && unit.isBaseUnit) && <UnitEditor key={epoch} detail={saved} write={write} />}
        <Button disabled={!saved.product.isActive || !saved.units.some(unit => unit.isActive && unit.isBaseUnit)} onClick={() => { onSelectProduct(saved); reset() }}>Usar en la compra</Button>
      </> : !write.pending && <>
        <div className="operation-actions">
          <Button variant="quiet" aria-pressed={mode === 'digemid'} onClick={() => { setMode('digemid'); setReference(null) }}>DIGEMID</Button>
          <Button variant="quiet" aria-pressed={mode === 'medicine'} onClick={() => setMode('medicine')}>Medicamento manual</Button>
          <Button variant="quiet" aria-pressed={mode === 'retail'} onClick={() => setMode('retail')}>Venta general</Button>
        </div>
        {mode === 'digemid' && !reference ? <>
          <SmartSearch label="Buscar referencias DIGEMID no incorporadas" value={draft} maxLength={128} onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />
          {results.isError && <ApiErrorState error={results.error} retry={() => void results.refetch()} />}
          {search.length >= 2 && results.isFetching && <p role="status">Consultando DIGEMID…</p>}
          {search.length >= 2 && !results.isError && draft.trim() === search && results.data && (results.data.length
            ? <GlobalReferenceCards rows={results.data} select={row => <Button variant="secondary" onClick={() => setReference(row)}>Elegir {row.name}</Button>} />
            : <p>Sin referencias nuevas que coincidan.</p>)}
          {search.length >= 2 && <PageControls size={20} offset={offset} count={results.data?.length} busy={results.isFetching} change={setOffset} />}
        </> : categories.isError ? <ApiErrorState error={categories.error} retry={() => void categories.refetch()} /> : categories.data && (
          mode === 'digemid' && reference ? <AdoptProductForm product={reference} category={categories.data.find(row => row.id === reference.categoryId)?.name} write={write} />
            : <CreateProductForm key={`${mode}/${epoch}`} categories={categories.data} type={mode === 'medicine' ? 'medicine' : 'retail'} write={write} />)}
      </>}
    </div>
  </Modal>
}
