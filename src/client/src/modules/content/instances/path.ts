export function pagePathIssue(path: string): string | null {
  if (path === '/') return null
  if (!path.startsWith('/')) return 'Начните адрес страницы с /.'
  if (path.length > 512) return 'Сократите адрес до 512 символов.'
  const segments = path.slice(1).split('/')
  if (segments.length > 12) return 'Сократите адрес до 12 уровней.'
  if (segments.some(part => part.length > 80)) return 'Сократите каждую часть адреса до 80 символов.'
  if (segments.some(part => !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(part))) {
    return 'Используйте строчные латинские буквы и цифры. Разделяйте слова одним дефисом, а части адреса через /.'
  }
  return null
}
