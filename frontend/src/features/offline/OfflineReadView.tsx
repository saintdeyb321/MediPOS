import { useEffect, useState } from 'react'
import { Button } from '../../shared/ui/Button'
import { DateText } from '../../shared/ui/DateText'
import { Notice } from '../../shared/ui/Notice'
import { PageControls } from '../../shared/ui/PageControls'
import { Panel } from '../../shared/ui/Panel'
import { decimalLabel } from '../../shared/api/decimal'
import { offlineStorage, subscribeToOutbox } from './storage'
import type { CatalogItem } from './api'
import { verifyOfflineRead } from './offlineReadPolicy'
import type { OfflineReadGrant, OfflineReadModule } from './offlineReadPolicy'

const pageSize = 25
type Snapshot = { items: readonly CatalogItem[]; loaded: number; expiresAt: number; nonce: string }
export function OfflineReadView({ module, grant, retry }: { module: OfflineReadModule; grant: OfflineReadGrant; retry: () => void }) {
  const [snapshot, setSnapshot] = useState<Snapshot | null>()
  const [offset, setOffset] = useState(0)
  useEffect(() => {
    let live = true
    let generation = 0
    let deadline: number | undefined
    let cached: Snapshot | null = null
    function verify() {
      const observed = ++generation
      const check = async () => {
        const lease = await offlineStorage.lease()
        const revoked = await offlineStorage.revocation(grant.scope)
        if (!verifyOfflineRead(grant, lease, revoked) || !lease) return null
        if (cached?.nonce === lease.nonce) {
          const expiresAt = Math.min(lease.expiresAt, grant.expiresAt)
          return expiresAt === cached.expiresAt ? cached : { ...cached, expiresAt }
        }
        const items = await offlineStorage.catalog(lease)
        const latest = await offlineStorage.lease()
        if (latest?.nonce !== lease.nonce || !verifyOfflineRead(grant, latest, await offlineStorage.revocation(grant.scope))) return null
        return { items, loaded: lease.preparedAt, expiresAt: Math.min(lease.expiresAt, grant.expiresAt), nonce: lease.nonce }
      }
      void check().catch(() => null).then(result => {
        if (!live || generation !== observed) return
        cached = result
        setSnapshot(result)
        window.clearTimeout(deadline)
        if (result) deadline = window.setTimeout(onChange, Math.max(1, result.expiresAt - Date.now()))
      })
    }
    const onChange = () => {
      setSnapshot(null)
      verify()
    }
    verify()
    const unsubscribe = subscribeToOutbox(onChange)
    window.addEventListener('focus', onChange)
    window.addEventListener('storage', onChange)
    const check = window.setInterval(verify, 5000)
    return () => {
      live = false
      unsubscribe()
      window.removeEventListener('focus', onChange)
      window.removeEventListener('storage', onChange)
      window.clearInterval(check)
      window.clearTimeout(deadline)
    }
  }, [grant])
  const visible = snapshot

  return <main className="contingency-workspace">
    <h1>{module === 'productos' ? 'Productos' : 'Inventario'} · lectura sin conexión</h1>
    <Notice tone="warning">Datos descargados, desactualizados. El stock mostrado puede haber cambiado. Los cambios requieren reconectar.</Notice>
    <Button variant="secondary" onClick={retry}>Revalidar acceso</Button>
    {snapshot === undefined && <p role="status">Verificando preparación local…</p>}
    {snapshot !== undefined && !visible && <Notice tone="error">No hay una preparación vigente para esta cuenta y sucursal.</Notice>}
    {visible && <Panel className="operation-body">
      <p>Preparado <DateText value={new Date(visible.loaded).toISOString()} /> · Disponible hasta <DateText value={new Date(visible.expiresAt).toISOString()} /></p>
      {!visible.items.length ? <p>El catálogo descargado está vacío.</p> :
        <div className="operation-table" role="region" aria-label="Catálogo local desactualizado" tabIndex={0}>
          <table><thead><tr><th scope="col">Producto</th><th scope="col">Código</th>{module === 'inventario' && <th scope="col">Disponible según descarga</th>}</tr></thead>
            <tbody>{visible.items.slice(offset, offset + pageSize).map(item => item.product && <tr key={item.businessProductId}>
              <td>{item.product.name}</td><td>{item.product.internalCode}</td>
              {module === 'inventario' && <td>{item.stock ? decimalLabel(item.stock.sellableStockBase) : 'Sin dato local'}</td>}
            </tr>)}</tbody>
          </table>
        </div>}
      <PageControls size={pageSize} count={offset + pageSize < visible.items.length ? pageSize : 0} offset={offset} change={setOffset} busy={false} />
    </Panel>}
  </main>
}
