import type { ComponentType } from 'react'
import type { RouteObject } from 'react-router'
import type { PluginRegistry } from './types.ts'

export function createPluginRoutes(registry: PluginRegistry): RouteObject[] {
  return registry.routes.map(route => {
    const definition = {
      id: route.id,
      handle: { title: route.title, pluginId: route.pluginId },
      lazy: async () => {
        const page = await route.load()
        if (page?.default === undefined || page.default === null) {
          throw new Error(`Page ${route.id} requires a default component export.`)
        }
        return { Component: page.default }
      },
    }
    return route.path === '/'
      ? { ...definition, index: true }
      : { ...definition, path: route.path.slice(1) }
  })
}

export function withPageBoundary(route: RouteObject, ErrorBoundary: ComponentType): RouteObject {
  if (route.id === undefined || route.lazy === undefined || route.children !== undefined) {
    throw new Error('A page boundary requires an identified lazy leaf route.')
  }

  const { lazy, index, path, ...definition } = route
  const page = { id: `${route.id}:page`, handle: route.handle, lazy }
  return {
    ...definition,
    path: index ? '' : path,
    ErrorBoundary,
    children: [path?.endsWith('*') ? { ...page, path: '*' } : { ...page, index: true }],
  }
}
