import { ApiError } from './http'

export function posOfflineEnabled() {
  return import.meta.env.VITE_MB03_POS_OFFLINE === 'true' && import.meta.env.VITE_MB02_DIRECT_POSTING === 'true'
}

export function isTransportLoss(error: unknown) {
  return error instanceof ApiError && error.status === 0 && error.code === 'client.network_error'
}

export function checkoutStorageKey(userId: string, membershipId: string, tenantId: string, branchId: string) {
  return ['medipos-checkout-v1', userId, membershipId, tenantId, branchId].join('/')
}

export const legacyConfirmationKey = (key: string) => key + '/legacy-confirmation'
