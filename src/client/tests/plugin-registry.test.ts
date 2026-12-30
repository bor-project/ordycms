import assert from 'node:assert/strict'
import { test } from 'node:test'
import { createElement } from 'react'
import { renderToString } from 'react-dom/server'
import { createMemoryRouter, matchRoutes, MemoryRouter, Outlet, RouterProvider } from 'react-router'
import type { RouteObject } from 'react-router'
import OverviewPage from '../src/modules/core/pages/OverviewPage.tsx'
import PluginsPage from '../src/modules/core/pages/PluginsPage.tsx'
import { PluginRegistryProvider } from '../src/plugins/provider.tsx'
import { createPluginRegistry } from '../src/plugins/registry.ts'
import { createPluginRoutes, withPageBoundary } from '../src/plugins/routes.ts'
import type { CmsPlugin, CmsPluginPage } from '../src/plugins/types.ts'

const Page = () => null

function plugin(id = 'test.plugin', path = '/test'): CmsPlugin {
  return {
    id,
    name: 'Test plugin',
    version: '1.0.0',
    apiVersion: 1,
    routes: [{ id: 'page', path, title: 'Test page', load: async () => ({ default: Page }), navigation: {} }],
  }
}

test('registration scopes routes, normalizes links and freezes published metadata', () => {
  const definition = plugin('test.plugin', '/test/')
  const registry = createPluginRegistry([definition])
  assert.equal(registry.routes[0].id, 'test.plugin:page')
  assert.equal(registry.navigation[0].path, '/test')
  assert.equal(registry.navigation[0].label, 'Test page')
  assert.equal(registry.navigation[0].group, 'workspace')
  assert.equal(Object.isFrozen(registry.plugins[0].routes[0]), true)
  assert.equal(Object.isFrozen(registry.navigation), true)
  assert.equal(definition.routes[0].path, '/test/')
})

test('route construction does not load pages; resolving the route loads its component', async () => {
  let calls = 0
  const definition = plugin()
  const registry = createPluginRegistry([{ ...definition, routes: [{ ...definition.routes[0], load: async () => { calls++; return { default: Page } } }] }])
  const routes = createPluginRoutes(registry)
  assert.equal(calls, 0)
  const lazy = routes[0].lazy
  assert.equal(typeof lazy, 'function')
  if (typeof lazy !== 'function') { throw new Error('Missing lazy route') }
  const resolved = await lazy()
  assert.equal(calls, 1)
  assert.equal(resolved.Component, Page)
})

test('plugin and local route identities cannot collide', () => {
  assert.throws(() => createPluginRegistry([plugin(), plugin()]), /Duplicate plugin/)
  const definition = plugin()
  assert.throws(() => createPluginRegistry([{ ...definition, routes: [definition.routes[0], { ...definition.routes[0], path: '/other' }] }]), /duplicate route identifier/)
})

test('case, trailing slashes and equivalent parameter names cannot hide route collisions', () => {
  assert.throws(() => createPluginRegistry([plugin('test.first', '/Test/'), plugin('test.second', '/test')]), /Duplicate route path/)
  const first = plugin('test.first')
  const second = plugin('test.second')
  assert.throws(() => createPluginRegistry([
    { ...first, routes: [{ ...first.routes[0], path: '/records/:id', navigation: undefined }] },
    { ...second, routes: [{ ...second.routes[0], path: '/records/:record', navigation: undefined }] },
  ]), /Duplicate route path/)
})

test('unsupported API versions fail before any page loader runs', () => {
  const definition = { ...plugin(), apiVersion: 2 } as unknown as CmsPlugin
  assert.throws(() => createPluginRegistry([definition]), /unsupported API version/)
})

test('navigation accepts only internal static routes', () => {
  for (const path of ['https://example.com', '//example.com', '/records/:id', '/records/*', '/records?sort=name', '/a/../b']) {
    assert.throws(() => createPluginRegistry([plugin('test.plugin', path)]))
  }
})

test('unlinked parameter routes remain available to plugins', () => {
  const definition = plugin()
  const registry = createPluginRegistry([{ ...definition, routes: [{ ...definition.routes[0], path: '/records/:id?', navigation: undefined }] }])
  assert.equal(registry.navigation.length, 0)
  assert.equal(registry.routes[0].path, '/records/:id?')
})

test('disabled plugins contribute neither routes nor navigation', () => {
  const registry = createPluginRegistry([plugin('test.enabled', '/enabled')])
  assert.equal(registry.plugins.length, 1)
  assert.deepEqual(registry.navigation.map(item => item.path), ['/enabled'])
  assert.equal(registry.routes.some(route => route.pluginId === 'test.disabled'), false)
})

test('navigation ordering is stable across registration order', () => {
  const first = plugin('test.alpha', '/alpha')
  const second = plugin('test.beta', '/beta')
  assert.deepEqual(createPluginRegistry([second, first]).navigation.map(item => item.pluginId), ['test.alpha', 'test.beta'])
})

