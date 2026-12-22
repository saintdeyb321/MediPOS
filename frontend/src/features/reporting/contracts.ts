import { array, boolean, dateOnly, decimal, nullable, object, oneOf, text, uint, utc, uuid } from '../../shared/api/contracts'
import type { Decoder } from '../../shared/api/contracts'
import type { JsonNumber } from '../../shared/api/exactJson'
import { ApiError } from '../../shared/api/http'

// Reporting/GetOwnerBranchOverview, OperationalReadModels and GetOwnerCommissionsReport.
export const count: Decoder<JsonNumber> = input => { const value = decimal(input); if (!/^\d+$/.test(value.literal) || BigInt(value.literal) > 9223372036854775807n) throw new ApiError(0, 'client.unexpected_response'); return value }
export const periodKinds = ['day', 'week', 'month', 'year', 'custom'] as const
export type PeriodKind = typeof periodKinds[number]
export const dimensions = ['branch', 'employee', 'product', 'category'] as const
export type Dimension = typeof dimensions[number]
export const sorts = ['sales_amount_desc', 'sales_amount_asc', 'sale_count_desc', 'sale_count_asc', 'product_name_asc', 'employee_name_asc', 'branch_name_asc'] as const
export type SalesSort = typeof sorts[number]
export interface Period { type: PeriodKind; fromLocalDate: string; toLocalDate: string; startUtc: string; endExclusiveUtc: string; timeZoneId: string }
interface Base { tenantId: string; generatedAtUtc: string }
interface Scoped extends Base { branchId: string | null }
interface Page { offset: number; limit: number }
export interface OverviewMetrics { netSalesAmount: JsonNumber; confirmedSaleCount: JsonNumber; voidedSaleCount: JsonNumber; openCashSessionCount: JsonNumber; expiringLotCount: JsonNumber; expiredLotCount: JsonNumber; pendingProductTransfersBeforeDispatchInCount: JsonNumber; inTransitProductTransfersInCount: JsonNumber; pendingProductTransfersBeforeDispatchOutCount: JsonNumber; pendingCashTransfersInCount: JsonNumber }
export interface Overview extends Base { periodStartUtc: string; periodEndExclusiveUtc: string; branches: (OverviewMetrics & { branchId: string; branchName: string; isMainHub: boolean; productsWithAvailableStockCount: JsonNumber })[]; consolidatedTotals: OverviewMetrics & { branchProductAvailabilityCount: JsonNumber } }
export interface Dashboard extends Scoped { period: Period; metrics: { netSalesAmount: JsonNumber; confirmedSaleCount: JsonNumber; voidedSaleCount: JsonNumber; openCashSessionCount: JsonNumber; currentInventoryCapitalAmount: JsonNumber; expiredInventoryCapitalAmount: JsonNumber; expiringInventoryCapitalAmount: JsonNumber; expiringLotCount: JsonNumber; expiredLotCount: JsonNumber; criticalStockProductCount: JsonNumber }; averageTicketAmount: JsonNumber }
export interface SalesRow { groupId: string; groupName: string | null; salesAmount: JsonNumber; saleCount: JsonNumber; baseQuantitySold: JsonNumber | null }
export interface Sales extends Scoped, Page { period: Period; dimension: Dimension; sort: SalesSort; employeeMembershipId: string | null; businessProductId: string | null; categoryId: string | null; rows: SalesRow[]; totals: { groupCount: JsonNumber; distinctSaleCount: JsonNumber; salesAmount: JsonNumber }; amountBasis: 'whole_sale_headers' | 'matching_sale_lines' }
export interface StockRow { branchId: string; branchName: string; businessProductId: string; productName: string; isProductActive: boolean; physicalStockBase: JsonNumber; sellableStockBase: JsonNumber; minimumStockBase: JsonNumber | null; isCritical: boolean; thresholdStatus: 'configured' | 'not_configured' }
export interface StockRisk extends Scoped, Page { todayLocal: string; businessProductId: string | null; criticalOnly: boolean; rows: StockRow[]; totals: { branchProductCount: JsonNumber; criticalStockProductCount: JsonNumber } }
export interface ExpirationRow { inventoryLotId: string; businessProductId: string; productName: string; branchId: string; batchNumber: string | null; expirationDate: string; quantityAvailableBase: JsonNumber; state: 'expired' | 'expiring' | 'later' }
export interface Expirations extends Scoped, Page { todayLocal: string; fromExpirationDate: string; toExpirationDate: string; rows: ExpirationRow[]; totals: { lotCount: JsonNumber; expiredLotCount: JsonNumber; expiringLotCount: JsonNumber; laterLotCount: JsonNumber } }
export interface CapitalMetrics { totalInventoryCapital: JsonNumber; expiredInventoryCapital: JsonNumber; expiringInventoryCapital: JsonNumber; reservedInventoryCapital?: JsonNumber; sellableInventoryCapital?: JsonNumber; inTransitInventoryCapital?: JsonNumber }
export interface Capital extends Scoped { todayLocal: string; branches: (CapitalMetrics & { branchId: string })[]; totals: CapitalMetrics;
  pendingIntakeCapital?: JsonNumber; pendingLotsWithoutCost?: JsonNumber; assignedLotsWithoutCost?: JsonNumber }
