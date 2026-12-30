export type EntryKind = 'site' | 'page' | 'widget'

export interface NamedDraft {
  code: string
  name: string
}

export interface VersionSummary extends NamedDraft {
  publicId: string
  latestVersion: string
  activeName: string | null
  activeVersion: string | null
  activeSequence: string
}

export const directory = {
  site: {
    title: 'Типы сайтов', create: 'Создать тип сайта', heading: 'Новый тип сайта', settings: 'Настройки типа сайта',
    search: 'Найти тип сайта', empty: 'Типы сайтов ещё не созданы', draft: 'Не опубликован',
    column: 'Страницы', count: 'Страниц', level: 0, children: 'pages',
  },
  page: {
    title: 'Страницы', create: 'Создать страницу', heading: 'Новая страница', settings: 'Настройки страницы',
    search: 'Найти страницу', empty: 'Страницы ещё не созданы', draft: 'Не опубликована',
    column: 'Виджеты', count: 'Виджетов', level: 1, children: 'widgets',
  },
  widget: {
    title: 'Виджеты', create: 'Создать виджет', heading: 'Новый виджет', settings: 'Настройки виджета',
    search: 'Найти виджет', empty: 'Виджеты ещё не созданы', draft: 'Не опубликован',
    column: 'Поля', count: 'Полей', level: 2, children: 'fields',
  },
}

export function typeAddress(kind: EntryKind, values: Record<string, string>) {
  const params = new URLSearchParams(Object.entries(values).filter(([, value]) => value))
  const path = kind === 'site' ? '/site-types' : '/' + kind + 's'
  return path + (params.size ? '?' + params : '')
}
