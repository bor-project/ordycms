import type { DraftNode, ModelSchemaDto, ObjectDraft, TypeSchemaDto } from '../contracts.ts'
import { blueprintIndex } from '../builder/structure.ts'
import { evaluateConditions } from './conditions.ts'

function selectedValues(node: DraftNode): string[] {
  if (node.kind === 'array') return node.items.flatMap(item => item.kind === 'text' ? [String(item.value)] : [])
  if (node.kind === 'boolean' || node.kind === 'text') return [String(node.value)]
  return []
}

export function pageSlots(schema: ModelSchemaDto, type: TypeSchemaDto | undefined, path: readonly string[]) {
  if (!type) return
  const page = schema.designer?.page
  if (!path.length && page?.code === type.code) return page.slots
  return sitePageAt(schema, type, path)?.slots
}

export function instanceFocusPath(schema: ModelSchemaDto, page: string | null, slot: string | null) {
  if (!page) return slot && schema.designer?.page?.slots.some(item => item.code === slot) ? [slot] : undefined
  const placement = schema.designer?.site?.nodes.find(node => node.code === page)
  if (!placement) return
  if (!slot) return [page]
  if (placement.slots?.some(item => item.code === slot)) return [page, slot]
}

export function sitePageAt(schema: ModelSchemaDto, type: TypeSchemaDto | undefined, path: readonly string[]) {
  if (!type || path.length !== 1) return
  return schema.designer?.site?.nodes.find(node => node.code === path[0] && node.typeCode === type.code)
}

export function pageSlotAt(schema: ModelSchemaDto, type: TypeSchemaDto | undefined, path: readonly string[]) {
  if (!type || !path.length || path.length > 2) return
  const { page, site } = schema.designer ?? {}
  const slots = path.length === 1 ? page?.slots : site?.nodes.find(node => node.code === path[0])?.slots
  return slots?.find(slot => slot.code === path.at(-1) && slot.typeCode === type.code)
}

export function widgetFieldStates(schema: ModelSchemaDto, type: TypeSchemaDto | undefined, node: ObjectDraft, path: readonly string[] = []) {
  if (!type || node.instanceRef) return
  const root = schema.designer?.widget
  const widget = schema.designer?.blueprint ? blueprintIndex(schema).get(type.code)
    : path.length === 0 && type.code === root?.code ? root : pageSlotAt(schema, type, path)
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