export interface RotationRow { businessProductId: string; productName: string; categoryId: string; salesCount: JsonNumber; baseQuantitySold: JsonNumber; salesAmount: JsonNumber; currentSellableStockBase: JsonNumber }
export interface Rotation extends Scoped, Page { period: Period; mode: 'top' | 'low_activity'; rows: RotationRow[]; totals: { productCount: JsonNumber; salesAmount: JsonNumber } }
export interface CommissionRow { commissionEntryId: string; saleId: string; saleLineId: string; branchId: string; sellerMembershipId: string; sellerName: string | null; businessProductId: string; productName: string | null; confirmedAtUtc: string; originalEarnedAmount: JsonNumber; compensatedAmount: JsonNumber; currentNetAmount: JsonNumber; reversedAtUtc: string | null }
export interface CommissionSellerRank { sellerMembershipId: string; sellerName: string | null; currentNetAmount: JsonNumber }
export interface Commissions extends Base, Page { sellerRanking?: CommissionSellerRank[]; periodStartUtc: string; periodEndExclusiveUtc: string; rows: CommissionRow[]; totals: { earnedEntryCount: JsonNumber; originalEarnedAmount: JsonNumber; compensatedAmount: JsonNumber; currentNetAmount: JsonNumber } }
export interface ReportTypes { overview: Overview; dashboard: Dashboard; sales: Sales; 'stock-risk': StockRisk; expirations: Expirations; 'inventory-capital': Capital; 'product-rotation': Rotation; commissions: Commissions }
export type ReportKind = keyof ReportTypes
export type ReportResult = { [K in ReportKind]: { kind: K; data: ReportTypes[K] } }[ReportKind]
const base = { tenantId: uuid, generatedAtUtc: utc }; const scoped = { ...base, branchId: nullable(uuid) }; const page = { offset: uint, limit: uint }
const period = object<Period>({ type: oneOf(...periodKinds), fromLocalDate: dateOnly, toLocalDate: dateOnly, startUtc: utc, endExclusiveUtc: utc, timeZoneId: text })
const overviewMetrics = { netSalesAmount: decimal, confirmedSaleCount: count, voidedSaleCount: count, openCashSessionCount: count, expiringLotCount: count, expiredLotCount: count, pendingProductTransfersBeforeDispatchInCount: count, inTransitProductTransfersInCount: count, pendingProductTransfersBeforeDispatchOutCount: count, pendingCashTransfersInCount: count }
const optionalCapital = (value: unknown) => value === undefined ? undefined : decimal(value)
const capitalMetrics = { totalInventoryCapital: decimal, expiredInventoryCapital: decimal, expiringInventoryCapital: decimal,
  reservedInventoryCapital: optionalCapital, sellableInventoryCapital: optionalCapital, inTransitInventoryCapital: optionalCapital }
