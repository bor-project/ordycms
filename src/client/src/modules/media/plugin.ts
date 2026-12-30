import { definePlugin } from '../../plugins/registry.ts'
import { MediaIcon } from '../../ui/icons.tsx'

export const mediaPlugin = definePlugin({
  id: 'ordycms.media',
  name: 'Медиа',
  version: '0.0.0.35',
  apiVersion: 1,
  routes: [
    { id: 'library', path: '/media', title: 'Медиа', load: () => import('./MediaPage.tsx'),
      navigation: { icon: MediaIcon, group: 'system', order: 50 } },
  ],
})
