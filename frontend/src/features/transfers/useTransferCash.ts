import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useRuntime, useTenantWorkspace } from '../access'
import { cashApi } from '../cash'
import { scopedKey } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import { equalId } from './api'

// Only the current, operationally authorized branch. Cross-branch receipt requires switching workspace.
export function useTransferCash(enabled: boolean) {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const [offset, setOffset] = useState(0); const [id, setId] = useState('')
  const scope = { tenantId: w.tenantId, branchId: w.branchId ?? '' }
  const choices = useQuery({ queryKey: scopedKey(scope, 'transfer-cash-choices', w.session.userId, w.access.membershipId, offset), queryFn: async ({ signal }) => {
    if (!http) throw new ApiError(0, 'client.https_required')
    if (w.access.role === 'owner') return (await cashApi(http).active(scope, offset, signal)).map(row => ({ id: row.cashSessionId, label: row.displayName + ' · ' + opened.format(new Date(row.openedAt)) }))
    const result = await cashApi(http).current(scope, signal)
    if (!result.session) return []
    if (!equalId(result.session.membershipId, w.access.membershipId) || !equalId(result.session.openedByActorId, w.session.userId)) throw new ApiError(0, 'client.unexpected_response')
    return [{ id: result.session.cashSessionId, label: 'Tu caja · ' + opened.format(new Date(result.session.openedAt)) }]
  }, enabled: Boolean(http && enabled && w.branchId), retry: false, staleTime: 0, refetchOnWindowFocus: false })
  const selected = enabled && !choices.isError && !choices.isFetching && choices.data?.some(row => equalId(row.id, id))
  const status = useQuery({ queryKey: scopedKey(scope, 'transfer-cash-status', w.session.userId, w.access.membershipId, id), queryFn: async ({ signal }) => {
    if (!http) throw new ApiError(0, 'client.https_required')
    const value = await cashApi(http).status(scope, id, signal)
    if (w.access.role !== 'owner' && !equalId(value.membershipId, w.access.membershipId)) throw new ApiError(0, 'client.unexpected_response')
    return value
  }, enabled: Boolean(selected), retry: false, staleTime: 0, refetchOnWindowFocus: false })
  const session = selected && !status.isError && !status.isFetching && status.data?.status === 'open' ? status.data : null
  return { choices, status, session, id, setId, offset, setOffset, owner: w.access.role === 'owner' }
}

const opened = new Intl.DateTimeFormat('es-PE', { timeZone: 'America/Lima', dateStyle: 'short', timeStyle: 'short' })
