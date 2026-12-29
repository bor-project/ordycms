import type { ModelSchemaDto, PropertySchemaDto } from '../contracts.ts'
import type { FieldDefinition, FieldVersion } from '../fields/contracts.ts'
import { formTabs } from '../layout/model.ts'

type Binding = { version: string; property: PropertySchemaDto }

export async function bindFields(schema: ModelSchemaDto, history: (id: string) => Promise<FieldVersion[]>) {
  if (!schema.designer) return schema
  const bindings = new Map<string, Binding[]>()
  for (const type of schema.types) {
    if (type.kind !== 'object') continue
    const properties = new Map(type.properties.map(p => [p.code, p]))
    const groups = formTabs(schema, type.id).flatMap(tab => tab.groups)
    for (const { fieldRef, code } of groups.flatMap(group => group.fields)) {
      if (!fieldRef) continue
      const property = properties.get(code)
      if (!property) throw new Error('В схеме отсутствует свойство поля. Обновите страницу.')
      const entries = bindings.get(fieldRef.publicId) ?? []
      entries.push({ version: fieldRef.version, property })
      bindings.set(fieldRef.publicId, entries)
    }
  }

  if (!bindings.size) return schema
  const fields = new Map<PropertySchemaDto, FieldDefinition>()
  await Promise.all([...bindings].map(async ([publicId, entries]) => {
    const rows = await history(publicId)
    const versions = new Map(rows.map(row => [row.version, row.definition]))
    for (const { version, property } of entries) {
      const field = versions.get(version)
      if (!field) throw new Error('Версия поля недоступна. Обновите страницу.')
      fields.set(property, field)
    }
  }))
  const types = schema.types.map(type => ({
    ...type,
    properties: type.properties.map(property =>
      fields.has(property) ? { ...property, field: fields.get(property) } : property),
  }))
  return { ...schema, types }
}
