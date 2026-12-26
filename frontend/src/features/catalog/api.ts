import { ApiError, HttpClient } from '../../shared/api/http'
import { array, boolean, branchPath, decimal, nullable, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import type { BranchScope, TenantScope } from '../../shared/api/contracts'
import type { JsonNumber } from '../../shared/api/exactJson'
import { optionalPresentationPrice } from '../../shared/api/presentationPricing'
import type { PresentationPrice, PresentationPrices } from '../../shared/api/presentationPricing'
import { recoverCatalogOperation, recoverOperation } from '../../shared/api/operations'
import type { OperationIntention } from '../../shared/api/operations'

// Backend: SearchProducts/IProductSearchStore.cs, ReplaceProductUnits/ProductUnitDetails.
export interface ProductUnit { id: string; name: string; conversionToBase: JsonNumber; isBaseUnit: boolean; isActive: boolean; presentationPrice?: PresentationPrice }
export const productUnit = object<ProductUnit>({ id: uuid, name: text, conversionToBase: decimal, isBaseUnit: boolean, isActive: boolean, presentationPrice: optionalPresentationPrice })
export interface ProductMatch {
  businessProductId: string; name: string; productType: 'medicine' | 'retail'; brandOrLaboratory: string
  internalCode: string; barcode: string | null; retailPrice: JsonNumber; wholesalePrice: JsonNumber | null
  quantityAvailableBase: JsonNumber; units: ProductUnit[]; medicine?: PosMedicineSummary | null
}
export interface PosMedicineSummary { activeIngredients: string[]; normalizedStrength: string; dosageForm: string }
const posMedicine = nullable(object<PosMedicineSummary>({ activeIngredients: array(text), normalizedStrength: text, dosageForm: text }))
const product = object<ProductMatch>({ businessProductId: uuid, name: text, productType: oneOf('medicine', 'retail'), brandOrLaboratory: text,
  internalCode: text, barcode: nullable(text), retailPrice: decimal, wholesalePrice: nullable(decimal), quantityAvailableBase: decimal,
  units: array(productUnit), medicine: value => value === undefined ? undefined : posMedicine(value) })
export interface ProductSearch {
  directMatches: ProductMatch[]
  equivalentInBranch: { product: ProductMatch; forDirectProducts: string[]; description: string }[]
  otherBranchAvailability: { branchId: string; branchName: string; businessProductId: string; quantityAvailableBase: JsonNumber }[]
}
export const productSearch = object<ProductSearch>({ directMatches: array(product),
  equivalentInBranch: array(object({ product, forDirectProducts: array(uuid), description: text })),
  otherBranchAvailability: array(object({ branchId: uuid, branchName: text, businessProductId: uuid, quantityAvailableBase: decimal })) })

export interface MedicineInput { components: { ingredient: string; strengthNormalized: string }[]; dosageForm: string; route: string | null; sanitaryRegistration: string | null }
export interface Medicine extends MedicineInput { activeIngredients: string[]; normalizedStrength: string }
export interface Category { id: string; name: string; isActive: boolean; createdAt: string; tenantId?: string | null; productCount?: number | null }
export interface GlobalProduct { id: string; productType: 'medicine' | 'retail'; name: string; categoryId: string; brandOrLaboratory: string; barcode: string | null; medicine: Medicine | null; digemidCode?: string; adoptedProductActive?: boolean }
const traceability = oneOf('simple', 'lot', 'expiration', 'lot_and_expiration')
export type Traceability = ReturnType<typeof traceability>
export interface BusinessProduct extends GlobalProduct { tenantId: string; globalProductId: string | null; internalCode: string; retailPrice: JsonNumber; wholesalePrice: JsonNumber | null; isActive: boolean; createdAt: string; traceability?: Traceability | null }
export interface ProductDetail { product: BusinessProduct; units: ProductUnit[]; revision: string }
export interface PricesInput { retailPrice: JsonNumber; wholesalePrice: JsonNumber | null }
export interface LocalProductInput extends PricesInput { internalCode: string | null; productType: 'medicine' | 'retail'; name: string; categoryId: string; brandOrLaboratory: string; barcode: string | null; medicine: MedicineInput | null; isActive: boolean; traceability?: Traceability; initialUnits?: InitialUnitInput[]; stockIntake?: boolean }
export interface FromGlobalInput extends PricesInput { globalProductId: string; internalCode: string | null; isActive: boolean; barcode?: string | null; traceability?: Traceability; initialUnits?: InitialUnitInput[] }
export type UnitInput = Omit<ProductUnit, 'id' | 'presentationPrice'>
export type InitialUnitInput = UnitInput & { retailPricePerPresentation?: JsonNumber }
export interface UnitConfiguration { version: number; units: ProductUnit[]; presentationPricingEnabled?: boolean }
export interface UnitPriceChange { unitId: string; prices: PresentationPrices }
export type UnitChange = InitialUnitInput & { id: string | null }
const unitConfiguration = object<UnitConfiguration>({ version: uint, units: array(productUnit), presentationPricingEnabled: value => value === undefined ? undefined : boolean(value) })
const medicine = nullable(object<Medicine>({ components: array(object({ ingredient: text, strengthNormalized: text })), dosageForm: text,
  route: nullable(text), sanitaryRegistration: nullable(text), activeIngredients: array(text), normalizedStrength: text }))
const globalShape = { id: uuid, productType: oneOf('medicine', 'retail'), name: text, categoryId: uuid, brandOrLaboratory: text, barcode: nullable(text), medicine }
export const businessProduct = object<BusinessProduct>({ ...globalShape, tenantId: uuid, globalProductId: nullable(uuid), internalCode: text,
  retailPrice: decimal, wholesalePrice: nullable(decimal), isActive: boolean, createdAt: utc,
  traceability: value => value === undefined ? undefined : nullable(traceability)(value) })
export const decodeProductDetail = object<ProductDetail>({ product: businessProduct, units: array(productUnit), revision: text })
const category = object<Category>({ id: uuid, name: text, isActive: boolean, createdAt: utc,
  tenantId: value => value === undefined ? undefined : nullable(uuid)(value),
  productCount: value => value === undefined ? undefined : nullable(uint)(value) })
export const parseGlobalCatalog = array(object<GlobalProduct>({ ...globalShape, digemidCode: value => value === undefined ? undefined : text(value), adoptedProductActive: value => value === undefined ? undefined : boolean(value) }))
export type CatalogStatus = 'all' | 'active' | 'inactive'
export type CatalogProductFilters = { text: string; categoryId: string; status: 'all' | 'active' | 'inactive'; type?: 'retail' | 'medicine' }

function page(offset: number, limit: number) {
  if (!Number.isInteger(offset) || offset < 0 || offset > 10000 || !Number.isInteger(limit) || limit < 1 || limit > 100) throw new RangeError('Invalid catalog page')
  return new URLSearchParams({ offset: String(offset), limit: String(limit) })
}

export function globalCatalogQuery(offset: number, limit: number, search: string) {
  if (!Number.isInteger(offset) || offset < 0 || offset > 100_000 || !Number.isInteger(limit) || limit < 1 || limit > 100) throw new RangeError('Invalid catalog page')
  const query = new URLSearchParams({ offset: String(offset), limit: String(limit) })
  if (search.trim()) query.set('q', search.trim())
  return query
}

function scopedProduct(data: unknown, scope: TenantScope, id?: string) {
  const result = businessProduct(data)
  if (result.tenantId.toLowerCase() !== uuid(scope.tenantId).toLowerCase()) throw new ApiError(0, 'client.unexpected_response')
  if (id && result.id.toLowerCase() !== id.toLowerCase()) throw new ApiError(0, 'client.unexpected_response')
  return result
}
export function catalogApi(http: HttpClient) {
  const root = (scope: TenantScope) => `/api/tenants/${uuid(scope.tenantId)}`
  async function readPos(scope: BranchScope, query: URLSearchParams, limit: number, signal?: AbortSignal) {
    const rows = array(product)(await http.request(`${branchPath(scope)}/pos-products?${query}`, { signal, exactNumbers: true }))
    if (rows.length > limit || new Set(rows.map(row => row.businessProductId.toLowerCase())).size !== rows.length)
      throw new ApiError(0, 'client.unexpected_response')
    return rows
  }
  async function write(scope: TenantScope, path: string, body: unknown, method: 'POST' | 'PUT', signal?: AbortSignal, id?: string, intention?: OperationIntention) {
    const data = await http.request(root(scope) + path, { method, body, signal, exactNumbers: true, intention })
    try { return scopedProduct(data, scope, id) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
  }
  return {
    posProducts(scope: BranchScope, categoryId: string, offset = 0, limit = 50, signal?: AbortSignal) {
      const query = page(offset, limit)
      if (categoryId) query.set('categoryId', uuid(categoryId))
      return readPos(scope, query, limit, signal)
    },
    async posProduct(scope: BranchScope, id: string, signal?: AbortSignal) {
      const query = page(0, 1)
      query.set('productId', uuid(id))
      const [row] = await readPos(scope, query, 1, signal)
      if (row && row.businessProductId.toLowerCase() !== id.toLowerCase()) throw new ApiError(0, 'client.unexpected_response')
      return row ?? null
    },
    async operationalList(scope: BranchScope, queryText: string, categoryId: string, offset = 0, limit = 50, signal?: AbortSignal) {
      const query = page(offset, limit); if (queryText.trim()) query.set('q', queryText.trim()); if (categoryId) query.set('categoryId', uuid(categoryId))
      const rows = array(businessProduct)(await http.request(`${branchPath(scope)}/operational-products?${query}`, { signal, exactNumbers: true }))
      if (rows.length > limit || new Set(rows.map(row => row.id.toLowerCase())).size !== rows.length) throw new ApiError(0, 'client.unexpected_response')
      return rows.map(row => scopedProduct(row, scope))
    },
    async operationalCategories(scope: BranchScope, offset = 0, limit = 100, signal?: AbortSignal) {
      const rows = array(category)(await http.request(`${branchPath(scope)}/operational-categories?${page(offset, limit)}`, { signal }))
      if (rows.some(row => row.tenantId && row.tenantId !== scope.tenantId)) throw new ApiError(0, 'client.unexpected_response')
      return rows
    },
    async list(scope: TenantScope, offset = 0, limit = 50, signal?: AbortSignal, filters?: CatalogProductFilters) {
      const query = page(offset, limit)
      if (filters?.text.trim()) query.set('q', filters.text.trim())
      if (filters?.categoryId) query.set('categoryId', uuid(filters.categoryId))
      if (filters && filters.status !== 'all') query.set('status', filters.status)
      if (filters?.type) query.set('type', filters.type)
      const data = array(businessProduct)(await http.request(`${root(scope)}/products?${query}`, { signal, exactNumbers: true }))
      return data.map(item => scopedProduct(item, scope))
    },
    async capabilities(scope: TenantScope, signal?: AbortSignal) {
      return object({ presentationPricingEnabled: boolean })(await http.request(`${root(scope)}/catalog/capabilities`, { signal }))
    },
    async categories(scope: TenantScope, offset = 0, limit = 100, signal?: AbortSignal, directory?: { search: string; includeInactive?: boolean; status?: CatalogStatus }) {
      const query = page(offset, limit)
      if (directory?.search) query.set('q', directory.search)
      if (directory?.status === 'inactive') query.set('estado', 'inactivos')
      else if (directory?.status === 'all' || directory?.includeInactive) query.set('estado', 'todos')
      const rows = array(category)(await http.request(`${root(scope)}/categories?${query}`, { signal, exactNumbers: true }))
      if (rows.some(row => row.tenantId && row.tenantId !== scope.tenantId)) throw new ApiError(0, 'client.unexpected_response')
      return rows
    },
    async saveCategory(scope: TenantScope, name: string, isActive: boolean, observed?: Category) {
      const path = root(scope) + '/categories' + (observed ? '/' + uuid(observed.id) : '')
      const body = observed ? { name, isActive, expected: { name: observed.name, isActive: observed.isActive } } : { name }
      const data = await http.request(path, { method: observed ? 'PUT' : 'POST', body })
      try {
        const row = category(data)
        if (row.tenantId !== scope.tenantId || row.name !== name || row.isActive !== isActive || observed && row.id !== observed.id) throw new Error()
        return row
      } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async global(scope: TenantScope, offset = 0, limit = 50, signal?: AbortSignal, search = '', unadopted = false, adoption = false) {
      const query = globalCatalogQuery(offset, limit, search)
      if (unadopted) query.set('unadopted', 'true')
      if (adoption) query.set('adoption', 'true')
      return parseGlobalCatalog(await http.request(`${root(scope)}/global-products?${query}`, { signal, exactNumbers: true }))
    },
    async detail(scope: BranchScope, id: string, signal?: AbortSignal) {
      const result = decodeProductDetail(await http.request(`${branchPath(scope)}/products/${uuid(id)}`, { signal, exactNumbers: true }))
      scopedProduct(result.product, scope, id); return result
    },
    async ownerDetail(scope: TenantScope, id: string, signal?: AbortSignal) {
      const result = decodeProductDetail(await http.request(`${root(scope)}/products/${uuid(id)}`, { signal, exactNumbers: true }))
      scopedProduct(result.product, scope, id); return result
    },
    create: (scope: TenantScope, input: LocalProductInput, signal?: AbortSignal, intention?: OperationIntention) =>
      write(scope, '/products/local', input, 'POST', signal, undefined, intention),
    fromGlobal: (scope: TenantScope & { branchId?: string }, input: FromGlobalInput, signal?: AbortSignal, requestId?: string) =>
      write(scope, '/products/from-global', input, 'POST', signal, undefined, requestId ? { id: uuid(requestId), branchId: scope.branchId } : undefined),
    async creationReceipt(scope: BranchScope, requestId: string, signal?: AbortSignal, local = false) {
      return scopedProduct(await recoverOperation(http, scope, requestId, local ? 'product-local-v1' : 'product-adoption-v1', signal), scope)
    },
    async tenantCreationReceipt(scope: TenantScope, requestId: string, signal?: AbortSignal, local = false) {
      return scopedProduct(await recoverCatalogOperation(http, scope, requestId, local ? 'product-local-v1' : 'product-adoption-v1', signal), scope)
    },
    correctLocal: (scope: TenantScope, id: string, input: { expectedRevision: string; name: string; categoryId: string; brandOrLaboratory: string; barcode: string | null; medicine: MedicineInput | null }, signal?: AbortSignal) => write(scope, `/products/${uuid(id)}/local-data`, input, 'PUT', signal, id),
    prices: (scope: TenantScope, id: string, input: PricesInput & { expectedVersion?: number }, signal?: AbortSignal) => write(scope, `/products/${uuid(id)}/prices`, input, 'PUT', signal, id),
    status: (scope: TenantScope, id: string, isActive: boolean, signal?: AbortSignal) => write(scope, `/products/${uuid(id)}/status`, { isActive }, 'PUT', signal, id),
    async unitConfiguration(scope: TenantScope, id: string, signal?: AbortSignal) {
      return unitConfiguration(await http.request(`${root(scope)}/products/${uuid(id)}/unit-configuration`, { signal, exactNumbers: true }))
    },
    async configureUnits(scope: TenantScope, id: string, expectedVersion: number, units: UnitChange[], signal?: AbortSignal, presentationPrices?: UnitPriceChange[]) {
      if (!Number.isInteger(expectedVersion) || expectedVersion <= 0 || expectedVersion > 4294967295) throw new ApiError(400, 'request.invalid')
      const data = await http.request(`${root(scope)}/products/${uuid(id)}/unit-configuration`, { method: 'PUT', body: { expectedVersion, units, ...(presentationPrices?.length ? { presentationPrices } : {}) }, signal, exactNumbers: true })
      try { return unitConfiguration(data) } catch { throw new ApiError(0, 'client.outcome_unknown', undefined, true) }
    },
    async initializeUnits(_scope: TenantScope, _id: string, _units: UnitInput[], _signal?: AbortSignal): Promise<ProductUnit[]> {
      void [_scope, _id, _units, _signal]
      // Compatibility guard: callers must obtain a version and use configureUnits. Never fallback to old PUT.
      throw new ApiError(409, 'catalog.units_legacy_write_blocked')
    },
    async search(scope: BranchScope, query: string, limit = 20, signal?: AbortSignal) {
    if (!Number.isInteger(limit) || limit < 1 || limit > 50) throw new RangeError('Search limit must be 1–50')
    const parameters = new URLSearchParams({ q: query, limit: String(limit) })
    return productSearch(await http.request(`${branchPath(scope)}/products/search?${parameters}`, { signal, exactNumbers: true }))
  } }
}
