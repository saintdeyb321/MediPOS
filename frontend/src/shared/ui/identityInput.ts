export const isRuc = (value: string) => /^\d{11}$/.test(value.trim())
export function validRuc(value: string) {
  const ruc = value.trim()
  if (!isRuc(ruc) || /^0+$/.test(ruc)) return false
  const total = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2].reduce((sum, weight, index) => sum + weight * Number(ruc[index]), 0)
  return (11 - total % 11) % 10 === Number(ruc[10])
}
export const validLegalName = (value: string) => value.trim().length > 0 && value.trim().length <= 256 &&
  !/^[\p{Nd}\s]+$/u.test(value.trim()) && !/\p{Cc}/u.test(value.trim())
export const isEmail = (value: string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.trim())
export const isGmail = (value: string) => isEmail(value) && /@gmail\.com$/i.test(value.trim())
