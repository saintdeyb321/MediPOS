import { useState } from 'react'
import { skipToken, useQuery } from '@tanstack/react-query'
import { isUuid, useRuntime, useTenantWorkspace } from '../access'
import { cashApi } from '../cash'
import { scopedKey, tenantKey } from '../../shared/api/contracts'
import { ApiError } from '../../shared/api/http'
import { equalId } from './api'

// Only the current, operationally authorized branch. Cross-branch receipt requires switching workspace.
export function useTransferCash(enabled: boolean) {
  const w = useTenantWorkspace(); const { http } = useRuntime(); const [offset, setOffset] = useState(0); const [id, setId] = useState('')
  const scope = isUuid(w.branchId) ? { tenantId: w.tenantId, branchId: w.branchId } : null
  const audience = [w.session.userId, w.access.membershipId]
  const choices = useQuery({
    queryKey: scope ? scopedKey(scope, 'transfer-cash-choices', ...audience, offset)
      : tenantKey(w, 'transfer-unselected-cash-choices', ...audience),
    queryFn: http && enabled && scope ? async ({ signal }) => {
      if (w.access.role === 'owner') return (await cashApi(http).active(scope, offset, signal)).map(row => ({ id: row.cashSessionId, label: row.displayName + ' · ' + opened.format(new Date(row.openedAt)) }))
      const result = await cashApi(http).current(scope, signal)
      if (!result.session) return []
      if (!equalId(result.session.membershipId, w.access.membershipId) || !equalId(result.session.openedByActorId, w.session.userId)) throw new ApiError(0, 'client.unexpected_response')
      return [{ id: result.session.cashSessionId, label: 'Tu caja · ' + opened.format(new Date(result.session.openedAt)) }]
    } : skipToken,
    retry: false, staleTime: 0, refetchOnWindowFocus: false,
  })
  const selected = enabled && isUuid(id) && choices.isSuccess && !choices.isFetching && choices.data.some(row => equalId(row.id, id))
  const status = useQuery({
    queryKey: scope && selected ? scopedKey(scope, 'transfer-cash-status', ...audience, id)
      : tenantKey(w, 'transfer-unselected-cash-status', ...audience),
    queryFn: http && scope && selected ? async ({ signal }) => {
      const value = await cashApi(http).status(scope, id, signal)
      if (w.access.role !== 'owner' && !equalId(value.membershipId, w.access.membershipId)) throw new ApiError(0, 'client.unexpected_response')
      return value
    } : skipToken,
    retry: false, staleTime: 0, refetchOnWindowFocus: false,
  })
  const session = selected && !status.isError && !status.isFetching && status.data?.status === 'open' ? status.data : null
  return { choices, status, session, id, setId, offset, setOffset, owner: w.access.role === 'owner' }
}

const opened = new Intl.DateTimeFormat('es-PE', { timeZone: 'America/Lima', dateStyle: 'short', timeStyle: 'short' })
