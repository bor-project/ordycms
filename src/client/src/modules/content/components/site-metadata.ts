export function sitePropertyIssue(code: string, value: string) {
  if (code === 'site_name') {
    if (!value.trim()) return 'Укажите название сайта.'
    if (value !== value.trim()) return 'Уберите пробелы в начале и конце названия.'
    if (value.length > 160) return 'Сократите название до 160 символов.'
  }
  if (code === 'domain') {
    if (!value) return 'Укажите домен сайта.'
    if (value.length > 253) return 'Сократите домен до 253 символов.'
    const parts = value.split('.')
    if (parts.length < 2 || parts.some(part => !part) || /[/:]/.test(value)) {
      return 'Укажите домен без протокола, порта и пути. Например, example.org.'
    }
    if (parts.some(part => part.length > 63)) return 'Сократите каждую часть домена до 63 символов.'
    if (parts.some(part => part.startsWith('-') || part.endsWith('-'))) return 'Уберите дефисы в начале и конце каждой части домена.'
    if (parts.some(part => /[^a-z0-9-]/.test(part))) return 'В домене допустимы строчные латинские буквы, цифры, дефисы и точки.'
  }
  return ''
}
