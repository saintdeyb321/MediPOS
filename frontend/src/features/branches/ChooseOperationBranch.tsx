import { useId, useState } from 'react'
import { useNavigate } from 'react-router'
import { useBranchDirectory, useTenantWorkspace } from '../access'
import { FormFooter } from '../../shared/ui/FormLayout'
import { SelectField } from '../../shared/ui/TextField'
import { Button } from '../../shared/ui/Button'

export function ChooseOperationBranch({ path, action }: { path: string; action: string }) {
  const w = useTenantWorkspace()
  const branches = useBranchDirectory(w.tenantId, w.session)
  const [value, setValue] = useState('')
  const id = useId()
  const navigate = useNavigate()
  const selected = !branches.isError && branches.data?.find(branch => branch.id === value)
  return <form className="operation-branch-form" onSubmit={event => {
    event.preventDefault()
    if (selected) void navigate(`/boticas/${w.tenantId}/sucursales/${selected.id}/${path}`)
  }}>
    <SelectField id={id} label="Sucursal de la operación" value={value} required disabled={!branches.isSuccess}
      onChange={event => setValue(event.target.value)}>
      <option value="">Selecciona una sucursal</option>
      {!branches.isError && branches.data?.map(branch => <option key={branch.id} value={branch.id}>{branch.name}</option>)}
    </SelectField>
    <FormFooter><Button type="submit" disabled={!selected}>{action}</Button></FormFooter>
  </form>
}
