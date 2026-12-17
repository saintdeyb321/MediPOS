import { ArrowLeftRight, Banknote, BarChart3, Bell, Boxes, ClipboardList, CloudOff, LayoutDashboard, Package, Settings2, ShoppingBasket, UsersRound } from 'lucide-react'
import type { LucideIcon } from 'lucide-react'
import type { TenantRole } from '../features/access'
import type { Availability } from '../shared/ui/availability'
export interface NavigationItem { id: string; label: string; description: string; icon: LucideIcon; roles: TenantRole[]; section: 'operation' | 'management'; availability: Availability }
export const navigation: NavigationItem[] = [
  { id: '', label: 'Inicio', description: 'Tu espacio de trabajo', icon: LayoutDashboard, roles: ['owner', 'pharmacist', 'cashier'], section: 'operation', availability: 'implemented' },
  { id: 'ventas', label: 'Punto de venta', description: 'Buscar, vender, cobrar e imprimir el ticket o seguir vendiendo', icon: ShoppingBasket, roles: ['owner', 'pharmacist', 'cashier'], section: 'operation', availability: 'implemented' },
  { id: 'productos', label: 'Productos', description: 'Catálogo, precios y presentaciones versionadas', icon: Package, roles: ['owner'], section: 'operation', availability: 'implemented' },
  { id: 'categorias', label: 'Categorías', description: 'Categorías globales y productos de la botica', icon: Boxes, roles: ['owner'], section: 'management', availability: 'implemented' },
  { id: 'inventario', label: 'Inventario', description: 'Stock, lotes, vencimientos y ajustes autorizados', icon: Boxes, roles: ['owner', 'pharmacist'], section: 'operation', availability: 'implemented' },
  { id: 'abastecimiento', label: 'Abastecimiento', description: 'Registrar compras, consultar ingresos y pagos', icon: ClipboardList, roles: ['owner'], section: 'operation', availability: 'implemented' },
  { id: 'compras', label: 'Ingresos de mercadería', description: 'Registrar recepción, revisar y confirmar mercadería', icon: ClipboardList, roles: ['pharmacist'], section: 'operation', availability: 'implemented' },
  { id: 'caja', label: 'Caja', description: 'Apertura, movimientos, cierre y conciliación', icon: Banknote, roles: ['owner', 'pharmacist', 'cashier'], section: 'operation', availability: 'implemented' },
  { id: 'transferencias', label: 'Transferencias', description: 'Mercadería y sencillo entre sucursales autorizadas', icon: ArrowLeftRight, roles: ['owner', 'pharmacist', 'cashier'], section: 'operation', availability: 'implemented' },
  { id: 'notificaciones', label: 'Notificaciones', description: 'Alertas y lecturas de tu membresía', icon: Bell, roles: ['owner', 'pharmacist', 'cashier'], section: 'operation', availability: 'implemented' },
  { id: 'reportes', label: 'Reportes', description: 'Consultas, exportaciones y comisiones', icon: BarChart3, roles: ['owner'], section: 'management', availability: 'implemented' },
  { id: 'comisiones', label: 'Comisiones', description: 'Configuración de reglas y revisiones', icon: Banknote, roles: ['owner'], section: 'management', availability: 'implemented' },
  { id: 'empleados', label: 'Personal', description: 'Integrantes, autorizaciones Gmail, sucursales y horarios', icon: UsersRound, roles: ['owner'], section: 'management', availability: 'implemented' },
  { id: 'sincronizacion', label: 'Contingencia', description: 'Preparación del catálogo, cola local y conflictos del servidor', icon: CloudOff, roles: ['owner', 'pharmacist', 'cashier'], section: 'operation', availability: 'implemented' },
  { id: 'configuracion', label: 'Configuración', description: 'Datos fiscales, sucursales, plan y licencia', icon: Settings2, roles: ['owner'], section: 'management', availability: 'implemented' },
]
export const availableNavigation = (role: TenantRole) => navigation.filter(item => item.roles.includes(role))

export const tenantModules = new Set(['productos', 'categorias', 'comisiones', 'empleados', 'configuracion'])
