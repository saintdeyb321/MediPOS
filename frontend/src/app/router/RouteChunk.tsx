import { Component, Suspense } from 'react'
import type { ReactNode } from 'react'
import { useLocation, useParams } from 'react-router'
import { LoadingState } from '../../shared/ui/States'
import { Notice } from '../../shared/ui/Notice'

import { RouteAssetsError } from './lazyRoute'
import { tenantModules } from '../navigation'

class RouteAssetBoundary extends Component<{ children: ReactNode }, { error: unknown }> {
  state: { error: unknown } = { error: null }

  static getDerivedStateFromError(error: unknown) { return { error } }

  render() {
    const error = this.state.error
    if (error instanceof RouteAssetsError)
      return <Notice tone="error">No se pudo abrir esta sección. Puedes seguir trabajando desde el menú.</Notice>
    if (error) throw error
    return this.props.children
  }
}

export function RouteChunk({ children }: { children: ReactNode }) {
  const { pathname } = useLocation()
  const { tenantId } = useParams()
  const section = pathname.split('/')[5] ?? ''
  const key = tenantId && tenantModules.has(section) ? `${tenantId}/${section}` : pathname
  return <RouteAssetBoundary key={key}>
    <Suspense fallback={<LoadingState label="Abriendo sección…" />}>{children}</Suspense>
  </RouteAssetBoundary>
}
