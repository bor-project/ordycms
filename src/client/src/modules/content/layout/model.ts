import type { ContentValueDto, DraftIssue, DraftNode, ModelSchemaDto } from '../contracts.ts'
import type {
  AreaDto, AreaInput, AreaSource, AreaType, BlockInput, BlockType, Designer, FormField, FormTab,
  LayoutDto, LayoutInput,
} from '../designer-contracts.ts'
import { createDraft, draftEquals, draftFromGraph, toValueInput, validateDraft } from '../draft.ts'

export const sharedRoot = 'ordy_shared_area'
export const areaDepthLimit = 12

export interface LayoutDraft {
  areas: AreaDraft[]
  name?: string
  sharedType?: string
}
export interface AreaDraft {
  code: string
  areaType: string
  blocks: BlockDraft[]
  source?: AreaSource
}
export interface BlockDraft {
  occurrenceId: string
  block: string
  width: number
  rows: number
  content: DraftNode
  settings?: DraftNode
  areas: AreaDraft[]
}

export function rootChoices(schema: ModelSchemaDto) {
  const designer = schema.designer
  if (!designer) return schema.types.map(type => ({ id: type.id, label: type.code }))
  const root = designer.site ?? designer.page
  if (root) return [{ id: typeByCode(schema, root.code).id, label: root.name }]
  return designer.types.filter(type => type.role === 'document' || type.code === designer.widget?.code).map(type => ({
    id: typeByCode(schema, type.code).id, label: type.label,
  }))
}

function typeByCode(schema: ModelSchemaDto, code: string) {
  const type = schema.types.find(type => type.code === code)
  if (!type) throw new Error(`Тип «${code}» отсутствует. Проверьте версию схемы.`)
  return type
}

export function formTabs(schema: ModelSchemaDto, typeId: string): FormTab[] {
  const type = schema.types.find(type => type.id === typeId)
  const designer = schema.designer
  const form = designer?.types.find(item => item.code === type?.code)
  if (!type || !designer || !form) return []
  const tabs: FormTab[] = []
  const fields = new Set<string>()
  const seen = new Set<string>()
  function merge(code: string) {
    if (seen.has(code)) return
    seen.add(code)
    const source = designer?.types.find(item => item.code === code)
    if (!source) return
    for (const entry of source.tabs) {
      let tab = tabs.find(item => item.label === entry.label)
      if (!tab) {
        tab = { label: entry.label, groups: [] }
        tabs.push(tab)
      }
      for (const group of entry.groups) {
        let target = tab.groups.find(item => item.label === group.label)
        if (!target) {
          target = { label: group.label, fields: [] }
          tab.groups.push(target)
        }
        for (const field of group.fields) {
          if (fields.has(field.code)) continue
          fields.add(field.code)
          target.fields.push(field)
        }
      }
    }
    source.compositions.forEach(merge)
  }
  merge(form.code)
  const rest = type.properties.filter(item => !fields.has(item.code)).map(({ code }) => ({ code, label: code }))
  if (rest.length) {
    if (!tabs.length) tabs.push({ label: 'Основное', groups: [] })
    tabs[0].groups.push({ label: form.label, fields: rest })
  }
  return tabs
}

export function createMaterialDraft(schema: ModelSchemaDto, choice: string) {
  const designer = schema.designer
  const root = designer?.site ?? designer?.page ?? designer?.widget
  const area = !root && choice.startsWith('area:') ? choice.slice(5) : undefined
  const code = root?.code ?? (area ? sharedRoot : undefined)
  const typeId = code ? typeByCode(schema, code).id : choice
  if (!typeId) return null
  return { draft: createDraft(schema, typeId), layout: createLayout(schema, typeId, area) }
}

export function createLayout(schema: ModelSchemaDto, typeId: string, sharedType?: string): LayoutDraft | null {
  if (sharedType) return { sharedType, name: '', areas: [{ code: 'root', areaType: sharedType, blocks: [] }] }
  const code = schema.types.find(type => type.id === typeId)?.code
  const form = schema.designer?.types.find(type => type.code === code)
  const fields = form?.tabs.flatMap(tab => tab.groups.flatMap(group => group.fields)) ?? []
  const areas = fields.flatMap(field => field.areaType ? [{ code: field.code, areaType: field.areaType, blocks: [] }] : [])
  return areas.length ? { areas } : null
}

