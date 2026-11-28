import { createContext } from 'react'
import type { Dispatch, SetStateAction } from 'react'
import type { CartLine } from './cart'

export interface VolatileCart { cashId: string | null; lines: CartLine[] }
export const emptyCart: VolatileCart = { cashId: null, lines: [] }
export const VolatileCartContext = createContext<[VolatileCart, Dispatch<SetStateAction<VolatileCart>>] | null>(null)

export function observeDrawer(cart: VolatileCart, cashId: string | null): VolatileCart {
  if (cart.cashId === cashId) return cart
  return { cashId, lines: cart.cashId === null ? cart.lines : [] }
}
