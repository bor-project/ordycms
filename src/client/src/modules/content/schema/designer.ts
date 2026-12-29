import type { ModelSchemaDto, ValueKind } from '../contracts.ts'
import type { Designer, FormType, FormField, FormGroup, AreaType, BlockType } from '../designer-contracts.ts'
import type { SchemaDraft, SchemaTypeDraft, SchemaRuleDraft, SchemaCatalogDto } from './contracts.ts'

export const kindLabels: Record<ValueKind, string> = {
  text: 'Текст', integer: 'Целое', decimal: 'Число', boolean: 'Логическое', timestamp: 'Дата и время',
  uuid: 'UUID', binary: 'Файл', object: 'Объект', array: 'Массив',
}

export const roleLabels = {
  document: 'Документ',
  element: 'Вложенный элемент',
  composition: 'Композиция',
}

export function createForm(type: SchemaTypeDraft): FormType {
  const fields = type.properties.map(({ code }) => ({ code, label: code }))
  return {
    code: type.code, label: type.code, role: 'document', children: [], compositions: [],
    tabs: [{ label: 'Основное', groups: [{ label: 'Свойства', fields }] }],
  }
}

export function getDesigner(draft: SchemaDraft): Designer {
  return draft.designer ?? {
    types: draft.types.filter(type => type.kind === 'object').map(createForm),
    editors: [], areas: [], blocks: [],
  }
}

export function getFields(form: FormType): FormField[] {
  return form.tabs.flatMap(tab => tab.groups.flatMap(group => group.fields))
}

export function formParts(designer: Designer, root: FormType): FormType[] {
  const visited = new Set<string>()
  const parts: FormType[] = []
  function add(next?: FormType) {
    if (!next || visited.has(next.code)) return
    visited.add(next.code)
    parts.push(next)
    next.compositions.forEach(code => add(designer.types.find(item => item.code === code)))
  }
  add(root)
  return parts
}

export function replace<T>(items: T[], index: number, next: T): T[] {
  return items.toSpliced(index, 1, next)
}

export function reorder<T>(items: T[], index: number, target: number): T[] {
  if (index < 0 || index >= items.length || index === target) return items
  return items.toSpliced(index, 1).toSpliced(target, 0, items[index])
}

export function moveGroup(form: FormType, fromTab: number, from: number, toTab: number, to: number): FormType {
  const group = form.tabs[fromTab]?.groups[from]
  if (!group || !form.tabs[toTab]) return form
  const tabs = form.tabs.map((tab, index) => {
    const groups = index === fromTab ? tab.groups.toSpliced(from, 1) : tab.groups
    return { ...tab, groups: index === toTab ? groups.toSpliced(to, 0, group) : groups }
  })
  return { ...form, tabs }
}

export interface Location { tab: number; group: number; field: number }

export function setGroup(form: FormType, location: Location, group: FormGroup): FormType {
  const tab = form.tabs[location.tab]
  const groups = replace(tab.groups, location.group, group)
  return { ...form, tabs: replace(form.tabs, location.tab, { ...tab, groups }) }
}

export function moveField(form: FormType, from: Location, to: Location): FormType {
  const source = form.tabs[from.tab]?.groups[from.group]
  const field = source?.fields[from.field]
  if (!field || !form.tabs[to.tab]?.groups[to.group]) return form
  const removed = setGroup(form, from, { ...source, fields: source.fields.toSpliced(from.field, 1) })
  const target = removed.tabs[to.tab].groups[to.group]
  return setGroup(removed, to, { ...target, fields: target.fields.toSpliced(to.field, 0, field) })
}

export function withForm(designer: Designer, form: FormType): Designer {
  return { ...designer, types: designer.types.map(item => item.code === form.code ? form : item) }
}

export function updateType(draft: SchemaDraft, next: SchemaTypeDraft, form?: FormType): SchemaDraft {
  const previous = draft.types.find(type => type.key === next.key)
  const types = previous ? draft.types.map(type => type.key === next.key ? next : type) : [...draft.types, next]
  if (!form) return { ...draft, types }
  const designer = getDesigner(draft)
  const rename = (code: string) => previous?.code === code ? next.code : code
  const updated = { ...form, code: next.code }
  const forms = designer.types.map(item => {
    const source = previous?.code === item.code ? updated : item
    return { ...source, children: source.children.map(rename), compositions: source.compositions.map(rename) }
  })
  if (!previous) forms.push(updated)
  const blocks = designer.blocks.map(block => ({ ...block, contentType: rename(block.contentType),
    settingsType: block.settingsType ? rename(block.settingsType) : block.settingsType }))
  return { ...draft, types, designer: { ...designer, types: forms, blocks } }
}

export function typeUsages(draft: SchemaDraft, key: string): { code: string; label: string }[] {
  const type = draft.types.find(item => item.key === key)
  if (!type) return []
  const designer = getDesigner(draft)
  const usages: { code: string; label: string }[] = []
  for (const owner of draft.types) {
    const form = designer.types.find(item => item.code === owner.code)
    const label = form?.label ?? owner.code
    for (const property of owner.properties.filter(item => item.typeKey === key)) {
      usages.push({ code: owner.code, label: label + ' / ' + property.code })
    }
    if (owner.itemTypeKey === key) usages.push({ code: owner.code, label: label + ' · массив' })
    if (form?.compositions.includes(type.code)) usages.push({ code: owner.code, label: label + ' · композиция' })
    if (form?.children.includes(type.code)) usages.push({ code: owner.code, label: label + ' · дочерний документ' })
  }
  for (const block of designer.blocks) {
    if (block.contentType === type.code || block.settingsType === type.code)
      usages.push({ code: '', label: 'Блок · ' + block.label })
  }
  return usages
}

export function createArea(code: string, label: string, mode: AreaType['mode']): AreaType {
  return { code, label, mode, columns: mode === 'grid' ? 12 : 1, min: 0, max: 1000, rules: [] }
}

export function allows(area: AreaType, block: BlockType): boolean {
  return area.rules.some(rule => rule.block === block.code || rule.group === block.group)
}

export function previewSchema(draft: SchemaDraft, catalog: SchemaCatalogDto): ModelSchemaDto {
  const designer = getDesigner(draft)
  function constraints(rules: SchemaRuleDraft[]) {
    return rules.map(rule => ({
      code: rule.code,
      argument: { kind: catalog.constraints.find(item => item.code === rule.code)!.argumentKind, value: rule.value },
    }))
  }
  const types = draft.types.map(type => {
    const form = designer.types.find(item => item.code === type.code)
    const parts = form ? formParts(designer, form).map(item => draft.types.find(other => other.code === item.code)!) : [type]
    const properties = parts.flatMap(part => part.properties.map(property => ({
      id: property.key, code: property.code, typeDefinitionId: property.typeKey,
      isRequired: property.isRequired, constraints: constraints(property.constraints),
    })))
    const kind = type.kind
    return {
      id: type.key, code: type.code, kind, itemTypeId: type.itemTypeKey, properties, constraints: constraints(type.constraints),
      enumeration: kind === 'object' || kind === 'array' ? null : type.enumeration?.map(value => ({ kind, value })) ?? null,
    }
  })
  return { id: 'preview', modelPublicId: '', version: '0', types, designer }
}
