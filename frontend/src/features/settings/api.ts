import { array, boolean, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import { ApiError, HttpClient } from '../../shared/api/http'

const legal = object({ id: uuid, tenantId: uuid, legalName: text, ruc: text, createdAt: utc })
const branchFields = { id: uuid, tenantId: uuid, legalEntityId: uuid, name: text, isMainHub: boolean, createdAt: utc }
const branch = object(branchFields)
const managedBranch = object({ ...branchFields, isActive: boolean, revision: uint })
const license = object({ tenantId: uuid, licenseId: uuid, status: oneOf('trial', 'active', 'grace', 'suspended', 'cancelled', 'purge_pending', 'purged'), startsAt: utc, expiresAt: utc, maxBranches: uint })
export type LegalEntity = ReturnType<typeof legal>
export type BranchDetails = ReturnType<typeof branch>
export type ManagedBranch = ReturnType<typeof managedBranch>
export type LicenseDetails = ReturnType<typeof license>
export type LegalInput = { legalName: string; ruc: string; branchIds?: readonly string[] }
export type BranchInput = { legalEntityId: string; name: string }
export type TenantSettingsScope = { tenantId: string }
export function settingsApi(http: HttpClient) {
  const root = (w: TenantSettingsScope) => `/api/tenants/${uuid(w.tenantId)}`
  function scoped<T extends { tenantId: string }>(row: T, w: TenantSettingsScope): T { if (row.tenantId !== w.tenantId) throw new ApiError(0, 'client.unexpected_response'); return row }
  function page(offset: number) { if (!Number.isInteger(offset) || offset < 0 || offset > 10000) throw new RangeError('Invalid page'); return `?offset=${offset}&limit=20` }
  return {
    async license(w: TenantSettingsScope, signal?: AbortSignal) { const result = scoped(license(await http.request(root(w) + '/license', { signal, exactNumbers: true })), w); if (result.maxBranches < 1 || result.maxBranches > 5) throw new ApiError(0, 'client.unexpected_response'); return result },
    async legal(w: TenantSettingsScope, offset: number, signal?: AbortSignal) { const rows = array(legal)(await http.request(root(w) + '/legal-entities' + page(offset), { signal, exactNumbers: true })); if (rows.length > 20) throw new ApiError(0, 'client.unexpected_response'); return rows.map(row => scoped(row, w)) },
    async correctLegal(w: TenantSettingsScope, previous: LegalEntity, legalName: string, ruc: string, branchIds: readonly string[]) {
      const data = await http.request(root(w) + '/legal-entities/' + uuid(previous.id), {
        method: 'PUT', body: { legalName, ruc, branchIds, expectedName: previous.legalName, expectedRuc: previous.ruc }, exactNumbers: true,
      })
      try {
        const row = scoped(legal(data), w)
        if (row.id !== previous.id || row.ruc !== ruc || row.legalName !== legalName) throw new Error('Invalid fiscal receipt')
        return row
      } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async mainHub(w: TenantSettingsScope, id: string) {
      const data = await http.request(root(w) + '/branches/' + uuid(id) + '/main-hub', { method: 'POST', body: {}, exactNumbers: true })
      try {
        const row = scoped(branch(data), w)
        if (row.id !== id || !row.isMainHub) throw new Error('Invalid branch receipt')
        return row
      } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async branchAdministration(w: TenantSettingsScope, signal?: AbortSignal) {
      const rows = array(managedBranch)(await http.request(root(w) + '/branches?offset=0&limit=100&includeInactive=true', { signal, exactNumbers: true }))
      if (rows.length > 100) throw new ApiError(0, 'client.unexpected_response')
      return rows.map(row => scoped(row, w))
    },
    async maintainBranch(w: TenantSettingsScope, previous: ManagedBranch, name: string, isActive: boolean) {
      const data = await http.request(root(w) + '/branches/' + uuid(previous.id), {
        method: 'PUT', body: { name, isActive, expectedRevision: previous.revision }, exactNumbers: true,
      })
      try {
        const row = scoped(managedBranch(data), w)
        if (row.id !== previous.id || row.name !== name || row.isActive !== isActive || row.revision !== previous.revision + 1)
          throw new Error('Invalid branch receipt')
        return row
      } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async branches(w: TenantSettingsScope, offset: number, signal?: AbortSignal) { const rows = array(branch)(await http.request(root(w) + '/branches' + page(offset), { signal, exactNumbers: true })); if (rows.length > 20) throw new ApiError(0, 'client.unexpected_response'); return rows.map(row => scoped(row, w)) },
    async createLegal(w: TenantSettingsScope, input: LegalInput, signal?: AbortSignal) {
      const data = await http.request(root(w) + '/legal-entities', { method: 'POST', body: input, signal, exactNumbers: true })
      try {
        const result = scoped(legal(data), w)
        if (result.legalName !== input.legalName.trim() || result.ruc !== input.ruc.trim()) throw new Error('legal entity response mismatch')
        return result
      } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async createBranch(w: TenantSettingsScope, input: BranchInput, signal?: AbortSignal) {
      const data = await http.request(root(w) + '/branches', { method: 'POST', body: { ...input, legalEntityId: uuid(input.legalEntityId) }, signal, exactNumbers: true })
      try { const result = scoped(branch(data), w); if (result.legalEntityId !== input.legalEntityId || result.name !== input.name.trim()) throw new Error('entity'); return result } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
  }
}
