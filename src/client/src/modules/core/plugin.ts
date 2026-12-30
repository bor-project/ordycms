import { definePlugin } from '../../plugins/registry.ts'
import { PluginsIcon } from '../../ui/icons.tsx'

export const corePlugin = definePlugin({
  id: 'ordycms.core',
  name: 'OrdyCMS',
  version: '0.0.0.26',
  apiVersion: 1,
  routes: [
    {
      id: 'overview',
      path: '/',
      title: 'Обзор',
      load: () => import('./pages/OverviewPage.tsx'),
    },
    {
      id: 'plugins',
      path: '/plugins',
      title: 'Расширения',
      load: () => import('./pages/PluginsPage.tsx'),
      navigation: { label: 'Настройки', icon: PluginsIcon, group: 'system', order: 100 },
    },
  ],
})
