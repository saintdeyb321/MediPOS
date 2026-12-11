import { useState } from 'react'
import { isUuid } from '../access'
import { Button } from '../../shared/ui/Button'
import { TextField } from '../../shared/ui/TextField'
import { Notice } from '../../shared/ui/Notice'

export function TransferRecovery({ id, pending, unidentified, keyedCreation, busy, observed, consult, acknowledge, recoverCreation }: { id: string; pending: string | null; unidentified: boolean; keyedCreation: boolean; busy: boolean; observed: boolean; consult: (id?: string) => Promise<void>; acknowledge: () => void; recoverCreation: () => Promise<void> }) {
  const [target, setTarget] = useState(''); const [reviewed, setReviewed] = useState(false)
  return <section aria-label="Recuperar transferencia"><h2>Consultar / recuperar transferencia</h2>
    {pending && <Notice tone="warning">Hay una operación pendiente de conciliación. No se vuelve a enviar. Una lectura temprana no demuestra rollback. Conserva la dirección de esta página al recargar.</Notice>}
    {keyedCreation && <Button disabled={busy} onClick={() => void recoverCreation()}>Consultar constancia de la solicitud</Button>}
    {pending && !unidentified && !keyedCreation && <Button disabled={busy || !id} onClick={() => { setReviewed(false); void consult() }}>Consultar la misma transferencia</Button>}
    {(!pending || unidentified) && <><TextField label="Identificador de transferencia existente" value={target} onChange={event => setTarget(event.target.value.trim())} maxLength={36} autoComplete="off" />
      <Button disabled={busy || !isUuid(target)} onClick={() => { setReviewed(false); void consult(target) }}>Consultar identificador existente</Button></>}
    {unidentified && <><p>No pudimos confirmar el envío. Consulta el listado y abre la operación original. Si no puedes identificarla con certeza, pide al propietario que la revise antes de repetir el envío.</p>
      {observed && <><label><input type="checkbox" checked={reviewed} onChange={event => setReviewed(event.target.checked)} /> Verifiqué inequívocamente la operación original y su finalización, sin otra creación en curso. No basta una coincidencia del listado.</label>
        <Button disabled={busy || !reviewed} onClick={() => { acknowledge(); setReviewed(false) }}>Continuar tras conciliación de creación</Button></>}
    </>}
  </section>
}
