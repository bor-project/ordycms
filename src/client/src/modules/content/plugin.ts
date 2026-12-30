import { definePlugin } from '../../plugins/registry.ts'
import { ContentIcon, HomeIcon, ModelIcon } from '../../ui/icons.tsx'

export const contentPlugin = definePlugin({
  id: 'ordycms.content',
  name: 'Контент',
  version: '0.0.0.35',
  apiVersion: 1,
  routes: [
    { id: 'widgets', path: '/widgets', title: 'Виджеты', load: () => import('./builder/widget-route.tsx'),
      navigation: { icon: ModelIcon, group: 'content', order: 20 } },
    { id: 'pages', path: '/pages', title: 'Страницы', load: () => import('./builder/page-route.tsx'),
      navigation: { icon: ContentIcon, group: 'content', order: 30 } },
    { id: 'site-types', path: '/site-types', title: 'Типы сайтов', load: () => import('./builder/site-route.tsx'),
      navigation: { icon: HomeIcon, group: 'content', order: 40 } },
    { id: 'schemas', path: '/schemas', title: 'Схемы', load: () => import('./pages/SchemasPage.tsx') },
    {
      id: 'workspace',
      path: '/content',
      title: 'Сайты',
      load: () => import('./pages/ContentPage.tsx'),
      navigation: { icon: HomeIcon, order: 10 },
    },
  ],
})
