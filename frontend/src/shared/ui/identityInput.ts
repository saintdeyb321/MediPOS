export const isRuc = (value: string) => /^\d{11}$/.test(value.trim())
export const isEmail = (value: string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.trim())
export const isGmail = (value: string) => isEmail(value) && /@gmail\.com$/i.test(value.trim())
