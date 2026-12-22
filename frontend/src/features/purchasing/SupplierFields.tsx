import { FormSection } from '../../shared/ui/FormLayout'
import { RucField } from '../../shared/ui/IdentityFields'
import { TextField } from '../../shared/ui/TextField'

export interface SupplierDraft { name: string; ruc: string; contact: string }

export function SupplierFields({ value, change, phone = false }: { value: SupplierDraft; change: (value: SupplierDraft) => void; phone?: boolean }) {
  return <FormSection title="Datos del proveedor" columns={2}>
    <div className="form-span"><TextField label="Nombre del proveedor" required value={value.name} maxLength={256}
      onChange={event => change({ ...value, name: event.target.value })} /></div>
    <RucField label="RUC del proveedor (opcional)" value={value.ruc} maxLength={32}
      onChange={event => change({ ...value, ruc: event.target.value })} />
    <TextField label={phone ? 'Teléfono (opcional)' : 'Contacto (opcional)'} type={phone ? 'tel' : 'text'} value={value.contact} maxLength={512}
      onChange={event => change({ ...value, contact: event.target.value })} />
  </FormSection>
}
