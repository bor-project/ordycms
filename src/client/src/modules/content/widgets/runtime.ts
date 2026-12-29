import type { DraftNode, ModelSchemaDto, ObjectDraft, TypeSchemaDto } from '../contracts.ts'
import { evaluateConditions } from './conditions.ts'

function selectedValues(node: DraftNode): string[] {
  if (node.kind === 'array') return node.items.flatMap(item => item.kind === 'text' ? [String(item.value)] : [])
  if (node.kind === 'boolean' || node.kind === 'text') return [String(node.value)]
  return []
}

export function pageSlotAt(schema: ModelSchemaDto, type: TypeSchemaDto | undefined, path: readonly string[]) {
  if (!type || path.length !== 1) return
  return schema.designer?.page?.slots.find(slot => slot.code === path[0] && slot.typeCode === type.code)
}

export function widgetFieldStates(schema: ModelSchemaDto, type: TypeSchemaDto | undefined, node: ObjectDraft, path: readonly string[] = []) {
  if (!type) return
  const root = schema.designer?.widget
  const widget = path.length === 0 && type.code === root?.code ? root : pageSlotAt(schema, type, path)
  if (!widget?.conditions?.length) return

  const values = new Map<string, string[]>()
  for (const { source } of widget.conditions) {
    if (!values.has(source) && Object.hasOwn(node.properties, source)) {
      values.set(source, selectedValues(node.properties[source]))
    }
  }

  const states = evaluateConditions(widget.conditions, values)
  for (const property of type.properties) {
    const state = states.get(property.code)
    if (state?.visible && (property.isRequired || property.field?.required)) state.required = true
  }
  return states
}

export function hasWidgetValue(node: DraftNode) {
  if (node.kind === 'array') return node.items.length > 0
  return node.kind !== 'text' || String(node.value).trim().length > 0
}
