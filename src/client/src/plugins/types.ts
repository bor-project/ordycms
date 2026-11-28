import type { ComponentType } from 'react'

export const CMS_PLUGIN_API_VERSION = 1

export type PluginNavigationGroup = 'workspace' | 'system'
export type PluginIcon = ComponentType<{ className?: string }>

export interface CmsPluginNavigation {
  readonly label?: string
  readonly icon?: PluginIcon
  readonly group?: PluginNavigationGroup
  readonly order?: number
}

export interface CmsPluginPage {
  readonly default: ComponentType
}

export interface CmsPluginRoute {
  readonly id: string
  readonly path: string
  readonly title: string
  readonly load: () => Promise<CmsPluginPage>
  readonly navigation?: CmsPluginNavigation
}

export interface CmsPlugin {
  readonly id: string
  readonly name: string
  readonly version: string
  readonly apiVersion: typeof CMS_PLUGIN_API_VERSION
  readonly routes: readonly CmsPluginRoute[]
}

export interface RegisteredPluginRoute extends CmsPluginRoute {
  readonly localId: string
  readonly pluginId: string
}

export interface RegisteredPlugin extends Omit<CmsPlugin, 'routes'> {
  readonly routes: readonly RegisteredPluginRoute[]
}

export interface PluginNavigationItem {
  readonly id: string
  readonly pluginId: string
  readonly routeId: string
  readonly label: string
  readonly path: string
  readonly icon?: PluginIcon
  readonly group: PluginNavigationGroup
  readonly order: number
}

export interface PluginRegistry {
  readonly plugins: readonly RegisteredPlugin[]
  readonly routes: readonly RegisteredPluginRoute[]
  readonly navigation: readonly PluginNavigationItem[]
}
