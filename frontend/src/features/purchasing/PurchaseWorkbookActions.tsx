import { useRef, useState } from 'react'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { Button } from '../../shared/ui/Button'
import { purchasingApi } from './api'

type Preview = Awaited<ReturnType<ReturnType<typeof purchasingApi>['previewPurchaseWorkbook']>>

export function PurchaseWorkbookActions({ disabled, imported, busyChange }: {
  disabled: boolean; imported: (preview: Preview) => string; busyChange: (busy: boolean) => void
}) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const input = useRef<HTMLInputElement>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  async function simulate(file?: File) {
    if (!http || busy || disabled) return
    setBusy(true); busyChange(true); setError(null); setNotice('')
    try {
      const api = purchasingApi(http)
      if (file) setNotice(imported(await api.previewPurchaseWorkbook(w, file)))
      else {
        const url = URL.createObjectURL(await api.purchaseWorkbook(w))
        const link = document.createElement('a')
        link.href = url; link.download = 'medipos-compra.xlsx'; link.click()
        window.setTimeout(() => URL.revokeObjectURL(url), 1000)
      }
    } catch (failure) { setError(failure) }
    finally { setBusy(false); busyChange(false) }
  }
  return <>
    <Button variant="quiet" disabled={disabled || busy} onClick={() => void simulate()}>Descargar plantilla</Button>
    <Button variant="secondary" disabled={disabled || busy} onClick={() => input.current?.click()}>Importar Excel</Button>
    <input ref={input} hidden type="file" accept=".xlsx" aria-label="Archivo Excel de compra" onChange={event => {
      const file = event.target.files?.[0]; event.target.value = ''
      if (file) void simulate(file)
    }} />
    {notice && <p role="status">{notice}</p>}
    {error != null && <ApiErrorState error={error} title="No pudimos leer la plantilla de compra" />}
  </>
}
