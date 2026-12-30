import type { Blueprint, ChildRule, RegionRule } from '../builder/contracts.ts'
import type { ArrayDraft, DraftNode, ModelSchemaDto, ObjectDraft, ScalarDraft } from '../contracts.ts'
import { createDraft, withDraftChanges } from '../draft.ts'

export type ChildType = ChildRule & { target: Blueprint; typeCode: string }
export interface Placement {
  rule: ChildType
  item: ObjectDraft
  child: ObjectDraft
  path?: ScalarDraft
}

function resolved(rule: ChildRule): rule is ChildType {
  return !!rule.typeCode && !!rule.target
}

function asObject(node: DraftNode): ObjectDraft {
  if (node?.kind !== 'object') throw new Error('Не удалось прочитать объект. Откройте другую версию.')
  return node
}

function children(parent: ObjectDraft, region: RegionRule): ArrayDraft {
  const list = parent.properties[region.code]
  if (list?.kind !== 'array') throw new Error('Список отсутствует. Откройте другую версию.')
  return list
}

export function placements(parent: ObjectDraft, region: RegionRule): Placement[] {
  const rules = region.children.filter(resolved)
  return children(parent, region).items.map(entry => {
    const item = asObject(entry)
    const rule = rules.find(option => Object.hasOwn(item.properties, option.target.code))
    if (!rule) throw new Error('Тип элемента недоступен. Откройте другую версию.')
    const child = asObject(item.properties[rule.target.code])
    const path = item.properties.path
    if (rule.target.kind === 'page' && path?.kind !== 'text') {
      throw new Error('Адрес страницы недоступен. Откройте другую версию.')
    }
    return { rule, item, child, path: rule.target.kind === 'page' && path.kind === 'text' ? path : undefined }
  })
}

export function availableTypes(region: RegionRule, items: readonly Placement[]) {
  const rules = region.children.filter(resolved)
  return allowedChoices(rules, items.map(item => item.rule.publicId), region.max)
}

export function allowedChoices<T extends ChildRule>(rules: T[], selectedIds: string[], max: number) {
  if (selectedIds.length >= max) return []
  const selected = new Set(selectedIds)
  const missing = rules.filter(rule => rule.required && !selected.has(rule.publicId))
  if (missing.length >= max - selectedIds.length) return missing
  return rules.filter(rule => !rule.unique || !selected.has(rule.publicId))
}

export function newPlacement(schema: ModelSchemaDto, parent: ObjectDraft, region: RegionRule, rule: ChildType): Placement {
  const list = children(parent, region)
  const itemType = schema.types.find(type => type.id === list.typeId)?.itemTypeId
  const childType = schema.types.find(type => type.code === rule.typeCode)
  if (!itemType || !childType) throw new Error('Не удалось найти тип. Обновите страницу и повторите выбор.')
  const item = asObject(createDraft(schema, itemType))
  const child = asObject(createDraft(schema, childType.id))
  const address = item.properties.path
  if (address?.kind !== 'text') return { rule, item, child }
  const hasHome = list.items.some(node => {
    const path = asObject(node).properties.path
    return path?.kind === 'text' && path.value === '/'
  })
  const path = { ...address, value: hasHome ? '' : '/' }
  return { rule, item, child, path }
}

function replaceList(parent: ObjectDraft, region: RegionRule, list: ArrayDraft, items: DraftNode[]) {
  const properties = { ...parent.properties, [region.code]: withDraftChanges(list, { ...list, items }) }
  return withDraftChanges(parent, { ...parent, properties })
}

export function savePlacement(parent: ObjectDraft, region: RegionRule, index: number, entry: Placement) {
  const list = children(parent, region)
  const { item, child, rule, path } = entry
  const properties = { ...item.properties, ...(path && { path }), [rule.target.code]: child }
  const items = [...list.items]
  items[index] = withDraftChanges(item, { ...item, properties })
  return replaceList(parent, region, list, items)
}

export function removePlacement(parent: ObjectDraft, region: RegionRule, index: number) {
  const list = children(parent, region)
  return replaceList(parent, region, list, list.items.filter((_, position) => position !== index))
}

export function movePlacement(parent: ObjectDraft, region: RegionRule, from: number, to: number) {
  const list = children(parent, region)
  if (from === to || to < 0 || to >= list.items.length || from < 0 || from >= list.items.length) return parent
  const items = [...list.items]
  const [moved] = items.splice(from, 1)
  items.splice(to, 0, moved)
  return replaceList(parent, region, list, items)
}
