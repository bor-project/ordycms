export type EntryKind = 'page' | 'widget'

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
  return '/' + kind + 's' + (params.size ? '?' + params : '')
}
