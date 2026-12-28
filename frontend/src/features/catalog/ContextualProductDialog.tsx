import { useEffect, useEffectEvent, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { CircleCheck, PackagePlus } from 'lucide-react'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { tenantKey } from '../../shared/api/contracts'
import { Button } from '../../shared/ui/Button'
import { Modal } from '../../shared/ui/Modal'
import { PageControls } from '../../shared/ui/PageControls'
import { SmartSearch, TextField } from '../../shared/ui/TextField'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'
import { catalogApi } from './api'
import type { GlobalProduct, ProductDetail } from './api'
import { CreateProductForm } from './CreateProductForm'
import { GlobalReferenceCards } from './GlobalReferenceTable'
import { UnitEditor } from './ProductDetailPanel'
import { useCatalogWrite } from './useCatalogWrite'
import { useCategories } from './useCategories'
import './catalog.css'

export function ContextualProductDialog({ open, close, onSelectProduct, onRegisterStock, source: entry, initialSearch = '' }: {
  open: boolean; source: 'digemid' | 'manual' | 'guided'; close: () => void; onSelectProduct: (detail: ProductDetail) => void; initialSearch?: string
  onRegisterStock?: (detail: ProductDetail) => void
}) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const [type, setType] = useState<'medicine' | 'retail'>('retail')
  const [choice, setChoice] = useState<'digemid' | 'manual'>('manual')
  const guided = entry === 'guided'
  const source = guided ? choice : entry
  const [reference, setReference] = useState<GlobalProduct | null>(null)
  const [draft, setDraft] = useState(initialSearch)
  const [search, setSearch] = useState(initialSearch.trim())
  const [offset, setOffset] = useState(0)
  const [recoveryCode, setRecoveryCode] = useState('')
  const [checking, setChecking] = useState(false)
  const write = useCatalogWrite(() => undefined)
  const categories = useCategories()
  const capabilities = useQuery({ queryKey: tenantKey(w, 'catalog-capabilities', w.session.userId, w.access.membershipId),
    queryFn: ({ signal }) => catalogApi(http!).capabilities(w, signal), enabled: Boolean(http && open), retry: false })
  useDebouncedCommit(draft.trim(), search, () => { setSearch(draft.trim()); setOffset(0) }, open)
  const results = useQuery({ queryKey: tenantKey(w, 'digemid-adoption', w.session.userId, w.access.membershipId, search, offset),
    queryFn: ({ signal }) => catalogApi(http!).global(w, offset, 20, signal, search, false, true),
    enabled: Boolean(http && open && source === 'digemid' && !reference && search.length >= 2), staleTime: 0 })
  const saved = write.confirmed && !write.pending ? write.observed : null
  const recovering = write.pending && (!write.busy || checking)

  function reset() {
    write.clearFeedback(); setReference(null); setType('retail'); setChoice('manual'); setRecoveryCode('')
    setDraft(initialSearch); setSearch(initialSearch.trim()); setOffset(0); close()
  }
  const acceptSavedProduct = useEffectEvent(() => {
    if (saved && saved.product.isActive && saved.units.some(unit => unit.isActive && unit.isBaseUnit)) {
      onSelectProduct(saved); reset()
    }
  })
  useEffect(() => {
    if (!guided || !open || !saved || onRegisterStock) return
    let current = true
    queueMicrotask(() => { if (current) acceptSavedProduct() })
    return () => { current = false }
  }, [guided, open, saved, onRegisterStock])
  if (saved && onRegisterStock && saved.units.some(unit => unit.isActive && unit.isBaseUnit)) return <Modal key="registered" open={open}
    title="Producto registrado" icon={CircleCheck} size="sm" onClose={reset} footer={<>
      <Button disabled={write.locked || !saved.product.isActive} onClick={() => { reset(); onRegisterStock(saved) }}>Registrar existencias</Button>
      <Button variant="secondary" onClick={() => { onSelectProduct(saved); reset() }}>Listo</Button>
    </>}>
    <div className="catalog-body"><h3>{saved.product.name}</h3><p role="status">Producto guardado correctamente.</p><p>Sin existencias registradas.</p></div>
  </Modal>
  return <Modal open={open || write.pending} title={recovering ? 'Resultado del registro' : guided ? 'Nuevo producto' : source === 'digemid' ? 'Producto desde DIGEMID' : 'Producto manual'} icon={PackagePlus}
    size={recovering || source === 'manual' && type === 'retail' ? 'sm' : reference || source === 'manual' ? 'lg' : 'md'}
    dockedActions compactFeedback onClose={reset} busy={write.busy} recovery={write.pending}
    footer={recovering && <Button variant="secondary" disabled={write.busy} onClick={() => {
      setChecking(true); void write.consult().finally(() => setChecking(false))
    }}>Comprobar resultado</Button>}>
    <div className="catalog-body">
      {write.error != null && <ApiErrorState error={write.error} />}
      {recovering && <div className="operation-body">
        <p>Comprueba el producto registrado antes de continuar.</p>
        {write.canAcknowledge && write.observed && <>
          <p>{write.observed.product.name} · {write.observed.product.internalCode}</p>
          <TextField label="Código interno verificado" value={recoveryCode} onChange={event => setRecoveryCode(event.target.value)} />
          <Button disabled={write.busy || recoveryCode.trim() !== write.observed.product.internalCode} onClick={() => write.acknowledge(recoveryCode)}>Confirmar registro</Button>
        </>}
      </div>}
      {saved ? <>
        <h3>{saved.product.name}</h3><p role="status">Producto guardado sin stock.</p>
        {!saved.units.some(unit => unit.isActive && unit.isBaseUnit) && <UnitEditor detail={saved} write={write} />}
        {!onRegisterStock && <Button disabled={!saved.product.isActive || !saved.units.some(unit => unit.isActive && unit.isBaseUnit)} onClick={() => { onSelectProduct(saved); reset() }}>Agregar al ingreso</Button>}
      </> : !write.pending && <>
        {(guided || source === 'manual') && <div className="catalog-view-toggle" role="group" aria-label="Tipo de producto">
          <Button size="sm" variant={type === 'retail' ? 'secondary' : 'quiet'} aria-pressed={type === 'retail'}
            onClick={() => { setType('retail'); setChoice('manual'); setReference(null) }}>Venta general</Button>
          <Button size="sm" variant={type === 'medicine' ? 'secondary' : 'quiet'} aria-pressed={type === 'medicine'}
            onClick={() => setType('medicine')}>Medicamento</Button>
        </div>}
        {guided && type === 'medicine' && <div className="catalog-view-toggle" role="group" aria-label="Origen del medicamento">
          <Button size="sm" variant={source === 'digemid' ? 'secondary' : 'quiet'} aria-pressed={source === 'digemid'}
            onClick={() => setChoice('digemid')}>Desde DIGEMID</Button>
          <Button size="sm" variant={source === 'manual' ? 'secondary' : 'quiet'} aria-pressed={source === 'manual'}
            onClick={() => { setChoice('manual'); setReference(null) }}>Manual</Button>
        </div>}
        {source === 'digemid' && !reference ? <>
          <SmartSearch label="Buscar referencias DIGEMID" value={draft} maxLength={128} onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />
          {results.isError && <ApiErrorState error={results.error} retry={() => void results.refetch()} />}
          {search.length >= 2 && results.isFetching && <p role="status">Consultando DIGEMID…</p>}
          {search.length >= 2 && !results.isError && draft.trim() === search && results.data && (results.data.length
            ? <GlobalReferenceCards rows={results.data} select={row => row.adoptedProductActive === undefined
              ? <Button size="sm" variant="secondary" aria-label={`Añadir ${row.name}`} onClick={() => setReference(row)}>Añadir</Button>
              : <span>{row.adoptedProductActive ? 'Incorporado' : 'Incorporado · inactivo'}</span>} />
            : <p>Sin referencias que coincidan.</p>)}
          {search.length >= 2 && <PageControls size={20} offset={offset} count={results.data?.length} busy={results.isFetching} change={setOffset} />}
        </> : categories.isError ? <ApiErrorState error={categories.error} retry={() => void categories.refetch()} /> : categories.isPending ? (
          <p role="status">Consultando categorías…</p>
        ) : categories.data && (
          <CreateProductForm key={reference?.id ?? type} categories={categories.data}
            type={reference?.productType ?? type} reference={reference ?? undefined} write={write}
            customPricing={capabilities.data?.presentationPricingEnabled === true} />)}

      </>}
    </div>
  </Modal>
}