export function layoutFromGraph(layout: LayoutDto | null | undefined, values: ReadonlyMap<string, ContentValueDto>, schema: ModelSchemaDto): LayoutDraft | null {
  if (!layout) return null
  const cache = new Map<string, DraftNode>()
  function read(id: string) {
    const node = cache.get(id) ?? draftFromGraph(id, values, schema)
    cache.set(id, node)
    return node
  }
  function load(area: AreaDto): AreaDraft {
    return {
      code: area.code, areaType: area.areaType, source: area.source ?? undefined,
      blocks: area.blocks.map(item => ({
        occurrenceId: item.occurrenceId, block: item.block, width: item.width, rows: item.rows,
        content: read(item.contentValueId), settings: item.settingsValueId ? read(item.settingsValueId) : undefined,
        areas: item.areas.map(load),
      })),
    }
  }
  return { name: layout.name ?? undefined, sharedType: layout.sharedType ?? undefined, areas: layout.areas.map(load) }
}

export function layoutInput(layout: LayoutDraft | null): LayoutInput | undefined {
  if (!layout) return undefined
  const occurrences = new Map<DraftNode, string>()
  function serializeBlock(item: BlockDraft): BlockInput {
    const reuseOccurrenceId = occurrences.get(item.content)
    const content = reuseOccurrenceId ? { properties: {} } : toValueInput(item.content)
    if (!content.reuseValueId && !reuseOccurrenceId) occurrences.set(item.content, item.occurrenceId)
    return {
      occurrenceId: item.occurrenceId, block: item.block, width: item.width, rows: item.rows, reuseOccurrenceId,
      content, settings: item.settings && toValueInput(item.settings), areas: item.areas.map(serializeArea),
    }
  }
  function serializeArea(item: AreaDraft): AreaInput {
    return { code: item.code, blocks: item.blocks.map(serializeBlock), source: item.source }
  }
  return { name: layout.name, sharedType: layout.sharedType, areas: layout.areas.map(serializeArea) }
}

export function sameLayout(a: LayoutDraft | null, b: LayoutDraft | null): boolean {
  if (a === b) return true
  if (!a || !b || a.name !== b.name || a.sharedType !== b.sharedType) return false
  function equal(left: AreaDraft[], right: AreaDraft[]): boolean {
    return left === right || (left.length === right.length && left.every((area, index) => {
      const other = right[index]
      if (area === other) return true
      return area.code === other.code && area.source?.publicId === other.source?.publicId && area.source?.version === other.source?.version
        && area.blocks.length === other.blocks.length && area.blocks.every((item, position) => {
          const next = other.blocks[position]
          return item === next || (item.occurrenceId === next.occurrenceId && item.width === next.width && item.rows === next.rows
            && item.block === next.block && draftEquals(item.content, next.content)
            && (item.settings && next.settings ? draftEquals(item.settings, next.settings) : item.settings === next.settings)
            && equal(item.areas, next.areas))
        })
    }))
  }
  return equal(a.areas, b.areas)
}

export function widths(definition: BlockType, area: AreaType) {
  return area.mode === 'list' ? [1] : definition.widths.filter(width => width <= area.columns).sort((a, b) => a - b)
}

function nextId() {
  const bytes = crypto.getRandomValues(new Uint8Array(16))
  return Array.from(bytes, value => value.toString(16).padStart(2, '0')).join('')
}

export function createBlock(schema: ModelSchemaDto, definition: BlockType, area: AreaType): BlockDraft {
  const width = widths(definition, area).at(-1)
  if (!width) throw new Error('Блок не помещается. Выберите более широкую область.')
  return {
    occurrenceId: nextId(), block: definition.code, width, rows: area.mode === 'list' ? 1 : definition.minRows,
    content: createDraft(schema, typeByCode(schema, definition.contentType).id),
    settings: definition.settingsType ? createDraft(schema, typeByCode(schema, definition.settingsType).id) : undefined,
    areas: definition.areas.map(slot => ({ code: slot.code, areaType: slot.areaType, blocks: [] })),
  }
}

export function duplicateBlock(item: BlockDraft): BlockDraft {
  return {
    ...item, occurrenceId: nextId(),
    areas: item.areas.map(area => ({ ...area, blocks: area.blocks.map(duplicateBlock) })),
  }
}

export function blockTitle(item: BlockDraft, fallback: string) {
  if (item.content.kind !== 'object') return fallback
  const first = Object.values(item.content.properties).find(child => child.kind === 'text' && String(child.value).trim())
  return first?.kind === 'text' ? String(first.value).trim().slice(0, 100) : fallback
}

export interface AreaEntry {
  id: string
  area: AreaDraft
  definition: AreaType
  label: string
  path: string
  ancestors: string[]
}
export interface BlockEntry {
  item: BlockDraft
  parent: AreaEntry
  definition: BlockType
  index: number
}
export interface LayoutIndex {
  designer: Designer
  areas: Map<string, AreaEntry>
  blocks: Map<string, BlockEntry>
}