test('property editors and block views are immutable and load on demand', async () => {
  let calls = 0
  const load = async () => { calls++; return { default: Page } }
  const definition: CmsPlugin = {
    ...plugin(),
    routes: [],
    propertyEditors: [{ key: 'blog.title', label: 'Title', kinds: ['text'], load }],
    blockViews: [{ key: 'blog.card', label: 'Card', load }],
  }
  const registry = createPluginRegistry([definition])
  assert.equal(calls, 0)
  assert.deepEqual(registry.propertyEditors[0].kinds, ['text'])
  assert.equal(Object.isFrozen(registry.propertyEditors[0].kinds), true)
  assert.equal(Object.isFrozen(registry.blockViews[0]), true)
  assert.equal((await registry.blockViews[0].load()).default, Page)
  assert.equal((await registry.propertyEditors[0].load()).default, Page)
  assert.equal(calls, 2)
  assert.throws(() => createPluginRegistry([definition, { ...definition, id: 'other' }]), /duplicate property editor/)
  assert.throws(() => createPluginRegistry([definition, { ...definition, id: 'other', propertyEditors: [] }]), /duplicate block view/)
})

test('a missing default export becomes a route error instead of an empty page', async () => {
  const definition = plugin()
  const registry = createPluginRegistry([{ ...definition, routes: [{ ...definition.routes[0], load: async () => ({}) as CmsPluginPage }] }])
  const lazy = createPluginRoutes(registry)[0].lazy
  if (typeof lazy !== 'function') { throw new Error('Missing lazy route') }
  await assert.rejects(lazy, /default component export/)
})

test('repeated separators cannot hide a conflicting route', () => {
  for (const path of ['/content//', '/content///', '/content//records']) {
    assert.throws(() => createPluginRegistry([
      plugin('test.content', '/content'),
      plugin('test.shadow', path),
    ]), /empty path segment/)
  }
})

test('a rejected page chunk renders its boundary inside the application shell', async () => {
  const definition = plugin('test.broken', '/broken')
  const registry = createPluginRegistry([{
    ...definition,
    routes: [{ ...definition.routes[0], load: async () => { throw new Error('Page chunk rejected') } }],
  }])
  const ErrorPanel = () => createElement('section', { role: 'alert' }, 'PAGE_LOAD_ERROR')
  const Shell = () => createElement('main', null, createElement(Outlet))
  const router = createMemoryRouter([{
    id: '@test',
    path: '/',
    Component: Shell,
    HydrateFallback: () => createElement('main', null, 'LOADING'),
    children: createPluginRoutes(registry).map(route => withPageBoundary(route, ErrorPanel)),
  }], { initialEntries: ['/broken'] })

  try {
    if (!router.state.initialized) {
      await new Promise<void>((resolve, reject) => {
        const timer = setTimeout(() => reject(new Error('Router initialization timeout')), 3000)
        const unsubscribe = router.subscribe(state => {
          if (state.initialized) {
            clearTimeout(timer)
            unsubscribe()
            resolve()
          }
        })
      })
    }
    const html = renderToString(createElement(RouterProvider, { router }))
    assert.match(html, /<main>/)
    assert.match(html, /role="alert"/)
    assert.match(html, /PAGE_LOAD_ERROR/)
    assert.deepEqual(Object.keys(router.state.errors ?? {}), ['test.broken:page'])
  } finally {
    router.dispose()
  }
})

test('page boundaries preserve root and wildcard route matching', () => {
  const definition = plugin()
  const registry = createPluginRegistry([{
    ...definition,
    routes: [
      { ...definition.routes[0], id: 'home', path: '/' },
      { ...definition.routes[0], id: 'files', path: '/files/*', navigation: undefined },
    ],
  }])
  const routes: RouteObject[] = [{ path: '/', children: createPluginRoutes(registry).map(route => withPageBoundary(route, Page)) }]
  assert.equal(matchRoutes(routes, '/')?.at(-1)?.route.id, 'test.plugin:home:page')
  const file = matchRoutes(routes, '/files/folder/file.txt')?.at(-1)
  assert.equal(file?.route.id, 'test.plugin:files:page')
  assert.equal(file?.params['*'], 'folder/file.txt')
  assert.equal(matchRoutes(routes, '/unknown'), null)
})

test('overview and extension links mirror navigation and skip internal routes', () => {
  const definition = plugin()
  const registry = createPluginRegistry([{
    ...definition,
    routes: [
      { ...definition.routes[0], id: 'types', title: 'Виджеты', path: '/widgets' },
      { ...definition.routes[0], id: 'internal', path: '/schemas', navigation: undefined },
      { ...definition.routes[0], id: 'settings', path: '/plugins', navigation: { label: 'Настройки' } },
    ],
  }])
  function render(page: typeof PluginsPage, path: string) {
    return renderToString(createElement(PluginRegistryProvider, { registry },
      createElement(MemoryRouter, { initialEntries: [path] }, createElement(page))))
  }
  const overview = render(OverviewPage, '/')
  const plugins = render(PluginsPage, '/plugins')
  for (const html of [overview, plugins]) {
    assert.match(html, /href="\/widgets"/)
    assert.doesNotMatch(html, /href="\/schemas"/)
  }
  assert.match(overview, /href="\/plugins"/)
  assert.doesNotMatch(plugins, /href="\/plugins"/)
})
