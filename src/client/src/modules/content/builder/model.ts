import type { FieldDefinition } from '../fields/contracts.ts'
import { defaultSettings, settingsIssue } from '../fields/settings.ts'
import { fieldTypeIssue } from './field-controls.ts'
import { validCode, validLabel } from '../schema/validate-designer.ts'
import type { Blueprint, BlueprintKind, BlueprintSummary, ChildRule, FieldType, RegionRule } from './contracts.ts'

type Rules = Pick<Blueprint, 'children' | 'min' | 'max'>
const reserved = ['children', 'skeleton', 'site_name', 'domain']

export function newRegion(kind: BlueprintKind): RegionRule {
  return { code: 'children', name: kind === 'site' ? 'Страница' : 'Содержимое', children: [], width: 12, min: 0, max: 0 }
}

export function newBlueprint(kind: BlueprintKind): Blueprint {
  return {
    kind, code: '', name: '', fields: [], children: [],
    min: kind === 'site' ? 1 : 0, max: kind === 'widget' ? 0 : 64,
    regions: kind === 'widget' ? [] : [newRegion(kind)], allowLayout: false,
  }
}

function settingValues(type: FieldType, definition: Partial<FieldDefinition>) {
  return Object.fromEntries(Object.entries(definition).filter(([key]) => type.settings.includes(key)))
}

export function newField(type: FieldType): FieldDefinition {
  return { name: '', code: '', kind: type.kind, ...settingValues(type, defaultSettings(type.kind)) }
}

function pin({ publicId, version, required, unique }: ChildRule): ChildRule {
  return { publicId, version, required, unique }
}

export function acceptsChild(row: BlueprintSummary, parentId?: string): boolean {
  if (!row.activeVersion || row.publicId === parentId) return false
  if (parentId && row.activeChildren.includes(parentId)) return false
  return !row.activeIsPrivate || (!!parentId && !!row.activeAllowedParents?.includes(parentId))
}

function privacyIssue(draft: Blueprint, catalog: BlueprintSummary[], id: string): string {
  if (!draft.isPrivate) return ''
  const parents = draft.allowedParents ?? []
  if (!parents.length) return 'Выберите хотя бы один разрешённый родительский виджет.'
  if (parents.length > 128) return 'Оставьте до 128 родительских виджетов.'
  const available = new Set(catalog.map(row => row.publicId))
  if (parents.includes(id) || new Set(parents).size !== parents.length || parents.some(parent => !available.has(parent))) {
    return 'Проверьте список разрешённых родителей. Выберите другие виджеты без повторов.'
  }
  return ''
}

export function toBlueprint(draft: Blueprint, types: FieldType[]): Blueprint {
  const fields = draft.fields.map(field => {
    const type = types.find(item => item.kind === field.kind)
    if (!type) throw new Error('Тип поля недоступен. Обновите страницу.')
    return { kind: field.kind, name: field.name.trim(), code: field.code, ...settingValues(type, field) }
  })
  const regions = draft.regions?.map(region => ({
    ...region, name: region.name.trim(), children: region.children.map(pin),
  }))
  const { kind, code, name, children, min, max, allowLayout } = draft
  const privacy = kind === 'widget' && draft.isPrivate ? { isPrivate: true, allowedParents: draft.allowedParents } : {}
  return { kind, code, name: name.trim(), fields, regions, children: children.map(pin), min, max, allowLayout, ...privacy }
}

export function changeField(draft: Blueprint, index: number, next?: FieldDefinition): Blueprint {
  const fields = draft.fields.toSpliced(index, 1, ...next ? [next] : [])
  return { ...draft, fields }
}

