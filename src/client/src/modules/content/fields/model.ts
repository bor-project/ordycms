import type { FieldDefinition, FieldSummary, FieldTarget, ListRule } from './contracts.ts'

export const listDefaults = {
  min: '0', max: '', level: 3, rules: [], depth: '5',
  sortable: true, repeats: false, staticItems: true, nested: false,
}

export const limit = (bound?: string) => bound ? Number(bound) : Infinity
const whole = (value: string | undefined, min: number) =>
  !!value && /^\d+$/.test(value) && Number(value) >= min && Number(value) <= 2147483647

export function references(field: FieldDefinition) {
  return [field.source, field.reverseField, ...field.targets ?? [], ...field.rules?.map(row => row.id) ?? []]
    .filter((id): id is string => !!id)
}

export function asTarget(id: string, definition: FieldDefinition, inactive = false): FieldTarget {
  return { id, level: 3, code: definition.code, name: definition.name, definition, inactive }
}

export function activeFields(catalog: FieldSummary[], except: string) {
  return catalog.flatMap(row => row.active && row.publicId !== except
    ? [asTarget(row.publicId + '@' + row.activeVersion, row.active)] : [])
}

export function versionedName(target: FieldTarget) {
  return target.name + ' (v' + target.id.split('@')[1].split(':')[0] + ')'
}

export function matches(text: string, query: string) {
  const clean = (s: string) => s.toLowerCase().replaceAll('ё', 'е').replace(/[-_\s]+/g, ' ').trim()
  return clean(text).includes(clean(query))
}

export function listIssue(field: FieldDefinition, targets: FieldTarget[], owner: string) {
  const { rules = [], min, max } = field
  if (!whole(min, 0)) return 'Укажите целый минимум от нуля.'
  if (max && !whole(max, 1)) return 'Задайте положительный максимум или оставьте его пустым.'
  if (Number(min) > limit(max)) return 'Общий максимум меньше минимума. Увеличьте максимум.'
  if (!rules.length) return 'Добавьте хотя бы один допустимый тип.'
  if (field.nested && (!whole(field.depth, 2) || Number(field.depth) > 12)) return 'Укажите глубину от 2 до 12.'
  const targetsById = new Map(targets.map(item => [item.id, item]))
  function depth(id: string, path: string[]): number {
    const key = id.split('@')[0]
    if (path.includes(key) || path.length > 12) return Infinity
    const child = targetsById.get(id)?.definition
    if (child?.kind !== 'list') return 0
    return 1 + Math.max(0, ...child.rules?.map(rule => depth(rule.id, [...path, key])) ?? [])
  }
  let floor = 0
  let ceiling = 0
  const seen = new Set<string>()
  for (const rule of rules) {
    const target = targetsById.get(rule.id)
    if (!target || target.level !== field.level) return 'Не удалось найти выбранный тип. Выберите его заново.'
    const name = '«' + target.name + '»'
    const key = rule.id.replace(/@\d+/, '')
    if (seen.has(key)) return 'Уберите повторный тип ' + name + '.'
    seen.add(key)
    if (!whole(rule.min, 0) || rule.max && !whole(rule.max, 1)) return 'Проверьте границы количества для ' + name + '.'
    if (Number(rule.min) > limit(rule.max)) return 'У ' + name + ' минимум больше максимума. Увеличьте максимум.'
    const child = depth(rule.id, [owner])
    if (!Number.isFinite(child)) return 'Тип ' + name + ' ссылается на этот список. Уберите его.'
    if (child && !field.nested) return 'Для ' + name + ' разрешите вложенные списки или уберите этот тип.'
    if (child && child >= Number(field.depth)) return 'Увеличьте глубину до ' + (child + 1) + '.'
    floor += Number(rule.min)
    ceiling += limit(rule.max)
  }
  if (floor > limit(max)) return 'Обязательных элементов ' + floor + '. Увеличьте общий максимум или уменьшите минимумы типов.'
  if (ceiling < Number(min)) return 'Допустимо только ' + ceiling + '. Уменьшите общий минимум или увеличьте лимиты типов.'
  return ''
}

export interface TrialItem {
  key: number
  id: string
  value: string
  ref?: string
  children?: TrialItem[]
}

export function countIssue(field: FieldDefinition, rows: TrialItem[], targets: FieldTarget[]) {
  const min = Math.max(Number(field.min ?? 0), field.required ? 1 : 0)
  if (rows.length < min) return 'Добавьте ещё ' + (min - rows.length) + ' для общего минимума.'
  if (rows.length > limit(field.max)) return 'Уберите лишние элементы. Общий максимум ' + field.max + '.'
  const counts = new Map<string, number>()
  const refs = new Set<string>()
  for (const item of rows) {
    if (!field.rules?.some(rule => rule.id === item.id)) return 'Удалите элемент недопустимого типа.'
    counts.set(item.id, (counts.get(item.id) ?? 0) + 1)
    if (item.ref === undefined) continue
    if (!field.staticItems) return 'Уберите статические элементы.'
    const ref = item.ref.trim()
    if (!ref) return 'Укажите ID статического экземпляра.'
    if (!field.repeats && refs.has(ref)) return 'Уберите повторную ссылку или разрешите повторения.'
    refs.add(ref)
  }
  for (const rule of field.rules ?? []) {
    const count = counts.get(rule.id) ?? 0
    const name = targets.find(t => t.id === rule.id)?.name ?? rule.id
    if (count < Number(rule.min)) return '«' + name + '». Добавьте ещё ' + (Number(rule.min) - count) + '.'
    if (count > limit(rule.max)) return '«' + name + '». Допускается максимум ' + rule.max + '.'
  }
  return ''
}

export function atLimit(field: FieldDefinition, rule: ListRule, rows: TrialItem[]) {
  return rows.length >= limit(field.max) || rows.filter(item => item.id === rule.id).length >= limit(rule.max)
}

export function fieldAddress(values: Record<string, string>) {
  const params = new URLSearchParams(Object.entries(values).filter(([, value]) => value))
  return '/fields' + (params.size ? '?' + params : '')
}

export function fieldReferences(row: { publicId: string; code: string }, catalog: FieldSummary[]) {
  return catalog.flatMap(field => {
    const versions = [{ version: field.latestVersion, value: field.latest }]
    if (field.activeVersion && field.active && field.activeVersion !== field.latestVersion) {
      versions.push({ version: field.activeVersion, value: field.active })
    }
    return versions.flatMap(({ version, value }) =>
      references(value).filter(id => id.startsWith(row.publicId + '@') && id.endsWith(':' + row.code))
        .map(id => ({
          version, id, name: value.name, code: value.code, field: field.publicId,
          targetVersion: id.split(/[@:]/)[1], tab: value.kind === 'list' ? 'rules' : 'basic',
        })))
  })
}