export const reportDecoders: { [K in ReportKind]: Decoder<ReportTypes[K]> } = {
  overview: object<Overview>({ ...base, periodStartUtc: utc, periodEndExclusiveUtc: utc, branches: array(object({ ...overviewMetrics, branchId: uuid, branchName: text, isMainHub: boolean, productsWithAvailableStockCount: count })), consolidatedTotals: object({ ...overviewMetrics, branchProductAvailabilityCount: count }) }),
  dashboard: object<Dashboard>({ ...scoped, period, averageTicketAmount: decimal, metrics: object({ netSalesAmount: decimal, confirmedSaleCount: count, voidedSaleCount: count, openCashSessionCount: count, currentInventoryCapitalAmount: decimal, expiredInventoryCapitalAmount: decimal, expiringInventoryCapitalAmount: decimal, expiringLotCount: count, expiredLotCount: count, criticalStockProductCount: count }) }),
  sales: object<Sales>({ ...scoped, ...page, period, dimension: oneOf(...dimensions), sort: oneOf(...sorts), employeeMembershipId: nullable(uuid), businessProductId: nullable(uuid), categoryId: nullable(uuid), rows: array(object<SalesRow>({ groupId: uuid, groupName: nullable(text), salesAmount: decimal, saleCount: count, baseQuantitySold: nullable(decimal) })), totals: object({ groupCount: count, distinctSaleCount: count, salesAmount: decimal }), amountBasis: oneOf('whole_sale_headers', 'matching_sale_lines') }),
  'stock-risk': object<StockRisk>({ ...scoped, ...page, todayLocal: dateOnly, businessProductId: nullable(uuid), criticalOnly: boolean, rows: array(object<StockRow>({ branchId: uuid, branchName: text, businessProductId: uuid, productName: text, isProductActive: boolean, physicalStockBase: decimal, sellableStockBase: decimal, minimumStockBase: nullable(decimal), isCritical: boolean, thresholdStatus: oneOf('configured', 'not_configured') })), totals: object({ branchProductCount: count, criticalStockProductCount: count }) }),
  expirations: object<Expirations>({ ...scoped, ...page, todayLocal: dateOnly, fromExpirationDate: dateOnly, toExpirationDate: dateOnly, rows: array(object<ExpirationRow>({ inventoryLotId: uuid, businessProductId: uuid, productName: text, branchId: uuid, batchNumber: nullable(text), expirationDate: dateOnly, quantityAvailableBase: decimal, state: oneOf('expired', 'expiring', 'later') })), totals: object({ lotCount: count, expiredLotCount: count, expiringLotCount: count, laterLotCount: count }) }),
  'inventory-capital': object<Capital>({ ...scoped, todayLocal: dateOnly, branches: array(object({ branchId: uuid, ...capitalMetrics })),
    totals: object(capitalMetrics), pendingIntakeCapital: optionalCapital,
    pendingLotsWithoutCost: value => value === undefined ? undefined : count(value),
    assignedLotsWithoutCost: value => value === undefined ? undefined : count(value) }),
  'product-rotation': object<Rotation>({ ...scoped, ...page, period, mode: oneOf('top', 'low_activity'), rows: array(object<RotationRow>({ businessProductId: uuid, productName: text, categoryId: uuid, salesCount: count, baseQuantitySold: decimal, salesAmount: decimal, currentSellableStockBase: decimal })), totals: object({ productCount: count, salesAmount: decimal }) }),
  commissions: object<Commissions>({ ...base, ...page, periodStartUtc: utc, periodEndExclusiveUtc: utc,
    sellerRanking: value => value === undefined ? undefined : array(object<CommissionSellerRank>({ sellerMembershipId: uuid, sellerName: nullable(text), currentNetAmount: decimal }))(value), rows: array(object<CommissionRow>({ commissionEntryId: uuid, saleId: uuid, saleLineId: uuid, branchId: uuid, sellerMembershipId: uuid, sellerName: nullable(text), businessProductId: uuid, productName: nullable(text), confirmedAtUtc: utc, originalEarnedAmount: decimal, compensatedAmount: decimal, currentNetAmount: decimal, reversedAtUtc: nullable(utc) })), totals: object({ earnedEntryCount: count, originalEarnedAmount: decimal, compensatedAmount: decimal, currentNetAmount: decimal }) }),
}
