import assert from 'node:assert/strict'
import test from 'node:test'
import type { ModelSchemaDto, ValueKind } from '../src/modules/content/contracts.ts'
import type { Designer, FormType } from '../src/modules/content/designer-contracts.ts'
import type { SchemaCatalogDto, SchemaDraft } from '../src/modules/content/schema/contracts.ts'
import { createArea, createForm, formParts, moveField, moveGroup, previewSchema, reorder, updateType } from '../src/modules/content/schema/designer.ts'
import { fromSchema, newProperty, newRule, newType, schemaDraftEquals, toSchemaTypes, validateSchemaDraft } from '../src/modules/content/schema/model.ts'

const kinds: ValueKind[] = ['text', 'object', 'array']
const catalog: SchemaCatalogDto = {
  kinds: kinds.map(code => ({ code, isScalar: code === 'text' })),
  constraints: [{ code: 'max_length', argumentKind: 'integer', applicableKinds: ['text'] }],
  limits: { maxCodeLength: 128, maxElements: 2048, maxEnumerationItems: 128, maxPatternLength: 4096, maxPropertiesPerType: 128, maxTypes: 128 },
}

function website(): SchemaDraft & { designer: Designer } {
  const text = { ...newType(), code: 'text' }
  const title = { ...newProperty(text.key), code: 'title', isRequired: true, constraints: [{ ...newRule('max_length', 'integer'), value: '80' }] }
  const meta = { ...newProperty(text.key), code: 'description' }
  const page = { ...newType('object'), code: 'page', properties: [title] }
  const news = { ...newType('object'), code: 'news' }
  const seo = { ...newType('object'), code: 'seo', properties: [meta] }
  const element = { ...newType('object'), code: 'widget' }
  const form: FormType = {
    ...createForm(page), label: 'Страница', compositions: ['seo'], children: ['news'],
    tabs: [{ label: 'Основное', groups: [
      { label: 'Шапка', fields: [{ code: 'title', label: 'Заголовок', editor: 'line' }] },
      { label: 'Наполнение', fields: [{ code: 'body', label: 'Блоки страницы', areaType: 'body' }] },
    ] }, { label: 'Ещё', groups: [] }],
  }
  const designer: Designer = {
    types: [
      form,
      { ...createForm(news), compositions: ['seo'] },
      { ...createForm(seo), role: 'composition' },
      { ...createForm(element), role: 'element' },
    ],
    editors: [{ code: 'line', label: 'Строка', kind: 'text', key: 'text' }],
    areas: [
      { ...createArea('body', 'Страница', 'grid'), rules: [{ block: 'columns', min: 0, max: 1 }] },
      { ...createArea('main', 'Основная', 'grid'), min: 1, max: 6, rules: [{ group: 'Виджеты', min: 0, max: 6 }] },
      { ...createArea('sidebar', 'Боковая', 'grid'), max: 2, rules: [{ block: 'card', min: 0, max: 2 }] },
    ],
    blocks: [
      { code: 'columns', label: 'Две колонки', group: 'Контейнеры', icon: '◫', contentType: 'widget',
        widths: [12], minRows: 1, maxRows: 1, columns: 12, areas: [
          { code: 'main', label: 'Основная', areaType: 'main', width: 8, rows: 1 },
          { code: 'aside', label: 'Боковая', areaType: 'sidebar', width: 4, rows: 1 },
        ] },
      ...['card', 'text'].map(code => ({ code, label: code, group: 'Виджеты', icon: 'T', contentType: 'widget',
        widths: [4, 8, 12], minRows: 1, maxRows: 2, areas: [] })),
    ],
  }
  return { code: 'website', types: [text, page, news, seo, element], designer }
}

test('GET hides the internal area type and separates fields inherited from compositions before POST', () => {
  const draft = website()
  const response: ModelSchemaDto = previewSchema(draft, catalog)
  const shared = { ...response.types[2], id: '122', code: 'ordy_shared_area', properties: [] }
  response.types.push(shared)
  assert.deepEqual(response.types[1].properties.map(item => item.code), ['title', 'description'])
  assert.deepEqual(response.types[2].properties.map(item => item.code), ['description'])
  const restored = fromSchema(response, draft.code)
  assert.deepEqual(validateSchemaDraft(restored, catalog, true), [])
  assert.equal(schemaDraftEquals(restored, draft), true)
  const request = toSchemaTypes(restored)
  assert.deepEqual(request[1].properties?.map(item => item.code), ['title'])
  assert.deepEqual(request[1].properties?.[0].constraints, [{ code: 'max_length', value: '80' }])
  assert.equal(request.some(type => type.code === shared.code), false)
})

