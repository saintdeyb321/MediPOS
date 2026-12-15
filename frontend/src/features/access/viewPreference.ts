import type { Branch, Session } from './contracts'

function preferenceKey(session: Session, tenantId: string, membershipId: string) {
  return `medipos.view/${session.userId}/${tenantId}/${membershipId}`
}

export function preferredView(session: Session, tenantId: string, membershipId: string, branches: readonly Branch[]) {
  let preference: string | null = null
  try { preference = localStorage.getItem(preferenceKey(session, tenantId, membershipId)) } catch { /* Optional preference. */ }
  return branches.find(branch => branch.id === preference)?.id ?? 'global'
}

export function rememberView(session: Session, tenantId: string, membershipId: string, branchId: string | null) {
  try { localStorage.setItem(preferenceKey(session, tenantId, membershipId), branchId ?? 'global') } catch { /* Optional preference. */ }
}
