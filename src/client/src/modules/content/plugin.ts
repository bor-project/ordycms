import { definePlugin } from '../../plugins/registry.ts'
import { ContentIcon, ModelIcon } from '../../ui/icons.tsx'

export const contentPlugin = definePlugin({
  id: 'ordycms.content',
  name: 'Контент',
  version: '0.0.0.11',
  apiVersion: 1,
  routes: [
    { id: 'schemas', path: '/schemas', title: 'Схемы', load: () => import('./pages/SchemasPage.tsx'), navigation: { icon: ModelIcon, order: 20 } },
    {
      id: 'workspace',
      path: '/content',
      title: 'Контент',
      load: () => import('./pages/ContentPage.tsx'),
      navigation: { icon: ContentIcon, order: 10 },
    },
  ],
})
