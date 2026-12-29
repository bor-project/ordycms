import type { ArrayDraft, ModelSchemaDto, ObjectDraft, ScalarDraft } from '../contracts.ts'
import type { FieldDefinition } from '../fields/contracts.ts'
import type { TrialItem } from '../fields/model.ts'
import { createDraft, withDraftChanges } from '../draft.ts'

function text(node: ObjectDraft, key: string) {
  const part = node.properties[key]
  return part?.kind === 'text' ? String(part.value) : undefined
}

function rowType(schema: ModelSchemaDto, node: ArrayDraft) {
  const typeId = schema.types.find(t => t.id === node.typeId)?.itemTypeId
  const type = schema.types.find(t => t.id === typeId)
  if (!type) throw new Error('Не удалось найти тип элемента списка.')
  return type
}

function childKey(field: FieldDefinition, id: string) {
  return 'children_' + field.rules?.findIndex(rule => rule.id === id)
}

export function listRows(schema: ModelSchemaDto, node: ArrayDraft, field: FieldDefinition): TrialItem[] {
  const type = rowType(schema, node)
  return node.items.map((item, key) => {
    if (item.kind !== 'object') throw new Error('В списке ожидаются объекты.')
    const id = text(item, 'type') ?? ''
    const row: TrialItem = { key, id, value: text(item, 'value') ?? '', ref: text(item, 'static_id') }
    const code = childKey(field, id)
    const child = item.properties[code]
    if (child) {
      const nested = type.properties.find(p => p.code === code)?.field
      if (child.kind !== 'array' || nested?.kind !== 'list') throw new Error('Проверьте тип вложенного списка.')
      row.children = listRows(schema, child, nested)
    }
    return row
  })
}

export function withListRows(schema: ModelSchemaDto, node: ArrayDraft, field: FieldDefinition, rows: TrialItem[]): ArrayDraft {
  const type = rowType(schema, node)
  const items = rows.map(row => {
    const item = node.items[row.key] ?? createDraft(schema, type.id)
    if (item.kind !== 'object') throw new Error('В списке ожидаются объекты.')
    const properties = { ...item.properties }
    function assign(code: string, value: string) {
      const current = properties[code]
      if (current?.kind === 'text') {
        if (current.value !== value) properties[code] = withDraftChanges<ScalarDraft>(current, { ...current, value })
        return
      }
      const property = type.properties.find(p => p.code === code)
      if (!property) throw new Error('В схеме отсутствует свойство элемента списка.')
      properties[code] = { typeId: property.typeDefinitionId, kind: 'text', value }
    }
    const code = childKey(field, row.id)
    const property = type.properties.find(p => p.code === code)
    if (property?.field?.kind === 'list') {
      const child = properties[code] ?? createDraft(schema, property.typeDefinitionId)
      if (child.kind !== 'array') throw new Error('Проверьте тип вложенного списка.')
      properties[code] = withListRows(schema, child, property.field, row.children ?? [])
    } else if (row.children !== undefined) {
      throw new Error('В схеме отсутствует поле вложенного списка.')
    }
    assign('type', row.id)
    assign('value', row.value)
    if (row.ref === undefined) delete properties.static_id
    else assign('static_id', row.ref)
    if (Object.keys(properties).length === Object.keys(item.properties).length
      && Object.keys(properties).every(key => properties[key] === item.properties[key])) return item
    return withDraftChanges(item, { ...item, properties })
  })
  if (items.length === node.items.length && items.every((item, key) => item === node.items[key])) return node
  return withDraftChanges(node, { ...node, items })
}
