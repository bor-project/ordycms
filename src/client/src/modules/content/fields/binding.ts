import type { FormField, FormType } from '../designer-contracts.ts'
import type { SchemaDraft, SchemaTypeDraft } from '../schema/contracts.ts'
import { createForm, getDesigner, getFields } from '../schema/designer.ts'
import { newProperty, newRule, newType } from '../schema/model.ts'
import type { FieldDefinition, FieldTarget } from './contracts.ts'

export interface Binding {
  ref: NonNullable<FormField['fieldRef']>
  value: SchemaTypeDraft
  types: SchemaTypeDraft[]
  forms: FormType[]
}

function addBound(target: SchemaTypeDraft, code: string, value?: string) {
  if (value) target.constraints.push({ ...newRule(code, 'text'), value })
}

function scalar(field: FieldDefinition) {
  const value = newType(field.kind === 'number' ? field.format === 'decimal' ? 'decimal' : 'integer'
    : field.kind === 'flag' ? 'boolean' : 'text')
  if (field.kind === 'text' || field.kind === 'email') {
    addBound(value, 'min_length', field.min)
    addBound(value, 'max_length', field.max)
    addBound(value, 'pattern', field.pattern)
  } else if (field.kind === 'number') {
    addBound(value, 'minimum', field.min)
    addBound(value, 'maximum', field.max)
  } else if (field.kind === 'options') value.enumeration = field.pairs!.map(pair => pair[1])
  return value
}

export function bindField(draft: SchemaDraft, field: FieldDefinition, ref: Binding['ref'], targets: FieldTarget[] = []): Binding {
  const designer = getDesigner(draft)
  const types: SchemaTypeDraft[] = []
  const forms: FormType[] = []
  for (const form of designer.types) {
    const member = getFields(form).find(f => f.fieldRef?.publicId === ref.publicId && f.fieldRef.version === ref.version)
    if (!member) continue
    const prop = draft.types.find(type => type.code === form.code)?.properties.find(p => p.code === member.code)
    const value = draft.types.find(type => type.key === prop?.typeKey)
    if (value) return { ref, types, forms, value }
  }
  const codes = new Set(draft.types.map(type => type.code))
  function add(type: SchemaTypeDraft, suffix: string) {
    const base = field.code.slice(0, 90) + '_v' + ref.version + suffix
    let code = base
    for (let i = 2; codes.has(code); i++) code = base + '_' + i
    codes.add(code)
    type.code = code
    types.push(type)
    return type
  }
  function listItem() {
    const tag = add(newType('text'), '_type')
    tag.enumeration = field.rules!.map(rule => rule.id)
    const text = add(newType('text'), '_value')
    const item = add(newType('object'), '_item')
    item.properties = [
      { ...newProperty(tag.key), code: 'type', isRequired: true },
      { ...newProperty(text.key), code: 'value', isRequired: true },
    ]
    if (field.staticItems && field.level !== 3) item.properties.push({ ...newProperty(text.key), code: 'static_id' })
    const children = new Map<string, Binding>()
    for (const [index, rule] of field.rules!.entries()) {
      if (field.level !== 3) break
      const child = targets.find(t => t.id === rule.id)?.definition
      if (!child) throw new Error('Не найдена версия поля списка. Загрузите каталог заново.')
      if (child.kind !== 'list') continue
      const [publicId, version] = rule.id.split('@')
      const next = bindField({ ...draft, types: [...draft.types, ...types],
        designer: { ...designer, types: [...designer.types, ...forms] } }, child, { publicId, version }, targets)
      const code = 'children_' + index
      item.properties.push({ ...newProperty(next.value.key), code })
      children.set(code, next)
      for (const added of next.types) codes.add(added.code)
      types.push(...next.types)
      forms.push(...next.forms)
    }
    const form = createForm(item)
    form.role = 'element'
    form.label = ('Элемент списка «' + field.name + '»').slice(0, 160).trim()
    const labels: Record<string, string> = { type: 'Тип', value: 'Значение', static_id: 'Статический экземпляр' }
    for (const f of getFields(form)) {
      const child = children.get(f.code)
      f.label = labels[f.code] ?? 'Вложенный список ' + f.code.slice(9)
      if (child) f.fieldRef = child.ref
    }
    forms.push(form)
    return item
  }
  const list = field.kind === 'list'
  const item = list ? listItem() : add(scalar(field), field.many ? '_item' : '')
  if (!list && !field.many) return { ref, types, forms, value: item }
  const value = add(newType('array'), '')
  value.itemTypeKey = item.key
  addBound(value, 'min_items', list ? field.min : field.manyMin)
  addBound(value, 'max_items', list ? field.max : field.manyMax)
  return { ref, types, forms, value }
}
