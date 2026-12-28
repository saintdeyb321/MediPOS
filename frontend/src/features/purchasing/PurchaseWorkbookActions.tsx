import { useRef, useState } from 'react'
import { ApiErrorState, useRuntime, useTenantWorkspace } from '../access'
import { Button } from '../../shared/ui/Button'
import { purchasingApi } from './api'
import type { IntakeKind } from './api'

type Preview = Awaited<ReturnType<ReturnType<typeof purchasingApi>['previewPurchaseWorkbook']>>

export function PurchaseWorkbookActions({ disabled, imported, busyChange, intakeKind }: {
  disabled: boolean; imported: (preview: Preview) => string; busyChange: (busy: boolean) => void; intakeKind?: IntakeKind
}) {
  const w = useTenantWorkspace()
  const { http } = useRuntime()
  const input = useRef<HTMLInputElement>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<unknown>(null)
  const [notice, setNotice] = useState('')
  async function simulate(file?: File) {
    const branch = w.branchId ? { tenantId: w.tenantId, branchId: w.branchId } : null
    if (!http || busy || disabled || !branch && !intakeKind) return
    setBusy(true); busyChange(true); setError(null); setNotice('')
    try {
      const api = purchasingApi(http)
      if (file) setNotice(imported(await (intakeKind ? api.previewIntakeWorkbook(w, intakeKind, file) : api.previewPurchaseWorkbook(branch!, file))))
      else {
        const url = URL.createObjectURL(await (intakeKind ? api.intakeWorkbook(w) : api.purchaseWorkbook(branch!)))
        const link = document.createElement('a')
        link.href = url; link.download = intakeKind ? 'medipos-ingreso.xlsx' : 'medipos-compra.xlsx'; link.click()
        window.setTimeout(() => URL.revokeObjectURL(url), 1000)
      }
    } catch (failure) { setError(failure) }
    finally { setBusy(false); busyChange(false) }
  }
  return <>
    <Button variant="quiet" disabled={disabled || busy} onClick={() => void simulate()}>Descargar plantilla</Button>
    <Button variant="secondary" disabled={disabled || busy} onClick={() => input.current?.click()}>Importar Excel</Button>
    <input ref={input} hidden type="file" accept=".xlsx" aria-label={intakeKind ? 'Archivo Excel de ingresos' : 'Archivo Excel de compra'} onChange={event => {
      const file = event.target.files?.[0]; event.target.value = ''
      if (file) void simulate(file)
    }} />
    {notice && <p role="status">{notice}</p>}
    {error != null && <ApiErrorState error={error} title={intakeKind ? 'No pudimos leer la plantilla de ingresos' : 'No pudimos leer la plantilla de compra'} />}
  </>
}
