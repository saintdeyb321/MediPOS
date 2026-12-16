import { createContext, useContext } from 'react'

export type ToastTone = 'success' | 'warning' | 'error'
export const ToastContext = createContext<(tone: ToastTone, message: string) => void>(() => {})
export const useToast = () => useContext(ToastContext)