export function rulesIssue({ children, min, max }: Rules, site = false): string {
  if (!children.length) return site ? 'Выберите допустимые типы страниц.' : 'Выберите допустимые типы виджетов.'
  if (children.length > 64) return 'Оставьте до 64 допустимых типов.'
  if (new Set(children.map(item => item.publicId)).size !== children.length) return 'Уберите повторяющиеся типы.'
  if (site && min < 1) return 'Для сайта нужна хотя бы одна страница.'
  if (!Number.isInteger(min) || min < 0 || !Number.isInteger(max) || max < 1 || max > 1000) {
    return 'Укажите целый минимум от нуля и максимум от 1 до 1000.'
  }
  if (min > max) return 'Увеличьте максимум или уменьшите минимум.'
  if (children.filter(rule => rule.required).length > max) return 'Увеличьте максимум или снимите обязательность с части типов.'
  if (children.every(rule => rule.unique) && min > children.length) return 'Уменьшите минимум или разрешите повторы для одного из типов.'
  return ''
}

export function blueprintIssue(draft: Blueprint, catalog: BlueprintSummary[], id: string, types: FieldType[]): string {
  if (!validLabel(draft.name.trim())) return 'Укажите название до 160 символов.'
  if (!validCode(draft.code, 111)) return 'Начните код API со строчной латинской буквы. Используйте строчные латинские буквы, цифры и подчёркивание.'
  if (draft.kind === 'page' && draft.code === 'path') return 'Код path зарезервирован. Измените код API.'
  if (catalog.some(row => row.code === draft.code && row.publicId !== id)) return 'Код API занят. Выберите другой код.'
  const widget = draft.kind === 'widget'
  const regions = draft.regions ?? []
  if (widget && !draft.fields.length && !regions.length) return 'Добавьте хотя бы одно поле.'
  const compositionIssue = widget ? privacyIssue(draft, catalog, id) : rulesIssue(draft, draft.kind === 'site')
  if (compositionIssue) return compositionIssue
  const used = new Set(widget ? [] : reserved)
  for (const [index, field] of draft.fields.entries()) {
    if (!validLabel(field.name.trim())) return 'Укажите название поля ' + (index + 1) + '.'
    const prefix = '«' + field.name + '». '
    const typeIssue = fieldTypeIssue(types.find(type => type.kind === field.kind))
    if (typeIssue) return prefix + typeIssue
    if (!validCode(field.code, 117)) return prefix + 'Используйте строчные латинские буквы, цифры и подчёркивание. Начните код с буквы.'
    if (used.has(field.code)) return prefix + 'Код ' + field.code + ' уже занят. Измените его.'
    used.add(field.code)
    const issue = settingsIssue(field)
    if (issue) return prefix + issue
  }
  if (regions.length > 64) return widget ? 'Оставьте до 64 списков.' : 'Оставьте до 64 областей.'
  if (!widget && regions.length && regions.filter(region => region.code === 'children').length !== 1) {
    return 'Код children зарезервирован для основной области. Измените код дополнительной области.'
  }
  for (const region of regions) {
    if (!Number.isInteger(region.width) || region.width < 1 || region.width > 12) return 'Укажите ширину области от 1 до 12 колонок.'
    if (!validLabel(region.name.trim())) return widget ? 'Укажите название списка.' : 'Укажите название области.'
    if (!widget && region.code === 'children') continue
    const prefix = (widget ? 'Список «' : 'Область «') + region.name + '». '
    if (widget && ['children', 'skeleton'].includes(region.code)) return prefix + 'Код зарезервирован. Измените его.'
    if (!validCode(region.code, 117)) return prefix + 'Начните код API с буквы. Используйте строчные латинские буквы, цифры и подчёркивание.'
    if (used.has(region.code)) return prefix + 'Код ' + region.code + ' уже занят. Измените его.'
    used.add(region.code)
    const issue = rulesIssue(region)
    if (issue) return prefix + issue
    if (widget && region.children.some(child => child.publicId === id)) return prefix + 'Нельзя вложить виджет в себя.'
  }
  return ''
}

export function references(rows: BlueprintSummary[], id: string) {
  return rows.flatMap(row => {
    const latest = row.children.includes(id) ? [{ row, name: row.name, version: row.latestVersion }] : []
    if (row.activeVersion && row.activeVersion !== row.latestVersion && row.activeChildren.includes(id)) {
      latest.push({ row, name: row.activeName ?? row.name, version: row.activeVersion })
    }
    return latest
  })
}
