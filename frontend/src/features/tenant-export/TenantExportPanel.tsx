import { useEffect, useRef, useState } from 'react'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import type { Workspace } from '../access'
import { oneOf, object, uuid } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { DateText } from '../../shared/ui/DateText'
import { FormFooter } from '../../shared/ui/FormLayout'
import { Notice } from '../../shared/ui/Notice'
import { Panel } from '../../shared/ui/Panel'
import { exportFormats, saveTenantExport, tenantExport } from './api'
import type { ExportFormat, TenantExportCapability } from './api'
export type { TenantExportCapability } from './api'
const labels: Record<ExportFormat, string> = {
  structure: 'Estructura del negocio',
  commercial: 'Datos comerciales',
  'commercial-parts': 'Datos comerciales por partes',
}
const decodeIntent = object({ requestId: uuid, format: oneOf(...exportFormats) })
type Intent = ReturnType<typeof decodeIntent>

function readIntent(key: string): Intent | null | 'unavailable' {
  try {
    const saved = sessionStorage.getItem(key)
    return saved === null ? null : decodeIntent(JSON.parse(saved))
  } catch { return 'unavailable' }
}

export function TenantExportPanel({ capability }: { capability: TenantExportCapability | null }) {
  const w = useWorkspace()
  const { http } = useRuntime()
  if (!capability || !http || w.access.role !== 'owner' || !w.access.membershipIsActive ||
    capability.userId !== w.session.userId || capability.membershipId !== w.access.membershipId ||
    capability.tenantId !== w.tenantId || capability.branchId !== w.branchId) return null
  const allowed = exportFormats.filter(format => capability.formats.includes(format))
  if (!allowed.length) return null
  const scope = [w.session.userId, w.access.membershipId, w.tenantId, w.branchId].join('/')
  return <ExportForm key={scope + '/' + (w.session.expiresAtUtc ?? '') + '/' + allowed.join(',')} workspace={w}
    storageKey={'medipos-tenant-export-v1/' + scope} allowed={allowed} />
}

