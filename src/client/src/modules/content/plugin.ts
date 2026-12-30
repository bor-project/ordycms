import { definePlugin } from '../../plugins/registry.ts'
import { ContentIcon, HomeIcon, ModelIcon } from '../../ui/icons.tsx'

export const contentPlugin = definePlugin({
  id: 'ordycms.content',
  name: 'Контент',
  version: '0.0.0.18',
  apiVersion: 1,
  routes: [
    { id: 'fields', path: '/fields', title: 'Поля', load: () => import('./fields/FieldsPage.tsx'),
      navigation: { icon: ContentIcon, group: 'content', order: 10 } },
    { id: 'widgets', path: '/widgets', title: 'Виджеты', load: () => import('./widgets/WidgetsPage.tsx'),
      navigation: { icon: ModelIcon, group: 'content', order: 20 } },
    { id: 'pages', path: '/pages', title: 'Страницы', load: () => import('./page-builder/PagesPage.tsx'),
      navigation: { icon: ContentIcon, group: 'content', order: 30 } },
    { id: 'site-types', path: '/site-types', title: 'Типы сайтов', load: () => import('./site-builder/SiteTypesPage.tsx'),
      navigation: { icon: HomeIcon, group: 'content', order: 40 } },
    { id: 'schemas', path: '/schemas', title: 'Схемы', load: () => import('./pages/SchemasPage.tsx'), navigation: { icon: ModelIcon, group: 'content', order: 50 } },
    {
      id: 'workspace',
      path: '/content',
      title: 'Сайты',
      load: () => import('./pages/ContentPage.tsx'),
      navigation: { icon: HomeIcon, order: 10 },
    },
  ],
})
