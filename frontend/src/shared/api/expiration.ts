export function expirationBand(days: number | null | undefined) {
  if (days == null || days > 30) return null
  if (days < 0) return { label: 'Vencido', tone: 'error' } as const
  if (days === 0) return { label: 'Vence hoy', tone: 'error' } as const
  if (days <= 7) return { label: '1–7 días', tone: 'warning' } as const
  if (days <= 15) return { label: '8–15 días', tone: 'warning' } as const
  return { label: '16–30 días', tone: 'info' } as const
}
