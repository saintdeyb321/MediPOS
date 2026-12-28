import { Button } from '../../shared/ui/Button'
import { Notice } from '../../shared/ui/Notice'

export function TransferRecovery({ id, pending, unidentified, keyedCreation, busy, observed, consult, acknowledge, recoverCreation }: {
  id: string; pending: string | null; unidentified: boolean; keyedCreation: boolean; busy: boolean; observed: boolean
  consult: (id?: string) => Promise<void>; acknowledge: () => void; recoverCreation: () => Promise<void>
}) {
  if (!pending) return null
  if (busy) return <p role="status">Comprobando la transferencia…</p>
  return <div className="operation-body">
    <Notice tone="warning">{unidentified
      ? 'Hay un envío anterior pendiente de revisión. Localiza la operación original en el historial.'
      : 'Aún estamos verificando el resultado. Puedes consultar la misma transferencia.'}</Notice>
    {keyedCreation && <Button variant="secondary" onClick={() => void recoverCreation()}>Comprobar resultado</Button>}
    {!unidentified && !keyedCreation && id && <Button variant="secondary" onClick={() => void consult()}>Actualizar transferencia</Button>}
    {unidentified && observed && <Button variant="secondary" onClick={acknowledge}>Confirmo que esta es la transferencia original</Button>}
  </div>
}
