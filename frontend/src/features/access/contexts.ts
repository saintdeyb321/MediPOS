import { createContext } from 'react'
import type { MediPosService, Session, Branch, AccessContext } from './contracts'
import type { HttpClient } from '../../shared/api/http'
export interface Runtime { service: MediPosService; http?: HttpClient; preview: boolean; initiallyExpired?: boolean }
export const RuntimeContext = createContext<Runtime | null>(null)
export const AuthContext = createContext<{ expired: boolean; reset: () => void }>({ expired: false, reset: () => {} })
export interface TenantWorkspace {
  tenantId: string; tenantName: string; access: AccessContext; session: Session; base: string
  branchId: string | null; branch: Branch | null; viewReady?: boolean
}
export interface Workspace extends TenantWorkspace { branchId: string; branch: Branch }
export const TenantWorkspaceContext = createContext<TenantWorkspace | null>(null)
export const WorkspaceContext = createContext<Workspace | null>(null)
