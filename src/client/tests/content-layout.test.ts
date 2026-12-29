import assert from 'node:assert/strict'
import { test } from 'node:test'
import type { ContentValueDto, ModelSchemaDto, ObjectDraft, TypeSchemaDto } from '../src/modules/content/contracts.ts'
import type { AreaType, BlockType, Designer, LayoutDto } from '../src/modules/content/designer-contracts.ts'
import { withDraftChanges } from '../src/modules/content/draft.ts'
import {
  canInsert, changePlacement, createBlock, createLayout, duplicateBlock, fitPlacement, formTabs, layoutFromGraph,
  layoutIndex, layoutInput, rootChoices, sameLayout, setSource, sharedRoot, validateLayout,
} from '../src/modules/content/layout/model.ts'
import type { BlockDraft, LayoutDraft } from '../src/modules/content/layout/model.ts'

const article: BlockType = {
  code: 'text', label: 'Текст', group: 'copy', contentType: 'entry', icon: 'T',
  widths: [4, 8], minRows: 1, maxRows: 3, areas: [],
}
const card = { ...article, code: 'card', label: 'Карточка', group: 'tiles', settingsType: 'settings' }
const columns: BlockType = {
  ...article, code: 'columns', label: 'Две колонки', contentType: 'settings', group: 'containers',
  widths: [12], areas: [
    { code: 'main', label: 'Основная', areaType: 'main', width: 8, rows: 1 },
    { code: 'aside', label: 'Боковая', areaType: 'aside', width: 4, rows: 1 },
  ],
}
const root: AreaType = {
  code: 'root', label: 'Корень', mode: 'grid', columns: 12, min: 1, max: 3,
  rules: [{ block: 'columns', min: 1, max: 3 }],
}
const main: AreaType = {
  code: 'main', label: 'Основная', mode: 'grid', columns: 8, min: 1, max: 6,
  rules: [{ block: 'text', min: 0, max: 6 }, { group: 'tiles', min: 0, max: 2 }],
}
const aside: AreaType = {
  code: 'aside', label: 'Боковая', mode: 'grid', columns: 4, min: 0, max: 2,
  rules: [{ block: 'card', min: 0, max: 2 }],
}
const designer: Designer = {
  editors: [{ code: 'short', label: 'Заголовок', key: 'text', kind: 'text' }],
  blocks: [article, card, columns], areas: [root, main, aside],
  types: [
    { code: 'page', label: 'Страница', role: 'document', compositions: ['meta'], children: [], tabs: [
      { label: 'Основное', groups: [{ label: 'Блоки', fields: [{ code: 'body', label: 'Тело', areaType: 'root' }] }] },
    ] },
    { code: 'meta', label: 'Метаданные', role: 'composition', compositions: [], children: [], tabs: [
      { label: 'SEO', groups: [{ label: 'Мета', fields: [{ code: 'name', label: 'Название', editor: 'short' }] }] },
    ] },
    { code: 'entry', label: 'Содержимое', role: 'element', compositions: [], children: [], tabs: [] },
  ],
}
function type(code: string): TypeSchemaDto {
  return { code, id: code, kind: 'object', properties: [], constraints: [], itemTypeId: null, enumeration: null }
}
const property = {
  id: 'key', code: 'name', isRequired: true, typeDefinitionId: 'string',
  constraints: [{ code: 'max_length', argument: { kind: 'integer' as const, value: '80' } }],
}
const schema: ModelSchemaDto = {
  id: '11', version: '2', modelPublicId: 'model', designer, types: [
    { ...type('string'), kind: 'text' }, type('meta'), type(sharedRoot), type('settings'),
    { ...type('page'), properties: [property] }, { ...type('entry'), properties: [property] },
  ],
}

function rename(item: BlockDraft, value: string) {
  const parent = item.content as ObjectDraft
  const name = parent.properties.name
  if (name.kind !== 'text') throw new Error('Expected text input')
  const content = withDraftChanges(parent, { ...parent, properties: { name: withDraftChanges(name, { ...name, value }) } })
  return { ...item, content }
}

