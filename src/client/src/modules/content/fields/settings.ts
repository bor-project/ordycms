import { compareExactNumbers, isInt64, isSupportedDecimal } from '../numeric.ts'
import type { FieldDefinition, FieldKind } from './contracts.ts'

export function defaultSettings(kind: FieldKind): Partial<FieldDefinition> {
  const settings: Partial<Record<FieldKind, Partial<FieldDefinition>>> = {
    text: { format: 'short', autocomplete: 'off' },
    number: { format: 'int', step: '1' },
    flag: { flagStyle: 'switch' },
    date: { format: 'date', timezone: 'site', interval: '15' },
    options: { pairs: [['', '']], appearance: 'select' },
    email: { autocomplete: 'email' },
    rich: { headings: 'h2-h4', bold: true, italic: true, links: true, lists: true },
    media: { mediaTypes: ['image', 'video', 'audio', 'document'], displayPreview: true },
    point: { coordFormat: 'decimal', precision: '6' },
    code: { language: 'javascript', lineNumbers: true },
    slug: { allowManual: true, transliterate: true },
    relationship: { targets: [], maxDepth: '1', filter: 'all', versionMode: 'active' },
    join: { targets: [], maxDepth: '1', filter: 'all', sort: 'name' },
    computed: { operation: 'length' },
  }
  const access = kind === 'join' || kind === 'computed' ? {} : { createRole: 'editor', editRole: 'editor' }
  return { readRole: 'all', ...access, ...settings[kind] }
}

export function acceptsSource(field: FieldDefinition, source: FieldDefinition) {
  if (field.kind === 'join') return source.kind === 'relationship' || source.kind === 'media'
  if (field.kind === 'slug') return source.kind === 'text'
  if (field.operation === 'count') return source.kind === 'list' || !!source.many
  if (field.operation === 'sum') return source.kind === 'number'
  return ['text', 'email', 'rich', 'code', 'slug'].includes(source.kind)
}

function validDate(value: string, format?: string): boolean {
  if (format === 'time') return /^(?:[01]\d|2[0-3]):[0-5]\d(?::[0-5]\d(?:\.\d{1,7})?)?$/.test(value)
  if (format === 'datetime-local') {
    const parts = value.split('T')
    return parts.length === 2 && validDate(parts[0], 'date') && validDate(parts[1], 'time')
  }
  if (format === 'month') return validDate(value + '-01', 'date')
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value) || value.startsWith('0000')) return false
  const date = new Date(value)
  return Number.isFinite(date.getTime()) && date.toISOString().startsWith(value)
}

function numericIssue(field: FieldDefinition, value: string) {
  if (field.format !== 'decimal') return isInt64(value) ? '' : 'Введите целое число от −9223372036854775808 до 9223372036854775807.'
  return isSupportedDecimal(value) ? '' : 'Введите десятичное число.'
}

function above(field: FieldDefinition, a: string, b: string) {
  if (field.kind === 'date') {
    const normalize = (value: string) => value.replace(/(:\d\d):00(?:\.0+)?$/, '$1').replace(/(\.\d*?)0+$/, '$1').replace(/\.$/, '')
    return normalize(a) > normalize(b)
  }
  if (field.kind !== 'number') return Number(a) > Number(b)
  return compareExactNumbers(a, b) === 1
}

function jsonIssue(value: string, schema = false) {
  try {
    const json: unknown = JSON.parse(value)
    if (schema && typeof json !== 'boolean' && (typeof json !== 'object' || !json || Array.isArray(json))) {
      return 'Укажите объект, true или false в JSON Schema.'
    }
    return ''
  } catch {
    return schema ? 'Проверьте синтаксис JSON Schema.' : 'Проверьте синтаксис JSON.'
  }
}

