import type { ModelSchemaDto } from '../contracts.ts'
import type { Designer, FormField } from '../designer-contracts.ts'
import type { FieldSummary, FieldTarget } from '../fields/contracts.ts'
import { bindField } from '../fields/binding.ts'
import type { SchemaDraft } from '../schema/contracts.ts'
import { createForm, getFields, reorder } from '../schema/designer.ts'
import { newProperty, newType } from '../schema/model.ts'
import { validCode, validLabel } from '../schema/validate-designer.ts'
import type { WidgetDraft, WidgetMember, WidgetSummary } from './contracts.ts'
import { widgetCodeLength, widgetPrefix } from './address.ts'

export function publishedMember(row: FieldSummary): WidgetMember | undefined {
  if (row.active && row.activeVersion) return { publicId: row.publicId, version: row.activeVersion, definition: row.active }
}

export function removeMember(draft: WidgetDraft, code: string): WidgetDraft {
  return {
    ...draft,
    members: draft.members.filter(item => item.definition.code !== code),
    conditions: draft.conditions.filter(rule => rule.source !== code && rule.field !== code),
  }
}

export function moveMember(draft: WidgetDraft, code: string, index: number): WidgetDraft {
  const from = draft.members.findIndex(item => item.definition.code === code)
  if (index < 0 || index >= draft.members.length || from < 0 || from === index) return draft
  return { ...draft, members: reorder(draft.members, from, index) }
}

export function widgetIssue(draft: WidgetDraft, rows: WidgetSummary[], owner: string) {
  if (!validLabel(draft.name.trim())) return 'Укажите название виджета до 160 символов.'
  if (!validCode(draft.code, widgetCodeLength)) {
    return 'Начните код API со строчной латинской буквы. Используйте строчные латинские буквы, цифры и подчёркивание.'
  }
  if (rows.some(row => row.publicId !== owner && row.code === draft.code)) {
    return 'Такой код уже занят. Укажите другой код API.'
  }
  if (!draft.members.length) return 'Добавьте в виджет хотя бы одно поле из каталога.'
  const ids = new Set(draft.members.map(member => member.publicId))
  if (ids.size !== draft.members.length) return 'Уберите повторяющиеся поля.'
  return ''
}

export function compileWidget(draft: WidgetDraft, targets: FieldTarget[]): SchemaDraft {
  const root = { ...newType('object'), code: draft.code }
  const form = createForm(root)
  form.label = draft.name.trim()
  form.role = 'element'
  const designer: Designer = {
    widget: { code: draft.code, conditions: draft.conditions },
    types: [form], editors: [], areas: [], blocks: [],
  }
  const schema = { code: widgetPrefix + draft.code, designer, types: [root] }
  const conditional = new Set(draft.conditions.filter(rule => rule.effect !== 'require').map(rule => rule.field))
  for (const { publicId, version, definition } of draft.members) {
    const fieldRef = { publicId, version }
    const binding = bindField(schema, definition, fieldRef, targets)
    const { code, name, required } = definition
    schema.types.push(...binding.types)
    designer.types.push(...binding.forms)
    root.properties.push({ ...newProperty(binding.value.key), code, isRequired: !!required && !conditional.has(code) })
    form.tabs[0].groups[0].fields.push({ code, label: name, fieldRef })
  }
  return schema
}

export function widgetForm(schema: ModelSchemaDto) {
  const widget = schema.designer?.widget
  const root = schema.designer?.types.find(type => type.code === widget?.code && type.role === 'element')
  if (!root || !widget) throw new Error('В этой версии нет виджета. Выберите другую версию.')
  return { name: root.label, code: widget.code, conditions: widget.conditions, fields: getFields(root) }
}

export function pinnedId(field: FormField) {
  if (!field.fieldRef) throw new Error('В виджете отсутствует ссылка на поле. Выберите другую версию.')
  return field.fieldRef.publicId + '@' + field.fieldRef.version
}

export function readWidget(schema: ModelSchemaDto, targets: FieldTarget[]): WidgetDraft {
  const { fields, ...widget } = widgetForm(schema)
  const definitions = new Map(targets.map(t => [t.id, t.definition]))
  const members = fields.map(field => {
    const definition = definitions.get(pinnedId(field))
    if (!definition || definition.code !== field.code) throw new Error('Не удалось загрузить поле «' + field.label + '». Обновите страницу.')
    return { ...field.fieldRef!, definition }
  })
  return { ...widget, members }
}
