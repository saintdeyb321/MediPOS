import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ApiErrorState, useRuntime, useWorkspace } from '../access'
import { array, boolean, branchPath, dateOnly, decimal, nullable, object, scopedKey, text, uint, uuid } from '../../shared/api/contracts'
import { decimalLabel } from '../../shared/api/decimal'
import { ApiError } from '../../shared/api/http'
import { Button } from '../../shared/ui/Button'
import { DataTable } from '../../shared/ui/DataTable'
import { DateText } from '../../shared/ui/DateText'
import { PageControls } from '../../shared/ui/PageControls'

const archived = object({ id: uuid, branchId: uuid, sourceFileName: text, originalDocumentId: text,
  issueDate: dateOnly, currencyCode: text, declaredTotal: decimal, relatedPurchaseId: nullable(uuid),
  status: text, supplierRuc: text, buyerRuc: text, reviewNotes: nullable(text) })
const archivedLine = object({ id: uuid, lineNumber: uint, description: text, documentaryQuantity: decimal, documentaryUnit: text,
  lineAmount: decimal, reviewStatus: text })

export function SupplierDocumentArchive({ open }: { open: (id: string) => void }) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const [selection, setSelection] = useState<ReturnType<typeof archived>>()
  const archive = useQuery({ queryKey: scopedKey(w, 'supplier-ubl-archive', w.session.userId, w.access.membershipId, offset),
    enabled: Boolean(http), queryFn: async ({ signal }) => {
      const data = object({ imports: array(archived), hasMore: boolean })(await http!.request(
        `${branchPath(w)}/supplier-ubl-imports?offset=${offset}&limit=20`, { signal, exactNumbers: true }))
      if (data.imports.some(row => row.branchId !== w.branchId)) throw new ApiError(0, 'client.unexpected_response')
      return data
    } })
  if (selection) return <ArchivedDocument document={selection} open={open} close={() => setSelection(undefined)} />
  return <>
    {archive.isPending && <p role="status">Consultando documentos históricos…</p>}
    {archive.isError && <ApiErrorState error={archive.error} />}
    {archive.data && (archive.data.imports.length ? <DataTable label="Comprobantes históricos">
      <thead><tr><th scope="col">Comprobante</th><th scope="col">Fecha</th><th scope="col">Total</th><th scope="col">Recepción</th></tr></thead>
      <tbody>{archive.data.imports.map(row => <tr key={row.id}><th scope="row">{row.originalDocumentId}<br />{row.sourceFileName}</th>
        <td><DateText value={row.issueDate} dateOnly /></td><td>{row.currencyCode} {decimalLabel(row.declaredTotal, 2)}</td>
        <td><Button variant="quiet" onClick={() => setSelection(row)}>Ver comprobante</Button>
          {row.relatedPurchaseId && <Button variant="quiet" onClick={() => open(row.relatedPurchaseId!)}>Ver ingreso</Button>}</td>
      </tr>)}</tbody>
    </DataTable> : <p>No hay comprobantes históricos.</p>)}
    <PageControls offset={offset} count={archive.data?.hasMore ? 20 : 0} busy={archive.isFetching} change={setOffset} />
  </>
}

function ArchivedDocument({ document, open, close }: { document: ReturnType<typeof archived>; open: (id: string) => void; close: () => void }) {
  const w = useWorkspace()
  const { http } = useRuntime()
  const [offset, setOffset] = useState(0)
  const lines = useQuery({ queryKey: scopedKey(w, 'supplier-ubl-archive', w.session.userId, w.access.membershipId, document.id, offset),
    enabled: Boolean(http), queryFn: async ({ signal }) => object({ lines: array(archivedLine), hasMore: boolean })(
      await http!.request(`${branchPath(w)}/supplier-ubl-imports/${document.id}/lines?offset=${offset}&limit=20`, { signal, exactNumbers: true })) })
  return <div className="operation-body">
    <Button variant="quiet" onClick={close}>Volver a comprobantes históricos</Button>
    <h3>{document.originalDocumentId}</h3>
    <p>Emisor {document.supplierRuc} · Receptor {document.buyerRuc} · <DateText value={document.issueDate} dateOnly /></p>
    {document.reviewNotes && <p>{document.reviewNotes}</p>}
    {document.relatedPurchaseId && <Button variant="quiet" onClick={() => open(document.relatedPurchaseId!)}>Ver ingreso vinculado</Button>}
    {lines.isPending && <p role="status">Consultando líneas del comprobante…</p>}
    {lines.isError && <ApiErrorState error={lines.error} />}
    {lines.data && <DataTable label="Líneas del comprobante histórico" density="compact">
      <thead><tr><th scope="col">Descripción</th><th scope="col">Cantidad</th><th scope="col">Importe</th></tr></thead>
      <tbody>{lines.data.lines.map(line => <tr key={line.id}><th scope="row">{line.description}</th>
        <td>{decimalLabel(line.documentaryQuantity)} {line.documentaryUnit}</td>
        <td>{document.currencyCode} {decimalLabel(line.lineAmount, 2)}</td></tr>)}</tbody>
    </DataTable>}
    <PageControls offset={offset} count={lines.data?.hasMore ? 20 : 0} busy={lines.isFetching} change={setOffset} />
  </div>
}
