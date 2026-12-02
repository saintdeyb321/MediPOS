import { lazy } from 'react'
import type { ComponentType } from 'react'

export class RouteAssetsError extends Error {}

export function lazyRoute(load: () => Promise<{ default: ComponentType }>) {
  return lazy(async () => {
    try { return await load() }
    catch (cause) { throw new RouteAssetsError('No se pudieron cargar los recursos de la sección.', { cause }) }
  })
}

