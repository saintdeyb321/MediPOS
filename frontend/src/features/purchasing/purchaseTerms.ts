import { commercialMoneyInput } from '../../shared/api/decimal'
import { dateOnly } from '../../shared/api/contracts'
import type { PurchaseTerms } from './api'

export const emptyTerms = { enabled: false, date: '', condition: 'cash' as 'cash' | 'credit', due: '', total: '', type: '', series: '', number: '' }
export type TermsDraft = typeof emptyTerms

export function readTerms(draft: TermsDraft, hasSupplier: boolean, supplierRuc: string | null | undefined): PurchaseTerms | null {
  const credit = draft.condition === 'credit'
  const total = commercialMoneyInput(draft.total, !credit)
  if (!total || (credit && !hasSupplier)) return null
  const series = draft.series.trim()
  const number = draft.number.trim()
  const hasDocument = Boolean(draft.type || series || number)
  if (hasDocument && (!draft.type || !/^[A-Za-z0-9]{1,8}$/.test(series) || !/^\d{1,20}$/.test(number) ||
    !/[1-9]/.test(number) || !supplierRuc || !/^\d{11}$/.test(supplierRuc))) return null
  try {
    const commercialDate = dateOnly(draft.date)
    const dueDate = credit ? dateOnly(draft.due) : null
    if (dueDate !== null && dueDate < commercialDate) return null
    return { commercialDate, paymentCondition: draft.condition, dueDate, documentaryTotal: total,
      document: hasDocument ? { type: draft.type, series, number } : null }
  } catch { return null }
}
