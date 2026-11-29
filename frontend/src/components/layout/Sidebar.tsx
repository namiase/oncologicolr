import { useState, type ReactNode } from 'react'
import { NavLink, useLocation } from 'react-router'
import { ChevronDown, PanelLeftClose, PanelLeftOpen } from 'lucide-react'
import { cn } from '@/lib/cn'
import { renderMenuIcon } from '@/lib/icons'
import { useAuthStore } from '@/stores/authStore'
import { MenuCodes, type MenuItem } from '@/types/api'
import { CompanyLogo } from './CompanyLogo'
import { routeParentOf } from './routeParents'

/** Título de la sección que agrupa las opciones del módulo (Inicio, Entrevista preliminar, Reportes). */
const MODULE_SECTION = 'Trabajo social'

/**
 * Grupos que se muestran como sección con título propio (Configuración). Los demás grupos
 * (p. ej. Entrevista preliminar) son opciones del módulo que se despliegan al hacer clic.
 */
const SECTION_GROUPS = new Set<string>([MenuCodes.Configuration])

interface Section {
  id: string
  title: string
  items: MenuItem[]
}

const toSections = (menus: MenuItem[]): Section[] =>
  [
    { id: 'module', title: MODULE_SECTION, items: menus.filter((m) => !SECTION_GROUPS.has(m.code)) },
    ...menus.filter((m) => SECTION_GROUPS.has(m.code)).map((m) => ({ id: m.id, title: m.title, items: m.children })),
  ].filter((s) => s.items.length > 0)

const allPaths = (menus: MenuItem[]): string[] =>
  menus.flatMap((m) => [...(m.path ? [m.path] : []), ...allPaths(m.children)])

const itemClass = (active: boolean, collapsed: boolean) =>
  cn(
    'relative flex items-center gap-3 rounded-lg py-3 text-sm font-medium transition-colors lg:py-2',
    collapsed ? 'justify-center px-0' : 'px-3',
    active
      ? cn(
          'bg-teal-400/12 font-semibold text-teal-300',
          // Barra en el borde del menú que marca la opción actual.
          'before:absolute before:inset-y-2 before:w-[3px] before:rounded-r before:bg-teal-400',
          collapsed ? 'before:-left-2' : 'before:-left-3',
        )
      : 'text-sidebar-text hover:bg-white/5 hover:text-white',
  )

interface SidebarProps {
  /** Menú reducido: solo iconos (escritorio). */
  collapsed?: boolean
  /** Si se indica, muestra el botón para reducir/expandir el menú. */
  onToggleCollapse?: () => void
  onNavigate?: () => void
}

