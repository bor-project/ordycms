import type { ComponentType } from 'react'

export const CMS_PLUGIN_API_VERSION = 1

export type PluginNavigationGroup = 'workspace' | 'content' | 'system'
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

export type CmsScalarKind = 'text' | 'integer' | 'decimal' | 'boolean' | 'timestamp' | 'uuid' | 'binary'

export interface CmsPropertyEditorProps {
  readonly id: string
  readonly label: string
  readonly kind: CmsScalarKind
  readonly required: boolean
  readonly disabled: boolean
  readonly errors: readonly string[]
  readonly value: string | boolean
  readonly onChange: (value: string | boolean) => void
}

export type CmsPreviewValue = string | boolean | readonly CmsPreviewValue[] | { readonly [key: string]: CmsPreviewValue }

export interface CmsBlockViewProps {
  readonly label: string
  readonly content: CmsPreviewValue
  readonly settings?: CmsPreviewValue
  readonly columns: number
  readonly rows: number
  readonly mode: 'editor' | 'preview'
}

interface CmsExtension<T> {
  readonly key: string
  readonly label: string
  readonly load: () => Promise<{ default: ComponentType<T> }>
}

export interface CmsPropertyEditor extends CmsExtension<CmsPropertyEditorProps> {
  readonly kinds: readonly CmsScalarKind[]
}

export type CmsBlockView = CmsExtension<CmsBlockViewProps>

export interface CmsPlugin {
  readonly id: string
  readonly name: string
  readonly version: string
  readonly apiVersion: typeof CMS_PLUGIN_API_VERSION
  readonly routes: readonly CmsPluginRoute[]
  readonly propertyEditors?: readonly CmsPropertyEditor[]
  readonly blockViews?: readonly CmsBlockView[]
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
  readonly propertyEditors: readonly (CmsPropertyEditor & { readonly Component: ComponentType<CmsPropertyEditorProps> })[]
  readonly blockViews: readonly (CmsBlockView & { readonly Component: ComponentType<CmsBlockViewProps> })[]
}
