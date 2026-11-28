import { CMS_PLUGIN_API_VERSION } from './types.ts'
import type {
  CmsPlugin,
  CmsPluginNavigation,
  PluginNavigationItem,
  PluginRegistry,
  RegisteredPlugin,
  RegisteredPluginRoute,
} from './types.ts'

const identifierPattern = /^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)*$/

export function definePlugin<const T extends CmsPlugin>(plugin: T): T {
  return plugin
}

function requireText(value: string, field: string): string {
  if (typeof value !== 'string' || value.trim().length === 0) {
    throw new Error(`${field} must be a nonempty string.`)
  }

  return value.trim()
}

function normalizePath(path: string, routeId: string): string {
  if (typeof path !== 'string' || !path.startsWith('/') || /[\\\s]/.test(path)
    || [...path].some(character => character.charCodeAt(0) < 32 || character.charCodeAt(0) === 127)) {
    throw new Error(`Route ${routeId} requires an absolute application path.`)
  }

  if (path.includes('//')) {
    throw new Error(`Route ${routeId} contains an empty path segment.`)
  }
  const normalized = path === '/' ? path : path.replace(/\/$/, '')

  const segments = normalized.slice(1).split('/').filter(Boolean)
  const parameters = new Set<string>()
  for (const [index, segment] of segments.entries()) {
    if (segment === '*') {
      if (index !== segments.length - 1) {
        throw new Error(`Route ${routeId} requires a final wildcard segment.`)
      }
      continue
    }

    if (segment.startsWith(':')) {
      if (!/^:[A-Za-z_][A-Za-z0-9_]*\??$/.test(segment)) {
        throw new Error(`Route ${routeId} contains an invalid parameter.`)
      }
      const name = segment.replace(/^:|\?$/g, '')
      if (parameters.has(name)) {
        throw new Error(`Route ${routeId} repeats parameter ${name}.`)
      }
      parameters.add(name)
      continue
    }

    if (segment === '.' || segment === '..' || /[?#*:]/.test(segment)) {
      throw new Error(`Route ${routeId} contains an invalid path segment.`)
    }
  }

  return normalized
}

function normalizeNavigation(
  navigation: CmsPluginNavigation,
  route: RegisteredPluginRoute,
): PluginNavigationItem {
  if (navigation === null || typeof navigation !== 'object' || Array.isArray(navigation)) {
    throw new Error(`Route ${route.id} has invalid navigation.`)
  }
  if (/[:*?]/.test(route.path)) {
    throw new Error(`Navigation route ${route.id} requires a static path.`)
  }

  const group = navigation.group ?? 'workspace'
  const order = navigation.order ?? 100
  if (group !== 'workspace' && group !== 'system') {
    throw new Error(`Route ${route.id} has an unsupported navigation group.`)
  }
  if (!Number.isFinite(order)) {
    throw new Error(`Route ${route.id} requires a finite navigation order.`)
  }

  return Object.freeze({
    id: route.id,
    routeId: route.id,
    pluginId: route.pluginId,
    label: requireText(navigation.label ?? route.title, `Navigation label for ${route.id}`),
    path: route.path,
    icon: navigation.icon,
    group,
    order,
  })
}

export function createPluginRegistry(definitions: readonly CmsPlugin[]): PluginRegistry {
  const pluginIds = new Set<string>()
  const paths = new Set<string>()
  const plugins: RegisteredPlugin[] = []
  const routes: RegisteredPluginRoute[] = []
  const navigation: PluginNavigationItem[] = []

  for (const definition of definitions) {
    if (!identifierPattern.test(definition.id)) {
      throw new Error(`Invalid plugin identifier: ${definition.id}.`)
    }
    if (pluginIds.has(definition.id)) {
      throw new Error(`Duplicate plugin identifier: ${definition.id}.`)
    }
    if (definition.apiVersion !== CMS_PLUGIN_API_VERSION) {
      throw new Error(`Plugin ${definition.id} requires an unsupported API version.`)
    }
    if (!Array.isArray(definition.routes)) {
      throw new Error(`Plugin ${definition.id} requires a routes array.`)
    }

    pluginIds.add(definition.id)
    const localIds = new Set<string>()
    const pluginRoutes: RegisteredPluginRoute[] = []

    for (const route of definition.routes) {
      if (!identifierPattern.test(route.id) || localIds.has(route.id)) {
        throw new Error(`Invalid or duplicate route identifier ${route.id} in plugin ${definition.id}.`)
      }
      if (typeof route.load !== 'function') {
        throw new Error(`Route ${definition.id}:${route.id} requires a page loader.`)
      }

      localIds.add(route.id)
      const id = `${definition.id}:${route.id}`
      const path = normalizePath(route.path, id)
      const pathShape = path.toLowerCase().replace(/:[a-z_][a-z0-9_]*/g, ':parameter')
      if (paths.has(pathShape)) {
        throw new Error(`Duplicate route path: ${path}.`)
      }
      paths.add(pathShape)

      const registered = Object.freeze({
        ...route,
        id,
        localId: route.id,
        pluginId: definition.id,
        path,
        title: requireText(route.title, `Title for ${id}`),
        navigation: route.navigation === undefined ? undefined : Object.freeze({ ...route.navigation }),
      })
      if (route.navigation !== undefined) {
        navigation.push(normalizeNavigation(route.navigation, registered))
      }
      pluginRoutes.push(registered)
      routes.push(registered)
    }

    plugins.push(Object.freeze({
      id: definition.id,
      name: requireText(definition.name, `Name for plugin ${definition.id}`),
      version: requireText(definition.version, `Version for plugin ${definition.id}`),
      apiVersion: CMS_PLUGIN_API_VERSION,
      routes: Object.freeze(pluginRoutes),
    }))
  }

  navigation.sort((left, right) => left.order - right.order || (left.id < right.id ? -1 : left.id > right.id ? 1 : 0))
  return Object.freeze({
    plugins: Object.freeze(plugins),
    routes: Object.freeze(routes),
    navigation: Object.freeze(navigation),
  })
}
