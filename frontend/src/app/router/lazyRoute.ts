import { lazy } from 'react'
import type { ComponentType } from 'react'

export class RouteAssetsError extends Error {}

export function lazyWithBoundary<Props>(load: () => Promise<{ default: ComponentType<Props> }>) {
  return lazy(async () => {
    try { return await load() }
    catch (cause) { throw new RouteAssetsError('No se pudieron cargar los recursos de la sección.', { cause }) }
  })
}

export const lazyRoute = lazyWithBoundary<object>
export const lazyEmbeddedRoute = lazyWithBoundary<{ embedded?: boolean }>