export function layoutIndex(layout: LayoutDraft, designer: Designer, fields: FormField[] = []): LayoutIndex {
  const areas = new Map<string, AreaEntry>()
  const blocks = new Map<string, BlockEntry>()
  function visit(area: AreaDraft, ancestors: string[], path: string, label?: string) {
    const id = `${ancestors.at(-1) ?? ''}:${area.code}`
    const definition = designer.areas.find(type => type.code === area.areaType)
    if (!definition || ancestors.length >= areaDepthLimit) throw new Error('Не удалось открыть область. Проверьте схему материала.')
    const name = label ?? definition.label
    const parent = { id, area, definition, label: name, path: path + name, ancestors }
    areas.set(id, parent)
    area.blocks.forEach((item, index) => {
      const type = designer.blocks.find(block => block.code === item.block)
      if (!type || blocks.has(item.occurrenceId)) throw new Error('Не удалось открыть блок. Проверьте схему материала.')
      blocks.set(item.occurrenceId, { item, parent, definition: type, index })
      const branch = `${parent.path} / ${blockTitle(item, type.label)} №${index + 1} / `
      for (const child of item.areas) {
        visit(child, [...ancestors, item.occurrenceId], branch, type.areas.find(slot => slot.code === child.code)?.label)
      }
    })
  }
  layout.areas.forEach(area => visit(area, [], '', fields.find(field => field.code === area.code)?.label))
  return { areas, blocks, designer }
}

function ruleMatches(rule: AreaType['rules'][number], block: BlockType) {
  return rule.block === block.code || rule.group === block.group
}

function countBlocks(area: AreaEntry, index: LayoutIndex, rule: AreaType['rules'][number]) {
  return area.area.blocks.filter(item => ruleMatches(rule, index.blocks.get(item.occurrenceId)!.definition)).length
}

export function canInsert(index: LayoutIndex, target: AreaEntry, block: BlockType) {
  const { definition: type, area, label, ancestors } = target
  if (area.source) return 'Общая область доступна только для просмотра. Откройте её отдельно.'
  if (ancestors.length + 1 >= areaDepthLimit && block.areas.length) return 'Достигнут предел вложенности. Выберите область выше.'
  const matches = type.rules.filter(rule => ruleMatches(rule, block))
  if (!matches.length) return `Для «${label}» нельзя выбрать «${block.label}». Выберите другую область.`
  if (area.blocks.length >= type.max) return `В «${label}» уже ${type.max} блоков. Удалите лишний или выберите другую область.`
  if (matches.some(rule => countBlocks(target, index, rule) >= rule.max)) return `В «${label}» достигнут лимит для «${block.label}». Выберите другую область.`
  if (!widths(block, type).length) return 'Блок не помещается. Выберите более широкую область.'
  return ''
}

export function canRemove(index: LayoutIndex, entry: BlockEntry) {
  const { parent, definition } = entry
  if (parent.area.blocks.length <= parent.definition.min) return `В «${parent.label}» должно остаться минимум ${parent.definition.min} блоков. Сначала добавьте другой блок.`
  if (parent.definition.rules.some(rule => ruleMatches(rule, definition) && countBlocks(parent, index, rule) <= rule.min)) {
    return `Блок «${definition.label}» обязателен для «${parent.label}». Сначала добавьте другой такой блок.`
  }
  return ''
}

export function fitPlacement(entry: BlockEntry, target: AreaEntry): BlockDraft {
  if (entry.parent === target) return entry.item
  const options = widths(entry.definition, target.definition)
  const width = options.includes(entry.item.width) ? entry.item.width : options.at(-1) ?? entry.item.width
  const rows = target.definition.mode === 'list' ? 1 : Math.max(entry.definition.minRows, entry.item.rows)
  if (width === entry.item.width && rows === entry.item.rows) return entry.item
  return { ...entry.item, width, rows }
}

function sizeError(area: AreaType, block: BlockType, item: BlockDraft) {
  const [min, max] = area.mode === 'list' ? [1, 1] : [block.minRows, block.maxRows]
  if (!widths(block, area).includes(item.width)) return 'Ширина блока не подходит для этой области. Измените ширину.'
  if (!Number.isInteger(item.rows) || item.rows < min || item.rows > max) return `Выберите высоту от ${min} до ${max} строк.`
  return ''
}

function depth(item: BlockDraft): number {
  return item.areas.length === 0 ? 0 : 1 + Math.max(0, ...item.areas.flatMap(child => child.blocks.map(depth)))
}

