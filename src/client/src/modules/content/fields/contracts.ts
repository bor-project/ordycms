export type FieldKind = string
export const fieldKinds: Readonly<Record<FieldKind, string>> = {
  text: 'Текст', number: 'Число', flag: 'Логическое значение', date: 'Дата и время',
  options: 'Перечисление', email: 'Электронная почта', list: 'Список', relationship: 'Связь',
  join: 'Обратная связь', computed: 'Вычисляемое поле', rich: 'Форматированный текст',
  media: 'Медиа', slug: 'Адрес страницы (Slug)', point: 'Координаты', code: 'Код', json: 'JSON',
}
export interface ListRule { id: string; min: string; max: string }
export interface FieldDefinition {
  name: string
  code: string
  kind: FieldKind
  format?: string
  required?: boolean
  unique?: boolean
  hidden?: boolean
  min?: string
  max?: string
  initial?: string
  pattern?: string
  autocomplete?: string
  step?: string
  timezone?: string
  interval?: string
  flagStyle?: string
  pairs?: [string, string][]
  appearance?: string
  many?: boolean
  manyMin?: string
  manyMax?: string
  sortable?: boolean
  headings?: string
  bold?: boolean
  italic?: boolean
  links?: boolean
  lists?: boolean
  quotes?: boolean
  images?: boolean
  mediaTypes?: string[]
  maxSizeMb?: string
  displayPreview?: boolean
  precision?: string
  coordFormat?: string
  language?: string
  lineNumbers?: boolean
  wrapLines?: boolean
  jsonSchema?: string
  source?: string
  allowManual?: boolean
  transliterate?: boolean
  targets?: string[]
  maxDepth?: string
  filter?: string
  versionMode?: string
  reverseField?: string
  sort?: string
  operation?: string
  placeholder?: string
  readOnly?: boolean
  hideEditor?: boolean
  hideColumn?: boolean
  hideFilter?: boolean
  readRole?: string
  createRole?: string
  editRole?: string
  localized?: boolean
  indexed?: boolean
  disableDuplicate?: boolean
  validator?: string
  level?: number
  rules?: ListRule[]
  repeats?: boolean
  staticItems?: boolean
  nested?: boolean
  depth?: string
}
export interface FieldTarget {
  id: string
  level: number
  name: string
  code: string
  definition?: FieldDefinition
  inactive?: boolean
}
export interface FieldSummary {
  publicId: string
  code: string
  latestVersion: string
  activeVersion: string | null
  activeSequence: string
  latest: FieldDefinition
  active: FieldDefinition | null
}
export interface FieldVersion { version: string; createdAt: string; definition: FieldDefinition }
export interface FieldUsage {
  modelPublicId: string
  modelCode: string
  version: string
  typeCode: string
  label: string
  fieldCode: string
  ownerTypeCode: string
  path: string[]
  fieldVersion: string
}

const letters = 'абвгдеёжзийклмнопрстуфхцчшщъыьэюя'
const translation = 'a b v g d e e zh z i y k l m n o p r s t u f h ts ch sh sch  y  e yu ya'.split(' ')
export function slug(text: string) {
  return text.toLowerCase().replace(/[а-яё]/g, c => translation[letters.indexOf(c)])
    .replace(/[^a-z0-9]+/g, '_').replace(/^_+|_+$/g, '').replace(/^(?=\d)/, 'f_').slice(0, 117)
}
