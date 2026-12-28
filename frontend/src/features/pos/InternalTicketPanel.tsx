import { InfoAccordion } from '../../shared/ui/InfoAccordion'
import { DataTable } from '../../shared/ui/DataTable'
import { Button } from '../../shared/ui/Button'
import { decimalLabel, isCommercialMoney } from '../../shared/api/decimal'
import type { InternalTicket } from './tickets.api'
import { paymentMethods } from './payments'

export function InternalTicketPanel({ ticket }: { ticket: InternalTicket }) {
  const historicalPrecision = ticket.lines.some(line => !isCommercialMoney(line.unitPrice) || !isCommercialMoney(line.lineTotal)) ||
    ticket.payments.some(payment => !isCommercialMoney(payment.amount))
  return <article className="internal-ticket" aria-label="Ticket interno">
    <h3>Ticket interno · {ticket.statusLabel}</h3>
    <p>{ticket.currentDisplayData.businessName} · {ticket.currentDisplayData.branchName}</p>
    <p>{ticket.ticketNumber}</p>
    <p>{new Intl.DateTimeFormat('es-PE', { dateStyle: 'short', timeStyle: 'short', timeZone: 'America/Lima' }).format(new Date(ticket.saleDateTime))} (Lima)</p>
    <p>Atendió: {ticket.currentDisplayData.sellerDisplayName}</p>
    {historicalPrecision && <p>Importes históricos con su precisión original.</p>}
    {ticket.isVoided && <p>Anulada: {ticket.voidReason}</p>}
    <ul>{ticket.lines.map((line, index) => <li key={index}>
      <strong>{line.productName}</strong> · {line.unitName} × {decimalLabel(line.quantity)}
      <p>{line.unitPriceBasis === 'PRESENTATION' ? 'Precio por presentación' : 'Precio por unidad base'}: S/ {decimalLabel(line.unitPrice, 2)} · Unidades base: {decimalLabel(line.baseQuantity)}</p>
      <p>Subtotal: S/ {decimalLabel(line.lineTotal, 2)}</p>
    </li>)}</ul>
    {Boolean(ticket.allocations?.length) && <InfoAccordion className="no-print" heading="Lotes asignados" description="Partidas y cantidades de la venta.">
      <DataTable label="Detalle de lotes asignados" density="compact">
        <thead><tr><th scope="col">Producto</th><th scope="col">Lote</th><th scope="col">Cantidad base</th></tr></thead>
        <tbody>{ticket.allocations?.map((row, index) => <tr key={index}>
          <th scope="row">{row.productName}</th>
          <td>{[row.internalLotCode, row.manufacturerBatch].filter(Boolean).join(' · ') || 'Lote histórico'}</td>
          <td>{decimalLabel(row.quantityBase)}</td>
        </tr>)}</tbody>
      </DataTable>
    </InfoAccordion>}
    <p><strong>Total registrado: S/ {decimalLabel(ticket.totalAmount, 2)}</strong></p>
    <ul>{ticket.payments.map((payment, index) => <li key={index}>{paymentMethods.find(item => item.method === payment.method)?.label ?? payment.method}: S/ {decimalLabel(payment.amount, 2)}</li>)}</ul>
    <p>{ticket.footer}</p>
    <p>No es boleta ni factura SUNAT. Los datos de presentación del negocio son los actuales; las líneas e importes corresponden a la venta.</p>
    {ticket.supportedPrintWidthsMm.length > 0 && <p className="no-print data-caption">En el diálogo de impresión elige {ticket.supportedPrintWidthsMm.join(' o ')} mm según tu rollo.</p>}
    <Button className="no-print" variant="secondary" onClick={() => window.print()}>Imprimir ticket interno (opcional)</Button>
  </article>
}