function ExportForm({ workspace, storageKey, allowed }: { workspace: Workspace; storageKey: string; allowed: ExportFormat[] }) {
  const { http } = useRuntime()
  const [intent, setIntent] = useState(() => readIntent(storageKey))
  const [format, setFormat] = useState<ExportFormat>(allowed[0]!)
  const [busy, setBusy] = useState(false)
  const [downloadRequested, setDownloadRequested] = useState(false)
  const [denied, setDenied] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  const [expiresAt, setExpiresAt] = useState<string | null>(null)
  const controller = useRef<AbortController | null>(null)
  const delivery = useRef<{ url: string; timer: number } | null>(null)
  const mounted = useRef(false)
  useEffect(() => {
    mounted.current = true
    return () => {
      mounted.current = false
      controller.current?.abort()
      if (delivery.current) {
        window.clearTimeout(delivery.current.timer)
        URL.revokeObjectURL(delivery.current.url)
      }
    }
  }, [])

  async function run(create: boolean) {
    if (!http || controller.current || denied) return
    // Re-read before any network call. Storage or format discrepancies stop locally.
    const original = readIntent(storageKey)
    if (original === 'unavailable' || create && original || !create && !original) {
      setIntent(original)
      return
    }
    const selected = original ?? { requestId: crypto.randomUUID(), format }
    if (!allowed.includes(selected.format)) return
    const abort = new AbortController()
    controller.current = abort
    setBusy(true)
    setError(null)
    setNotice('')
    setExpiresAt(null)
    setDownloadRequested(false)
    try {
      const pick = (window as Window & { showSaveFilePicker?: (options: { suggestedName: string }) => Promise<FileSystemFileHandle> }).showSaveFilePicker
      const target = selected.format === 'commercial-parts' && pick ? await pick.call(window, { suggestedName: 'MediPOS-commercial-parts.zip' }) : null
      abort.signal.throwIfAborted()
      if (!mounted.current) return
      if (!original) {
        try { sessionStorage.setItem(storageKey, JSON.stringify(selected)) }
        catch { setIntent('unavailable'); return }
        setIntent(selected)
      }
      if (target) {
        const saved = await saveTenantExport(http, workspace, selected.requestId, create, abort.signal, target)
        if (!mounted.current) return
        setExpiresAt(saved.expiresAt)
        setDownloadRequested(true)
        setNotice('Integridad verificada. Archivo guardado.')
        return
      }
      const result = await tenantExport(http, workspace, selected.format, selected.requestId, create, abort.signal)
      abort.signal.throwIfAborted()
      if (!mounted.current) return
      if (delivery.current) {
        window.clearTimeout(delivery.current.timer)
        URL.revokeObjectURL(delivery.current.url)
      }
      const url = URL.createObjectURL(new Blob([result.bytes], { type: 'application/zip' }))
      delivery.current = { url, timer: window.setTimeout(() => {
        URL.revokeObjectURL(url)
        delivery.current = null
      }, 1000) }
      const anchor = document.createElement('a')
      anchor.href = url
      anchor.download = 'MediPOS-' + selected.format + '.zip'
      document.body.append(anchor)
      try { anchor.click() } finally { anchor.remove() }
      setExpiresAt(result.expiresAt)
      setDownloadRequested(true)
      setNotice(result.verified ? 'Integridad verificada. Descarga solicitada.' : 'Descarga solicitada.')
    } catch (failure) {
      if (!mounted.current) return
      if (abort.signal.aborted || failure instanceof DOMException && failure.name === 'AbortError')
        setNotice(readIntent(storageKey) ? 'Descarga cancelada. Se conserva la solicitud original.' : 'Descarga cancelada.')
      else {
        setError(failure)
        if (failure instanceof ApiError && [401, 403].includes(failure.status)) setDenied(true)
      }
    } finally {
      controller.current = null
      if (mounted.current) setBusy(false)
    }
  }

  function confirmDelivery() {
    if (!downloadRequested || !intent || intent === 'unavailable' || busy || denied) return
    try {
      const original = readIntent(storageKey)
      if (!original || original === 'unavailable' || original.requestId !== intent.requestId || original.format !== intent.format) {
        setIntent(original)
        setDownloadRequested(false)
        return
      }
      sessionStorage.removeItem(storageKey)
      setIntent(null)
      setDownloadRequested(false)
      setNotice('Recepción confirmada en este navegador.')
    } catch {
      setNotice('No se pudo limpiar la referencia. La solicitud original sigue guardada.')
    }
  }

  const canRecover = intent && intent !== 'unavailable' && allowed.includes(intent.format)
  return <Panel><div className="operation-body">
    <h2>Exportación del negocio</h2>
    <p>{workspace.tenantName} · Solicitud desde {workspace.branch.name}</p>
    <p>Estructura incluye licencia, entidades y sucursales. La exportación comercial excluye credenciales y datos de otras boticas. Cada archivo requiere autorización vigente.</p>
    {allowed.includes('commercial-parts') && <p>Para archivos mayores de 32 MiB se requiere un navegador con selector de guardado de archivos. La caducidad la informa el servidor.</p>}
    {intent === 'unavailable' && <Notice tone="warning">No pudimos verificar la solicitud de este navegador. Revisa el almacenamiento antes de iniciar otra.</Notice>}
    {intent && intent !== 'unavailable' && <Notice tone="warning">{labels[intent.format]} · solicitud conservada. Consulta el mismo archivo {canRecover ? 'cuando esté disponible.' : 'cuando recuperes el permiso para este formato.'}</Notice>}
    {error != null && <ApiErrorState error={error} title="No pudimos entregar el archivo original" />}
    {error instanceof ApiError && error.status === 404 && <p>El archivo puede estar pendiente, vencido o no disponible. La ausencia no confirma que la solicitud se haya descartado.</p>}
    {error instanceof ApiError && error.code === 'export.browser_limit' && <p>El archivo supera los 32 MiB admitidos por este navegador. Coordina la entrega con soporte.</p>}
    {notice && <p role="status">{notice}</p>}
    {expiresAt && <p>Caducidad de la entrega <DateText value={expiresAt} /></p>}
    {!intent && <label>Contenido de la exportación<select value={format} disabled={busy || denied}
      onChange={event => setFormat(event.target.value as ExportFormat)}>
      {allowed.map(value => <option key={value} value={value}>{labels[value]}</option>)}
    </select></label>}
    <FormFooter>
      {!intent && <Button disabled={busy || denied} onClick={() => void run(true)}>Solicitar exportación</Button>}
      {canRecover && <Button disabled={busy || denied} onClick={() => void run(false)}>Consultar exportación original</Button>}
      {downloadRequested && canRecover && <Button variant="secondary" disabled={busy || denied} onClick={confirmDelivery}>Confirmar que recibí el archivo</Button>}
      {busy && <Button variant="quiet" onClick={() => controller.current?.abort()}>Cancelar descarga</Button>}
    </FormFooter>
  </div></Panel>
}
