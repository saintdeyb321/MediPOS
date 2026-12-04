import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import type { HttpClient } from '../../shared/api/http'
import { ApiErrorState } from '../access'
import { OfficialCatalogPanel } from './OfficialCatalogPanel'
import { GlobalReferenceTable } from '../catalog/GlobalReferenceTable'
import { globalCatalogQuery, parseGlobalCatalog } from '../catalog/api'
import { DataSection } from '../../shared/ui/DataSection'
import { SmartSearch } from '../../shared/ui/TextField'
import { PageControls } from '../../shared/ui/PageControls'
import { EmptyState } from '../../shared/ui/States'
import { useDebouncedCommit } from '../../shared/ui/useDebouncedCommit'

const size = 50

export function PlatformGlobalCatalog({ http, identity, admitted, disabled, categories }: { http: HttpClient; identity: string; admitted: boolean; disabled: boolean;
  categories: readonly { id: string; name: string; isActive: boolean }[] }) {
  const [draft, setDraft] = useState('')
  const [selection, setSelection] = useState({ search: '', offset: 0 })
  const { search, offset } = selection
  const term = draft.trim()
  const editing = term !== search
  useDebouncedCommit(term, search, () => setSelection({ search: term, offset: 0 }), admitted)
  const result = useQuery({ queryKey: ['platform', identity, 'global-products', search, offset], enabled: admitted,
    retry: false, refetchOnWindowFocus: false, queryFn: async ({ signal }) => parseGlobalCatalog(await http.request(
      '/platform/catalog/products?' + globalCatalogQuery(offset, size, search), { signal })) })
  const rows = admitted && !editing && !result.isError ? result.data : undefined
  return <DataSection tabs={<h2>Referencias publicadas</h2>}
    toolbar={<div className="platform-context"><SmartSearch label="Buscar referencias globales" placeholder="Nombre, ingrediente, concentración o registro" maxLength={128}
      value={draft} disabled={!admitted} onChange={event => setDraft(event.target.value)} onClear={() => setDraft('')} />
      <OfficialCatalogPanel http={http} identity={identity} admitted={admitted} disabled={disabled} categories={categories} />
    </div>}
    footer={rows && <PageControls offset={offset} size={size} maxOffset={100_000} count={rows.length} busy={result.isFetching}
      change={next => setSelection(current => ({ ...current, offset: next }))} />}>
    {admitted && (editing || result.isFetching) && <p role="status">Consultando referencias…</p>}
    {admitted && !editing && result.isError && <ApiErrorState error={result.error} title="No pudimos consultar las referencias" retry={() => void result.refetch()} />}
    {rows && (rows.length ? <GlobalReferenceTable rows={rows} category={id => categories.find(item => item.id === id)?.name ?? 'Sin nombre disponible'} />
      : <EmptyState title={search ? 'Sin coincidencias' : 'Sin referencias en esta página'} description={search ? 'Prueba con otro término.' : 'Las referencias publicadas se muestran en este directorio.'} />)}
  </DataSection>
}