function page() {
  const layout = createLayout(schema, 'page')!
  const container = createBlock(schema, columns, root)
  const first = rename(createBlock(schema, article, main), 'Текст')
  const second = rename({ ...createBlock(schema, card, main), width: 4 }, 'Выставки')
  const third = rename(createBlock(schema, card, aside), 'Календарь')
  container.areas[0].blocks.push(first, second)
  container.areas[1].blocks.push(third)
  layout.areas[0].blocks.push(container)
  const index = layoutIndex(layout, designer)
  return {
    layout, index, container, first, second, third,
    containerEntry: index.blocks.get(container.occurrenceId)!,
    textEntry: index.blocks.get(first.occurrenceId)!,
    cardEntry: index.blocks.get(second.occurrenceId)!,
    mainEntry: index.areas.get(container.occurrenceId + ':main')!,
    asideEntry: index.areas.get(container.occurrenceId + ':aside')!,
  }
}

test('document selection excludes elements, compositions and internal types, preserving legacy roots', () => {
  assert.deepEqual(rootChoices(schema), [{ id: 'page', label: 'Страница' }])
  assert.equal(rootChoices({ ...schema, designer: undefined }).length, schema.types.length)
  const tabs = formTabs(schema, 'page')
  assert.deepEqual(tabs.map(tab => tab.label), ['Основное', 'SEO'])
  assert.equal(tabs[1].groups[0].fields[0].label, 'Название')
  assert.deepEqual(createLayout(schema, 'page')?.areas, [{ code: 'body', areaType: 'root', blocks: [] }])
})

test('card moves after existing aside card and preserves content, settings and occurrence IDs', () => {
  const { layout, index, cardEntry, asideEntry, second, third, first } = page()
  const moved = changePlacement(layout, index, cardEntry, asideEntry, 1, second)
  assert.deepEqual(validateLayout(moved, schema), [])
  assert.equal(sameLayout(layout, moved), false)
  const slots = moved.areas[0].blocks[0].areas
  assert.deepEqual(slots[0].blocks, [first])
  assert.deepEqual(slots[1].blocks, [third, second])
  assert.equal(slots[1].blocks[1].content, second.content)
  assert.equal(slots[1].blocks[1].settings, second.settings)
  const again = layoutIndex(moved, designer)
  const target = again.blocks.get(second.occurrenceId)!.parent
  assert.throws(() => changePlacement(moved, again, null, target, 2, duplicateBlock(second)), /уже 2/)
  assert.throws(() => changePlacement(moved, again, again.blocks.get(first.occurrenceId)!, null, 0, first), /минимум 1/)
  const reordered = changePlacement(moved, again, again.blocks.get(second.occurrenceId)!, target, 0, second)
  assert.deepEqual(reordered.areas[0].blocks[0].areas[1].blocks, [second, third])
  assert.equal(layout.areas[0].blocks[0].areas[0].blocks.length, 2)
})

test('drag and keyboard commands select a compatible span without mutating content', () => {
  const { cardEntry, asideEntry, second } = page()
  const wide = { ...cardEntry, item: { ...second, width: 8 } }
  const fitted = fitPlacement(wide, asideEntry)
  assert.equal(fitted.width, 4)
  assert.equal(fitted.content, second.content)
  assert.equal(wide.item.width, 8)
})

test('invalid move, cycle, dimensions and group limit leave original placement untouched', () => {
  const { layout, index, mainEntry, asideEntry, first, second, textEntry, containerEntry, container, cardEntry } = page()
  const original = layoutInput(layout)
  assert.throws(() => changePlacement(layout, index, textEntry, asideEntry, 0, first), /нельзя/)
  assert.throws(() => changePlacement(layout, index, containerEntry, mainEntry, 0, container), /самого/)
  assert.throws(() => changePlacement(layout, index, cardEntry, asideEntry, 0, { ...second, width: 8 }), /Ширина/)
  assert.throws(() => changePlacement(layout, index, cardEntry, mainEntry, 0, { ...second, rows: 4 }), /высоту/)
  assert.throws(() => changePlacement(layout, index, cardEntry, mainEntry, 2, second), /Позиция/)
  const more = changePlacement(layout, index, null, mainEntry, 0, duplicateBlock(second))
  const next = layoutIndex(more, designer)
  assert.match(canInsert(next, next.areas.get(mainEntry.id)!, card), /лимит/)
  assert.deepEqual(layoutInput(layout), original)
})

