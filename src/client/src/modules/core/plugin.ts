import { definePlugin } from '../../plugins/registry.ts'
import { HomeIcon, PluginsIcon } from '../../ui/icons.tsx'

export const corePlugin = definePlugin({
  id: 'ordycms.core',
  name: 'OrdyCMS',
  version: '0.0.0.12',
  apiVersion: 1,
  routes: [
    {
      id: 'overview',
      path: '/',
      title: 'Обзор',
      load: () => import('./pages/OverviewPage.tsx'),
      navigation: { icon: HomeIcon, order: 0 },
    },
    {
      id: 'plugins',
      path: '/plugins',
      title: 'Расширения',
      load: () => import('./pages/PluginsPage.tsx'),
      navigation: { icon: PluginsIcon, group: 'system', order: 100 },
    },
  ],
})
