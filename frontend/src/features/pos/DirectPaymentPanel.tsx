import { ApiError } from '../../shared/api/http'
import { checkoutStorageKey, legacyConfirmationKey, posOfflineEnabled } from '../../shared/api/posOffline'
import { requireReconciledOutbox } from '../offline'
import { useState } from 'react'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { Button } from '../../shared/ui/Button'
import { TextField } from '../../shared/ui/TextField'
import { useNavigationProtection } from '../../shared/ui/NavigationProtection'
import { decimalLabel } from '../../shared/api/decimal'
import type { usePostedDocument } from '../../shared/api/usePostedDocument'
import { cartError, estimateTotal, saleInputs } from './cart'
import type { CartLine } from './cart'
import { emptyPayments, paymentInputs, paymentMethods } from './payments'
import { salesApi } from './sales.api'

export function DirectPaymentPanel({ direct, lines, cashId, open }: {
  direct: ReturnType<typeof usePostedDocument>; lines: CartLine[]; cashId: string | null; open?: (id: string) => void
}) {
  const { http } = useRuntime(); const workspace = useWorkspace()
  const [fields, setFields] = useState(emptyPayments)
  const total = estimateTotal(lines); const validation = paymentInputs(fields, total)
  useNavigationProtection({ busy: direct.busy, pending: Boolean(direct.pending) })
  function pay() {
    if (!http || !cashId || !lines.length || cartError(lines) || validation.error || direct.pending || direct.busy) return
    const reviewed = saleInputs(lines).map((line, index) => ({
      line, expectedBasePrice: lines[index]!.basePrice,
      expectedConversion: lines[index]!.units.find(unit => unit.id === line.productUnitId && unit.isActive)!.conversionToBase,
    }))
    void direct.submit(async (id, signal) => {
      if (posOfflineEnabled()) {
        const { session, access, tenantId, branchId } = workspace
        const key = checkoutStorageKey(session.userId, access.membershipId, tenantId, branchId)
        if (localStorage.getItem(legacyConfirmationKey(key)) !== null) throw new ApiError(0, 'offline.online_sale_pending')
        await requireReconciledOutbox({ userId: session.userId, membershipId: access.membershipId, tenantId, branchId })
        if (signal.aborted) throw signal.reason
      }
      return salesApi(http).checkout(workspace, cashId, reviewed, validation.payments, id, signal)
    })
  }
  return <section aria-label="Cobro directo">
    {direct.error != null && <ApiErrorState error={direct.error} title="Revisa el resultado del cobro" />}
    {direct.pending && !direct.verified && <Button pending={direct.busy} disabled={!http || direct.busy}
      onClick={() => void direct.recover()}>Consultar constancia del cobro original</Button>}
    {direct.verified && (open
      ? <Button onClick={() => void direct.open(open)}>Ver venta confirmada y ticket</Button>
      : <p>Abre el POS sin parámetros en otra pestaña para ver esta venta confirmada. Conserva esta dirección para retomar la operación anterior.</p>)}
    {!direct.pending && lines.length > 0 && cashId && <fieldset disabled={direct.busy}><legend>Pagos por S/ {decimalLabel(total, 2)}</legend>
        {paymentMethods.map(({ method, label }) => <TextField key={method} label={label + ' (S/)'} inputMode="decimal" maxLength={32}
          value={fields[method]} onChange={event => setFields({ ...fields, [method]: event.target.value })} />)}
        {validation.error && <p>{validation.error}</p>}
        <Button disabled={!http || Boolean(cartError(lines) || validation.error)} onClick={pay}>Confirmar venta y registrar pagos</Button>
      </fieldset>}
  </section>
}