export function Sidebar({ collapsed = false, onToggleCollapse, onNavigate }: SidebarProps) {
  const menus = useAuthStore((s) => s.user?.menus ?? [])
  const sections = toSections(menus)
  const { pathname } = useLocation()
  // Pantallas sin opción propia (p. ej. Editar informe) marcan la opción a la que pertenecen.
  const parentPath = routeParentOf(pathname)?.parent
  const paths = allPaths(menus)

  /** Opción actual. Con rutas anidadas (/informes y /informes/nuevo) gana la exacta. */
  const isActive = (item: MenuItem): boolean => {
    if (!item.path) return false
    if (item.path === parentPath || pathname === item.path) return true
    const nested = pathname.startsWith(`${item.path}/`)
    return nested && !paths.some((p) => p !== item.path && p.startsWith(`${item.path}/`) && (pathname === p || pathname.startsWith(`${p}/`)))
  }

  const link = (item: MenuItem, nestedLevel = false) => (
    <NavLink
      to={item.path ?? '#'}
      title={collapsed ? item.title : undefined}
      // El estado activo lo decide isActive (también para Editar informe → Consultar).
      className={() => cn(itemClass(isActive(item), collapsed), nestedLevel && !collapsed && 'pl-11')}
      end
      onClick={onNavigate}
    >
      {nestedLevel && !collapsed ? null : renderMenuIcon(item.icon)}
      <span className={collapsed ? 'sr-only' : undefined}>{item.title}</span>
    </NavLink>
  )

  return (
    <div className="flex h-full flex-col bg-sidebar">
      <div className={cn('flex h-16 shrink-0 items-center border-b border-sidebar-line', collapsed ? 'justify-center' : 'px-5')}>
        <CompanyLogo size="sm" framed showName={!collapsed} nameClassName="text-sm text-white" />
      </div>

      <nav aria-label="Menú principal" className={cn('flex-1 overflow-y-auto py-3', collapsed ? 'px-2' : 'px-3')}>
        {sections.map((section, index) => (
          <div key={section.id} className={cn(index > 0 && (collapsed ? 'mt-3 border-t border-sidebar-line pt-3' : 'mt-4'))}>
            {collapsed ? (
              <p className="sr-only">{section.title}</p>
            ) : (
              <p className="px-3 pt-1 pb-2 text-[11px] font-bold tracking-[0.08em] text-sidebar-muted uppercase">{section.title}</p>
            )}
            <ul className="space-y-0.5">
              {section.items.map((item) =>
                item.children.length > 0 ? (
                  collapsed ? (
                    // Menú reducido: las opciones del grupo se muestran como iconos sueltos.
                    item.children.map((child) => <li key={child.id}>{link(child)}</li>)
                  ) : (
                    <MenuGroup key={item.id} item={item} active={item.children.some(isActive)}>
                      {item.children.map((child) => (
                        <li key={child.id}>{link(child, true)}</li>
                      ))}
                    </MenuGroup>
                  )
                ) : (
                  <li key={item.id}>{link(item)}</li>
                ),
              )}
            </ul>
          </div>
        ))}
      </nav>

      <div className={cn('border-t border-sidebar-line py-2', collapsed ? 'px-2' : 'px-3')}>
        {onToggleCollapse ? (
          <button
            type="button"
            onClick={onToggleCollapse}
            title={collapsed ? 'Expandir menú' : 'Reducir menú'}
            aria-label={collapsed ? 'Expandir menú' : 'Reducir menú'}
            className={cn(itemClass(false, collapsed), 'w-full text-sidebar-muted')}
          >
            {collapsed ? (
              <PanelLeftOpen className="size-5 shrink-0" aria-hidden />
            ) : (
              <>
                <PanelLeftClose className="size-5 shrink-0" aria-hidden />
                <span className="flex-1 text-left">Reducir menú</span>
                <span className="text-xs">v1.0</span>
              </>
            )}
          </button>
        ) : (
          <p className="px-2 py-1 text-xs text-sidebar-muted">Versión 1.0</p>
        )}
      </div>
    </div>
  )
}

/**
 * Opción que se despliega (p. ej. Entrevista preliminar → Consultar y Crear). Está abierta mientras
 * se está en una de sus pantallas; un clic la abre o la cierra.
 */
function MenuGroup({ item, active, children }: { item: MenuItem; active: boolean; children: ReactNode }) {
  // null = sigue a la pantalla actual; true/false = lo que eligió la usuaria con un clic.
  const [chosen, setChosen] = useState<boolean | null>(null)
  const open = chosen ?? active
  const listId = `menu-${item.id}`

  return (
    <li>
      <button
        type="button"
        aria-expanded={open}
        aria-controls={listId}
        onClick={() => setChosen(!open)}
        // Cerrado y con una de sus pantallas abierta: se marca el grupo.
        className={cn(itemClass(active && !open, false), 'w-full text-left')}
      >
        {renderMenuIcon(item.icon)}
        <span className="flex-1">{item.title}</span>
        <ChevronDown className={cn('size-4 shrink-0 transition-transform duration-200', open && 'rotate-180')} aria-hidden />
      </button>
      {open && (
        <ul id={listId} className="mt-0.5 space-y-0.5">
          {children}
        </ul>
      )}
    </li>
  )
}
