import { contentPlugin } from '../modules/content/plugin.ts'
import { corePlugin } from '../modules/core/plugin.ts'
import { createPluginRegistry } from './registry.ts'
import type { CmsPlugin } from './types.ts'

export const enabledPlugins: readonly CmsPlugin[] = Object.freeze([
  corePlugin,
  contentPlugin,
])

export const pluginRegistry = createPluginRegistry(enabledPlugins)
