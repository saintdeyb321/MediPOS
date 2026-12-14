import { fireEvent, render, screen } from '@testing-library/react'
import { useState } from 'react'
import { expect, it } from 'vitest'
import { BarcodeField, EmailField, RucField } from './IdentityFields'
import { DecimalField, MoneyField, PercentField, QuantityField } from './NumericFields'
import { DateRangePicker, TimePicker } from './TemporalFields'

it('reports exact numeric limits without truncating valid amounts or removing a sign', () => {
  const { rerender } = render(<><MoneyField label="Importe" value="99999999999999,9999" />
    <NumericControls /></>)
  expect(screen.getByLabelText('Importe')).toHaveValue('99999999999999,9999')
  expect(screen.getByLabelText('Importe')).toHaveAttribute('aria-invalid', 'true')
  expect(screen.getByLabelText('Variación')).not.toHaveAttribute('aria-invalid')
  expect(screen.getByLabelText('Cantidad')).toHaveAttribute('aria-invalid', 'true')
  expect(screen.getByLabelText('Porcentaje')).toHaveAttribute('aria-invalid', 'true')
  for (const invalid of ['1e3', 'Infinity', 'NaN', '0,00001', '-1']) {
    rerender(<><MoneyField label="Importe" value={invalid} /><NumericControls /></>)
    expect(screen.getByLabelText('Importe')).toHaveAttribute('aria-invalid', 'true')
  }
  for (const valid of ['6', '6.5', '6.50', '6,50']) {
    rerender(<MoneyField label="Importe" value={valid} />)
    expect(screen.getByLabelText('Importe')).not.toHaveAttribute('aria-invalid')
  }
})

function NumericControls() {
  return <><DecimalField label="Variación" value="-0,00000000000001" signed />
    <QuantityField label="Cantidad" value="0.0000000000001" /><PercentField label="Porcentaje" value="100.01" /></>
}

it('validates the format of RUC and Gmail while preserving leading zeros and private barcodes', () => {
  const { rerender } = render(<><RucField label="RUC" value="00123456789" readOnly />
    <EmailField label="Gmail" value="persona@empresa.pe" gmail readOnly />
    <BarcodeField label="Etiqueta" value="001-LOCAL" readOnly /></>)
  expect(screen.getByLabelText('RUC')).toHaveValue('00123456789')
  expect(screen.getByLabelText('Etiqueta')).toHaveValue('001-LOCAL')
  expect(screen.getByText('Ingresa un correo @gmail.com.')).toBeVisible()
  rerender(<RucField label="RUC" value="0012-ABC" readOnly />)
  expect(screen.getByText('Ingresa los 11 dígitos del RUC.')).toBeVisible()
})

it('keeps a stored precise time until the clock is edited and describes a reversed date range', () => {
  function Clock() {
    const [value, setValue] = useState('08:00:00.000001')
    return <><TimePicker label="Inicio" value={value} onChange={event => setValue(event.target.value)} />
      <output aria-label="Hora resultante">{value}</output></>
  }
  render(<><Clock /><DateRangePicker from="2026-12-10" to="2026-12-09" fromLabel="Desde" toLabel="Hasta"
    changeFrom={() => undefined} changeTo={() => undefined} /></>)
  expect(screen.getByLabelText('Inicio')).toHaveAttribute('type', 'time')
  expect(screen.getByLabelText('Hora resultante')).toHaveTextContent('08:00:00.000001')
  expect(screen.getByLabelText('Hasta')).toHaveAttribute('min', '2026-12-10')
  expect(screen.getByText('El fin debe ser igual o posterior al inicio.')).toBeVisible()
  fireEvent.change(screen.getByLabelText('Inicio'), { target: { value: '09:30' } })
  expect(screen.getByLabelText('Hora resultante')).toHaveTextContent('09:30')
})