test('new occurrences share a value until one changes, with code point based length validation', () => {
  const { layout, index, mainEntry, second } = page()
  const copy = duplicateBlock(second)
  const first = changePlacement(layout, index, null, mainEntry, 2, copy)
  const saved = layoutInput(first)!.areas[0].blocks[0].areas[0].blocks
  assert.notEqual(saved[1].occurrenceId, saved[2].occurrenceId)
  assert.equal(saved[2].reuseOccurrenceId, second.occurrenceId)
  const next = layoutIndex(first, designer)
  const entry = next.blocks.get(copy.occurrenceId)!
  const change = (size: number) => changePlacement(first, next, entry, entry.parent, 2, rename(copy, '💡'.repeat(size)))
  assert.deepEqual(validateLayout(change(80), schema), [])
  assert.match(validateLayout(change(81), schema)[0].message, /80/)
  const edited = layoutInput(change(80))!.areas[0].blocks[0].areas[0].blocks
  assert.equal(edited[2].reuseOccurrenceId, undefined)
  assert.equal(edited[1].content.properties?.name.value, 'Выставки')
})

test('a pinned area is version-specific and independent of other local areas of the same type', () => {
  const { layout, index, container, asideEntry } = page()
  const two = changePlacement(layout, index, null, index.areas.get(':body')!, 1, duplicateBlock(container))
  const both = layoutIndex(two, designer)
  const source = { publicId: 'calendar', version: '9007199254740993' }
  const linked = setSource(two, both.areas.get(asideEntry.id)!, source)
  const payload = layoutInput(linked)!.areas[0].blocks
  assert.deepEqual(payload[0].areas[1], { code: 'aside', source, blocks: [] })
  assert.equal(payload[1].areas[1].blocks.length, 1)
  const relinked = setSource(linked, layoutIndex(linked, designer).areas.get(asideEntry.id)!, { ...source, version: '1' })
  assert.equal(sameLayout(linked, relinked), false)
  assert.equal(layoutInput(linked)!.areas[0].blocks[0].areas[1].source!.version, source.version)
})

test('loading shared content once preserves independent placements, reused settings and exact source IDs', () => {
  const values = new Map<string, ContentValueDto>([
    ['1', { id: '1', typeDefinitionId: 'entry', properties: [{ propertyDefinitionId: 'key', code: 'name', valueId: '2' }], items: [], literal: null }],
    ['2', { id: '2', typeDefinitionId: 'string', properties: [], items: [], literal: { kind: 'text', value: 'Выставки' } }],
    ['3', { id: '3', typeDefinitionId: 'settings', properties: [], items: [], literal: null }],
  ])
  const layout: LayoutDto = {
    sharedType: 'aside', name: 'Общая афиша', areas: [{ code: 'root', areaType: 'aside', columns: 4,
      blocks: ['a', 'b'].map(occurrenceId => ({ occurrenceId, block: 'card', width: 4, rows: 1, contentValueId: '1', settingsValueId: '3', areas: [] })),
    }],
  }
  const draft = layoutFromGraph(layout, values, schema)!
  const index = layoutIndex(draft, designer)
  const entry = index.blocks.get('b')!
  const edited = changePlacement(draft, index, entry, entry.parent, 1, rename(entry.item, 'Календарь'))
  const saved = layoutInput(edited)!.areas[0].blocks
  assert.deepEqual(saved[0].content, { reuseValueId: '1' })
  assert.deepEqual(saved[1].settings, { reuseValueId: '3' })
  assert.equal(saved[1].content.properties?.name.value, 'Календарь')
  assert.deepEqual(validateLayout(edited, schema), [])
})

test('a list uses unit spans and a shared area requires a valid name', () => {
  const list = { ...main, mode: 'list' as const, columns: 1 }
  const item = createBlock(schema, card, list)
  assert.deepEqual([item.width, item.rows], [1, 1])
  const shared: LayoutDraft = createLayout(schema, sharedRoot, 'aside')!
  assert.equal(validateLayout(shared, schema)[0].path, 'name')
  assert.equal(validateLayout({ ...shared, name: '  Меню' }, schema)[0].path, 'name')
  assert.deepEqual(validateLayout({ ...shared, name: 'Меню' }, schema), [])
})
