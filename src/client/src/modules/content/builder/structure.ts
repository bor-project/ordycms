import type { ArrayDraft, ObjectDraft, ModelSchemaDto } from '../contracts.ts'
import type { Blueprint, RegionRule } from './contracts.ts'

export function regionsOf(type: Blueprint): RegionRule[] {
  if (type.kind === 'widget') return type.regions ?? []
  const primary = { code: 'children', name: type.kind === 'page' ? 'Содержимое' : 'Страница', width: 12, children: type.children, min: type.min, max: type.max }
  return (type.regions?.length ? type.regions : [primary]).map(region => region.code === 'children'
    ? { ...region, children: type.children, min: type.min, max: type.max } : region)
}

export function blueprintIndex(schema: ModelSchemaDto) {
  const index = new Map<string, Blueprint>()
  function visit(type: Blueprint, code: string) {
    if (index.has(code)) return
    index.set(code, type)
    for (const region of regionsOf(type)) {
      for (const rule of region.children) {
        if (rule.typeCode && rule.target) visit(rule.target, rule.typeCode)
      }
    }
  }
  const root = schema.designer?.blueprint
  if (root) visit(root, root.code)
  return index
}

export function bindBlueprint(schema: ModelSchemaDto): ModelSchemaDto {
  const index = blueprintIndex(schema)
  if (!index.size) return schema
  return { ...schema, types: schema.types.map(type => {
    const def = index.get(type.code)
    if (!def) return type
    const fields = new Map(def.fields.map(field => [field.code, field]))
    if (def.kind === 'site') {
      fields.set('site_name', { name: 'Название сайта', kind: 'text', code: 'site_name', required: true })
      fields.set('domain', { name: 'Домен', kind: 'text', code: 'domain', required: true })
    }
    return { ...type, properties: type.properties.map(property => ({ ...property, field: fields.get(property.code) })) }
  }) }
}

export function regionRows(def: Blueprint, skeleton: ArrayDraft) {
  const regions = regionsOf(def)
  const byKey = new Map(regions.map(region => [region.code, region]))
  return skeleton.items.flatMap(row => {
    if (row.kind !== 'object') return []
    const { key, width } = row.properties
    if (key?.kind !== 'text' || width?.kind !== 'integer') return []
    const info = byKey.get(String(key.value))
    return info ? [{ ...info, width: Number(width.value) }] : []
  })
}

export function reorderSkeleton(skeleton: ArrayDraft, regions: RegionRule[]): ArrayDraft {
  const rows = new Map(skeleton.items.flatMap(row => row.kind === 'object' && row.properties.key?.kind === 'text'
    ? [[row.properties.key.value, row] as const] : []))
  return { ...skeleton, origin: skeleton.origin ?? skeleton, items: regions.map((region): ObjectDraft => {
    const row = rows.get(region.code)!
    const width = row.properties.width
    if (width.kind !== 'integer' || width.value === String(region.width)) return row
    return { ...row, origin: row.origin ?? row, properties: { ...row.properties, width: { ...width, origin: width.origin ?? width, value: String(region.width) } } }
  }) }
}
