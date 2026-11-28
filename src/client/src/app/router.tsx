import { createBrowserRouter } from 'react-router'
import { AppShell } from './layout/AppShell.tsx'
import { pluginRegistry } from '../plugins/enabled-plugins.ts'
import { createPluginRoutes, withPageBoundary } from '../plugins/routes.ts'
import { InitialLoadingShell, PageRouteError } from '../plugins/route-feedback.tsx'

export const router = createBrowserRouter([
  {
    id: '@app',
    path: '/',
    Component: AppShell,
    HydrateFallback: InitialLoadingShell,
    ErrorBoundary: PageRouteError,
    children: [
      ...createPluginRoutes(pluginRegistry),
      {
        id: '@app/not-found',
        path: '*',
        handle: { title: 'Страница не найдена' },
        lazy: async () => ({ Component: (await import('../modules/core/pages/NotFoundPage.tsx')).default }),
      },
    ].map(route => withPageBoundary(route, PageRouteError)),
  },
])
