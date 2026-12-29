import { useCallback, useEffect, useRef, useState } from 'react'
import { NavLink, Outlet, useLocation, useMatches, useNavigation } from 'react-router'
import { usePluginRegistry } from '../../plugins/index.ts'
import { ChevronRightIcon, CloseIcon, ModelIcon, MediaIcon, PulseIcon, LogoMark, MenuIcon, PanelIcon, PluginsIcon } from '../../ui/icons.tsx'

const collapsePreference = 'ordycms.sidebar.collapsed.v1'
const mobileQuery = '(max-width: 767px)'
const navigationGroups = [
  { id: 'workspace', label: 'Рабочая область' },
  { id: 'content', label: 'Контент' },
  { id: 'system', label: 'Система' },
] as const

function readCollapsePreference() {
  try {
    return window.localStorage.getItem(collapsePreference) === 'true'
  } catch {
    return false
  }
}

function isRouteHandle(handle: unknown): handle is { title: string; pluginId: string } {
  return typeof handle === 'object' && handle !== null && 'title' in handle && typeof handle.title === 'string'
}

export function AppShell({ initialLoading = false }: { initialLoading?: boolean }) {
  const registry = usePluginRegistry()
  const location = useLocation()
  const matches = useMatches()
  const navigation = useNavigation()
  const [showContent, setShowContent] = useState(true)
  const [collapsed, setCollapsed] = useState(readCollapsePreference)
  const [isMobile, setIsMobile] = useState(() => window.matchMedia(mobileQuery).matches)
  const [mobileDrawer, setMobileDrawer] = useState(() => ({ location: location.key, open: false }))
  const mobileOpen = mobileDrawer.location === location.key && mobileDrawer.open
  const closeMobileMenu = useCallback(() => setMobileDrawer(current => ({ ...current, open: false })), [])
  const sidebarRef = useRef<HTMLElement>(null)
  const closeRef = useRef<HTMLButtonElement>(null)
  const mobileToggleRef = useRef<HTMLButtonElement>(null)
  const drawerOpenerRef = useRef<HTMLButtonElement>(null)
  const routeHandle = [...matches].reverse().map(match => match.handle).find(isRouteHandle)
  const title = routeHandle?.title ?? 'OrdyCMS'
  const loading = initialLoading || navigation.state !== 'idle'

  if (mobileDrawer.location !== location.key) {
    setMobileDrawer({ location: location.key, open: false })
  }

  useEffect(() => {
    const media = window.matchMedia(mobileQuery)
    const handleChange = () => {
      setIsMobile(media.matches)
      if (!media.matches) {
        closeMobileMenu()
      }
    }
    media.addEventListener('change', handleChange)
    return () => media.removeEventListener('change', handleChange)
  }, [closeMobileMenu])

  useEffect(() => {
    if (!isMobile || !mobileOpen) {
      return
    }

    const previousOverflow = document.body.style.overflow
    const previousFocus = drawerOpenerRef.current ?? mobileToggleRef.current
    document.body.style.overflow = 'hidden'
    let focusFrame = window.requestAnimationFrame(() => {
      closeRef.current?.focus({ preventScroll: true })
      if (!sidebarRef.current?.contains(document.activeElement)) {
        focusFrame = window.requestAnimationFrame(() => closeRef.current?.focus({ preventScroll: true }))
      }
    })

    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        closeMobileMenu()
        return
      }
      if (event.key !== 'Tab') {
        return
      }

      const focusable = Array.from(sidebarRef.current?.querySelectorAll<HTMLElement>('a[href], button:not([disabled]), [tabindex]:not([tabindex="-1"])') ?? [])
        .filter(element => element.getClientRects().length > 0)
      const first = focusable[0]
      const last = focusable.at(-1)
      if (!first || !last) {
        event.preventDefault()
        return
      }
      if (event.shiftKey && (document.activeElement === first || !sidebarRef.current?.contains(document.activeElement))) {
        event.preventDefault()
        last.focus()
      } else if (!event.shiftKey && (document.activeElement === last || !sidebarRef.current?.contains(document.activeElement))) {
        event.preventDefault()
        first.focus()
      }
    }

    document.addEventListener('keydown', handleKeyDown)
    return () => {
      window.cancelAnimationFrame(focusFrame)
      document.removeEventListener('keydown', handleKeyDown)
      document.body.style.overflow = previousOverflow
      if (previousFocus?.isConnected) {
        previousFocus.focus({ preventScroll: true })
      }
    }
  }, [closeMobileMenu, isMobile, mobileOpen])

  function openMobileMenu() {
    drawerOpenerRef.current = mobileToggleRef.current
    setMobileDrawer({ location: location.key, open: true })
  }

  function toggleCollapsed() {
    const next = !collapsed
    setCollapsed(next)
    try {
      window.localStorage.setItem(collapsePreference, String(next))
    } catch {
      return
    }
  }

  return (
    <div className="app-shell" data-collapsed={collapsed}>
      <a className="skip-link" href="#main-content">К содержимому</a>
      {isMobile && mobileOpen && <button aria-label="Закрыть меню" className="sidebar-backdrop" onClick={closeMobileMenu} tabIndex={-1} type="button" />}
      <aside
        aria-label="Главное меню"
        aria-modal={isMobile && mobileOpen ? true : undefined}
        className="app-sidebar"
        data-open={mobileOpen}
        id="app-sidebar"
        ref={sidebarRef}
        role={isMobile && mobileOpen ? 'dialog' : undefined}
      >
        <div className="sidebar-brand-row">
          <NavLink aria-label="OrdyCMS, главная" className="sidebar-brand" to="/">
            <LogoMark className="brand-mark" />
            <span className="brand-name">Ordy<span>CMS</span></span>
          </NavLink>
          <button aria-label="Закрыть меню" className="icon-button mobile-close" onClick={closeMobileMenu} ref={closeRef} type="button">
            <CloseIcon />
          </button>
        </div>

        <nav aria-label="Разделы" className="sidebar-navigation" id="primary-navigation">
          {navigationGroups.map(group => {
            const items = registry.navigation.filter(item => item.group === group.id)
            if (items.length === 0) {
              return null
            }
            const content = group.id === 'content'
            const expanded = !content || (showContent && (!collapsed || isMobile))
            return (
              <div className="navigation-group" key={group.id}>
                {content && <button className="navigation-item nav-toggle" type="button" aria-expanded={expanded}
                  aria-label="Контент" title="Контент" aria-controls="content-navigation" onClick={() => {
                    if (collapsed && !isMobile) toggleCollapsed()
                    setShowContent(!expanded)
                  }}>
                  <ModelIcon className="navigation-icon" />
                  <span className="navigation-label">Контент</span>
                  <ChevronRightIcon className="navigation-label nav-arrow" />
                </button>}
                <ul id={content ? 'content-navigation' : undefined} className="navigation-list" hidden={!expanded}>
                  {group.id === 'system' && <>
                    <li><button type="button" disabled className="navigation-item" aria-label="Медиа" title="Медиа">
                      <MediaIcon className="navigation-icon" /><span className="navigation-label">Медиа</span>
                    </button></li>
                    <li><button type="button" disabled className="navigation-item" aria-label="Диагностика" title="Диагностика">
                      <PulseIcon className="navigation-icon" /><span className="navigation-label">Диагностика</span>
                    </button></li>
                  </>}
                  {items.map(item => {
                    const ItemIcon = item.icon ?? PluginsIcon
                    return (
                      <li key={item.id}>
                        <NavLink
                          aria-label={item.label}
                          className={({ isActive }) => `navigation-item${isActive ? ' is-active' : ''}`}
                          end={item.path === '/'}
                          title={collapsed && !isMobile ? item.label : undefined}
                          to={item.path}
                        >
                          {!content && <ItemIcon className="navigation-icon" />}
                          <span className="navigation-label">{item.label}</span>
                        </NavLink>
                      </li>
                    )
                  })}
                </ul>
              </div>
            )
          })}
        </nav>

        <div className="sidebar-footer">
          <button
            aria-controls="primary-navigation"
            aria-expanded={!collapsed}
            aria-label={collapsed ? 'Развернуть меню' : 'Свернуть меню'}
            className="sidebar-collapse"
            onClick={toggleCollapsed}
            title={collapsed ? 'Развернуть меню' : undefined}
            type="button"
          >
            <PanelIcon />
            <span>Свернуть меню</span>
          </button>
        </div>
      </aside>

      <div className="app-main" inert={isMobile && mobileOpen}>
        <header className="app-header">
          <button
            aria-controls="app-sidebar"
            aria-expanded={mobileOpen}
            aria-label="Открыть меню"
            className="icon-button mobile-menu-toggle"
            onClick={openMobileMenu}
            ref={mobileToggleRef}
            type="button"
          >
            <MenuIcon />
          </button>
          <div className="header-content">
            <div aria-label="Навигационная цепочка" className="header-breadcrumb">
              <span>OrdyCMS</span>
              <ChevronRightIcon />
              {registry.navigation.some(item => item.group === 'content' && item.path === location.pathname)
                && <><span>Контент</span><ChevronRightIcon /></>}
              <span>{title}</span>
            </div>
          </div>
          {loading && <div aria-hidden="true" className="route-progress" />}
        </header>
        <main className="page-outlet" id="main-content" tabIndex={-1}>
          {initialLoading ? (
            <div aria-label="Загрузка страницы" className="page-loading" role="status">
              <div className="loading-line" />
              <div className="loading-line" />
              <div className="loading-panel" />
              <span className="sr-only">Загрузка страницы…</span>
            </div>
          ) : <Outlet />}
          {!initialLoading && loading && <span className="sr-only" role="status">Загрузка страницы…</span>}
        </main>
      </div>
    </div>
  )
}