test('drag and numeric position moves keep property bindings and area layout unchanged', () => {
  const before = website()
  const [form] = before.designer.types
  const moved = moveGroup(form, 0, 1, 1, 0)
  const result = moveField(moved, { tab: 0, group: 0, field: 0 }, { tab: 1, group: 0, field: 1 })
  assert.deepEqual(result.tabs[1].groups[0].fields.map(field => field.code), ['body', 'title'])
  assert.equal(form.tabs[0].groups[0].fields[0].code, 'title')
  const after = { ...before, designer: { ...before.designer, types: before.designer.types.toSpliced(0, 1, result) } }
  assert.equal(schemaDraftEquals(before, after), false)
  assert.deepEqual(validateSchemaDraft(after, catalog), [])
  assert.deepEqual(toSchemaTypes(before), toSchemaTypes(after))
  assert.deepEqual(before.designer.blocks, after.designer.blocks)
  assert.deepEqual(reorder(result.tabs, 1, 0).map(tab => tab.label), ['Ещё', 'Основное'])
})

test('compositions reject duplicate field codes and cycles without recursing forever', () => {
  const draft = website()
  const [page, , seo] = draft.designer.types
  const title = page.tabs[0].groups[0].fields[0]
  title.code = 'description'
  assert.ok(validateSchemaDraft(draft, catalog).some(issue => issue.message.includes('уже используется')))
  title.code = 'title'
  seo.compositions.push('seo')
  assert.ok(validateSchemaDraft(draft, catalog).some(issue => issue.message.includes('циклическую')))
  assert.equal(formParts(draft.designer, page).length, 2)
})

test('renaming a composed type or nested element keeps its references intact', () => {
  const draft = website()
  const renamed = updateType(draft, { ...draft.types[3], code: 'metadata' }, draft.designer.types[2])
  assert.deepEqual(renamed.designer!.types[0].compositions, ['metadata'])
  assert.deepEqual(renamed.designer!.types[1].compositions, ['metadata'])
  const result = updateType(renamed, { ...draft.types[4], code: 'card_content' }, draft.designer.types[3])
  assert.ok(result.designer!.blocks.every(item => item.contentType === 'card_content'))
  assert.deepEqual(validateSchemaDraft(result, catalog), [])
})

test('several placements share one area definition but retain independent codes and sizes', () => {
  const draft = website()
  const { blocks, areas, types } = draft.designer
  blocks[0].areas.push({ ...blocks[0].areas[1], code: 'footer', width: 12, rows: 2 })
  types[1].tabs[0].groups[0].fields.push({ code: 'menu', label: 'Меню', areaType: 'sidebar' })
  assert.deepEqual(validateSchemaDraft(draft, catalog), [])
  assert.equal(areas.length, 3)
  assert.deepEqual(blocks[0].areas.map(slot => slot.width), [8, 4, 12])
  blocks[0].areas[2].width = 13
  assert.ok(validateSchemaDraft(draft, catalog).some(issue => issue.message.includes('размер области')))
  blocks[0].areas[2].width = 12
  areas[2].rules[0].min = 3
  assert.ok(validateSchemaDraft(draft, catalog).some(issue => issue.message.includes('по видам блоков')))
  areas[2].rules = []
  assert.ok(validateSchemaDraft(draft, catalog).some(issue => issue.message.includes('хотя бы один вид блока')))
})

test('lists permit heterogeneous blocks regardless of their grid widths and editor changes create a new design', () => {
  const draft = website()
  const changed = structuredClone(draft)
  changed.designer.editors[0].key = 'multiline'
  assert.equal(schemaDraftEquals(draft, changed), false)
  changed.designer.areas[1].mode = 'list'
  changed.designer.areas[1].columns = 1
  assert.deepEqual(validateSchemaDraft(changed, catalog), [])
  changed.designer.areas[1].mode = 'grid'
  assert.ok(validateSchemaDraft(changed, catalog).some(issue => issue.message.includes('шириной')))
})