export function validateValue(field: FieldDefinition, value: string, required = true): string {
  const { kind, min, max } = field
  if (!value || (required && !value.trim())) return required && field.required ? 'Заполните поле.' : ''
  if (kind === 'email') {
    const [user, domain, extra] = value.split('@')
    if (!user || !domain?.includes('.') || extra !== undefined || domain.startsWith('.') || domain.endsWith('.') || /\s/.test(value)) {
      return 'Введите адрес с доменом, например mail@example.org.'
    }
  }
  if (kind === 'text' || kind === 'email') {
    const length = [...value].length
    if (min && length < Number(min)) return 'Минимальная длина ' + min + '.'
    if (max && length > Number(max)) return 'Максимальная длина ' + max + '.'
  }
  if (kind === 'number' || kind === 'date') {
    if (kind === 'date' && !validDate(value, field.format)) return 'Исправьте дату или время.'
    if (kind === 'number') {
      const problem = numericIssue(field, value)
      if (problem) return problem
    }
    if (min && above(field, min, value)) return 'Минимальное значение ' + min + '.'
    if (max && above(field, value, max)) return 'Максимальное значение ' + max + '.'
  }
  if (kind === 'flag' && value !== 'true' && value !== 'false') return 'Выберите «Да» или «Нет».'
  if (kind === 'options' && !field.pairs?.some(pair => pair[1] === value)) return 'Выберите значение из списка.'
  if (kind === 'point') {
    const values = value.split(',').map(part => part.trim())
    if (values.length !== 2 || values.some((part, i) => !/^[+-]?(?:\d+(?:\.\d*)?|\.\d+)$/.test(part)
      || Math.abs(Number(part)) > (i === 0 ? 180 : 90))) {
      return 'Введите долготу от −180 до 180 и широту от −90 до 90 через запятую.'
    }
  }
  if (kind === 'json') return jsonIssue(value)
  return ''
}

function whole(value?: string, max = 2147483647) {
  return value !== undefined && /^\d+$/.test(value) && Number(value) <= max
}

function rangeIssue(field: FieldDefinition) {
  const { kind, min, max } = field
  for (const limit of [min, max]) {
    if (!limit) continue
    if (kind === 'number') {
      const problem = numericIssue(field, limit)
      if (problem) return problem
    } else if (kind === 'date') {
      if (!validDate(limit, field.format)) return 'Исправьте дату или время.'
    } else if (!whole(limit, 1048576)) {
      return 'Укажите длину от 0 до 1 048 576 символов.'
    }
  }
  if (min && max && above(field, min, max)) return 'Увеличьте максимум или уменьшите минимум.'
  return ''
}

export function settingsIssue(field: FieldDefinition): string {
  const { kind, manyMin, manyMax, step = '1', pairs, validator } = field
  if (validator && (validator !== validator.trim() || validator.length > 160)) {
    return 'Введите код валидатора до 160 символов без пробелов по краям.'
  }
  if (kind === 'list') return ''
  if (field.many && ((manyMin && !whole(manyMin)) || (manyMax
    && (!whole(manyMax) || Number(manyMax) < 1 || Number(manyMin ?? 0) > Number(manyMax))))) {
    return 'Проверьте минимальное и максимальное количество значений.'
  }
  if (kind === 'number' && (!step || numericIssue(field, step) || compareExactNumbers(step, '0') !== 1)) {
    return 'Укажите положительный шаг в выбранном формате числа.'
  }
  if (kind === 'media' && field.maxSizeMb && (!whole(field.maxSizeMb, 20) || Number(field.maxSizeMb) < 1)) {
    return 'Укажите размер от 1 до 20 МиБ.'
  }
  if (kind === 'point' && !whole(field.precision ?? '6', 8)) return 'Укажите от 0 до 8 знаков после запятой.'
  if (kind === 'join' && !field.reverseField) return 'Выберите поле связи.'
  if ((kind === 'slug' || kind === 'computed') && !field.source) return 'Выберите исходное поле.'
  if (kind === 'join' || kind === 'relationship') {
    if (!field.targets?.length) return 'Выберите хотя бы один допустимый тип.'
    if (field.targets.length > 128) return 'Выберите до 128 допустимых типов.'
    if (!whole(field.maxDepth ?? '1', 12)) return 'Укажите глубину раскрытия от 0 до 12.'
  }
  if (kind === 'options') {
    if (!pairs?.length) return 'Добавьте хотя бы один вариант.'
    if (pairs.length > 128) return 'Оставьте до 128 вариантов.'
    if (pairs.some(([title]) => title.length > 160)) return 'Сократите подписи до 160 символов.'
    if (pairs.some(pair => pair.some(part => !part.trim() || part !== part.trim()))) {
      return 'Заполните подпись и значение каждого варианта без пробелов по краям.'
    }
    if (new Set(pairs.map(pair => pair[1])).size !== pairs.length) return 'Укажите разные значения API для вариантов.'
  }
  if (kind === 'json' && field.jsonSchema) {
    const problem = jsonIssue(field.jsonSchema, true)
    if (problem) return problem
  }
  const problem = rangeIssue(field)
  if (problem) return problem
  if (field.pattern && field.pattern.length > 4096) return 'Сократите регулярное выражение до 4096 символов.'
  const initial = validateValue(field, field.initial ?? '', false)
  return initial ? 'Проверьте значение по умолчанию. ' + initial : ''
}