export function canMove(index: LayoutIndex, entry: BlockEntry, target: AreaEntry) {
  if (entry.parent === target) return ''
  if (target.ancestors.includes(entry.item.occurrenceId)) return 'Нельзя переместить блок внутрь него самого. Выберите другую область.'
  if (depth(entry.item) + target.ancestors.length >= areaDepthLimit) return 'Достигнут предел вложенности. Выберите область выше.'
  return canRemove(index, entry) || canInsert(index, target, entry.definition)
}

function rewrite(layout: LayoutDraft, edit: (area: AreaDraft, items: BlockDraft[]) => AreaDraft): LayoutDraft {
  function visit(area: AreaDraft): AreaDraft {
    const children = area.blocks.map(item => {
      const areas = item.areas.map(visit)
      return areas.every((slot, index) => slot === item.areas[index]) ? item : { ...item, areas }
    })
    const blocks = children.every((item, index) => item === area.blocks[index]) ? area.blocks : children
    return edit(area, blocks)
  }
  return { ...layout, areas: layout.areas.map(visit) }
}

export function setSource(layout: LayoutDraft, entry: AreaEntry, source?: AreaSource): LayoutDraft {
  return rewrite(layout, (area, blocks) => {
    if (area === entry.area) return { ...area, blocks: [], source }
    return area.blocks === blocks ? area : { ...area, blocks }
  })
}

export function changePlacement(
  layout: LayoutDraft, index: LayoutIndex, from: BlockEntry | null, target: AreaEntry | null,
  position: number, item: BlockDraft,
): LayoutDraft {
  if (from && from.item.occurrenceId !== item.occurrenceId) throw new Error('Выберите блок ещё раз.')
  const definition = from?.definition ?? index.designer.blocks.find(type => type.code === item.block)
  if (!definition || (!from && index.blocks.has(item.occurrenceId))) throw new Error('Не удалось добавить блок. Выберите его ещё раз.')
  if (!from && target) {
    const error = canInsert(index, target, definition)
    if (error) throw new Error(error)
  }
  if (from && target) {
    const error = canMove(index, from, target)
    if (error) throw new Error(error)
  } else if (from) {
    const error = canRemove(index, from)
    if (error) throw new Error(error)
  }
  if (target) {
    const error = sizeError(target.definition, definition, item)
    if (error) throw new Error(error)
  }
  if (target && (position < 0 || !Number.isInteger(position) || position > target.area.blocks.length - (from?.parent === target ? 1 : 0))) {
    throw new Error('Позиция недоступна. Выберите место внутри области.')
  }
  return rewrite(layout, (area, children) => {
    const next = area === from?.parent.area ? children.filter(child => child.occurrenceId !== item.occurrenceId) : children
    if (area === target?.area) return { ...area, blocks: next.toSpliced(position, 0, item) }
    return next === area.blocks ? area : { ...area, blocks: next }
  })
}

export function validateLayout(layout: LayoutDraft | null, schema: ModelSchemaDto): DraftIssue[] {
  const designer = schema.designer
  if (!layout || !designer) return []
  const issues: DraftIssue[] = []
  if (layout.sharedType) {
    if (!layout.name?.trim()) issues.push({ path: 'name', message: 'Укажите название общей области.' })
    else if (layout.name.trim() !== layout.name || Array.from(layout.name).length > 160) {
      issues.push({ path: 'name', message: 'Укажите до 160 символов без пробелов в начале и конце.' })
    }
  }
  const index = layoutIndex(layout, designer)
  for (const { id, definition, area, label } of index.areas.values()) {
    if (area.source) continue
    const count = area.blocks.length
    if (count < definition.min || count > definition.max) {
      issues.push({ path: id, message: `Для «${label}» нужно от ${definition.min} до ${definition.max} блоков. Сейчас ${count}.` })
    }
    for (const rule of definition.rules) {
      const actual = countBlocks(index.areas.get(id)!, index, rule)
      if (actual < rule.min || actual > rule.max) {
        const name = rule.group ?? designer.blocks.find(block => block.code === rule.block)?.label
        issues.push({ path: id, message: `Для «${name}» нужно от ${rule.min} до ${rule.max} блоков. Сейчас ${actual}.` })
      }
    }
  }
  for (const { item, definition, parent } of index.blocks.values()) {
    const error = sizeError(parent.definition, definition, item)
    if (error) issues.push({ path: item.occurrenceId, message: error })
    if (!parent.definition.rules.some(rule => ruleMatches(rule, definition))) {
      issues.push({ path: item.occurrenceId, message: `Выберите другую область для «${definition.label}».` })
    }
    for (const node of [item.content, item.settings]) {
      if (!node) continue
      const first = validateDraft(node, schema)[0]
      if (first) issues.push({ path: item.occurrenceId, message: `${definition.label} · ${first.message}` })
    }
  }
  return issues
}
