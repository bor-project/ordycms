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
    search: 'Найти тип сайта', empty: 'Типы сайтов ещё не созданы',
  },
  page: {
    title: 'Страницы', create: 'Создать тип страницы', heading: 'Новый тип страницы', settings: 'Настройки типа страницы',
    search: 'Найти тип страницы', empty: 'Типы страниц ещё не созданы',
  },
  widget: {
    title: 'Виджеты', create: 'Создать тип виджета', heading: 'Новый тип виджета', settings: 'Настройки типа виджета',
    search: 'Найти тип виджета', empty: 'Типы виджетов ещё не созданы',
  },
}

export function typeAddress(kind: EntryKind, values: Record<string, string>) {
  const params = new URLSearchParams(Object.entries(values).filter(([, value]) => value))
  const path = kind === 'site' ? '/site-types' : '/' + kind + 's'
  return path + (params.size ? '?' + params : '')
}
