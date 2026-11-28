import assert from 'node:assert/strict'
import test from 'node:test'
import { createDraft, draftEquals, draftFromGraph, getReplacements, toValueInput, validateDraft, withDraftChanges } from '../src/modules/content/draft.ts'
import { compareExactNumbers, isExactMultiple, isInt64, isSupportedDecimal } from '../src/modules/content/numeric.ts'
import type { ContentValueDto, DraftNode, ModelSchemaDto, ObjectDraft, ScalarDraft, TypeSchemaDto } from '../src/modules/content/contracts.ts'

const textId = '9007199254741001'
const widgetId = '9007199254741002'
const pageId = '9007199254741003'
const arrayId = '9007199254741004'
const integerId = '9007199254741005'
const decimalId = '9007199254741006'
const booleanId = '9007199254741007'
const timestampId = '9007199254741008'
const recursiveId = '9007199254741009'

function type(id: string, code: string, kind: TypeSchemaDto['kind']): TypeSchemaDto {
  return { id, code, kind, properties: [], itemTypeId: null, constraints: [], enumeration: null }
}

function schema(): ModelSchemaDto {
  const text = type(textId, 'text', 'text')
  const widget = type(widgetId, 'widget', 'object')
  widget.properties = [
    { id: '11', code: 'title', typeDefinitionId: textId, isRequired: true, constraints: [] },
    { id: '12', code: 'description', typeDefinitionId: textId, isRequired: false, constraints: [] },
  ]
  const page = type(pageId, 'page', 'object')
  page.properties = [
    { id: '13', code: 'widget', typeDefinitionId: widgetId, isRequired: true, constraints: [] },
    { id: '14', code: 'footer', typeDefinitionId: textId, isRequired: true, constraints: [] },
    { id: '15', code: 'constructor', typeDefinitionId: textId, isRequired: false, constraints: [] },
  ]
  const array = type(arrayId, 'tags', 'array')
  array.itemTypeId = textId
  const recursive = type(recursiveId, 'recursive', 'object')
  recursive.properties = [{ id: '16', code: 'child', typeDefinitionId: recursiveId, isRequired: false, constraints: [] }]
  return { id: '1', modelPublicId: '00000000-0000-0000-0000-000000000001', version: '1', types: [text, widget, page, array, type(integerId, 'integer', 'integer'), type(decimalId, 'decimal', 'decimal'), type(booleanId, 'boolean', 'boolean'), type(timestampId, 'timestamp', 'timestamp'), recursive] }
}

function values(): Map<string, ContentValueDto> {
  return new Map([
    ['1000', { id: '1000', typeDefinitionId: pageId, literal: null, properties: [{ propertyDefinitionId: '13', code: 'widget', valueId: '2000' }, { propertyDefinitionId: '14', code: 'footer', valueId: '5000' }], items: [] }],
    ['2000', { id: '2000', typeDefinitionId: widgetId, literal: null, properties: [{ propertyDefinitionId: '11', code: 'title', valueId: '3000' }, { propertyDefinitionId: '12', code: 'description', valueId: '4000' }], items: [] }],
    ['3000', { id: '3000', typeDefinitionId: textId, literal: { kind: 'text', value: 'Title' }, properties: [], items: [] }],
    ['4000', { id: '4000', typeDefinitionId: textId, literal: { kind: 'text', value: 'Description' }, properties: [], items: [] }],
    ['5000', { id: '5000', typeDefinitionId: textId, literal: { kind: 'text', value: 'Footer' }, properties: [], items: [] }],
  ])
}

function updateWidget(original: ObjectDraft, title: string, description: string): ObjectDraft {
  const widget = original.properties.widget as ObjectDraft
  const nextWidget = withDraftChanges(widget, { ...widget, properties: {
    title: withDraftChanges(widget.properties.title as ScalarDraft, { ...widget.properties.title as ScalarDraft, value: title }),
    description: withDraftChanges(widget.properties.description as ScalarDraft, { ...widget.properties.description as ScalarDraft, value: description }),
  } })
  return withDraftChanges(original, { ...original, properties: { ...original.properties, widget: nextWidget } })
}

test('exact numeric comparison preserves Int64 boundaries and decimal precision', () => {
  assert.equal(isInt64('9223372036854775807'), true)
  assert.equal(isInt64('-9223372036854775808'), true)
  assert.equal(isInt64('9223372036854775808'), false)
  assert.equal(isInt64('-9223372036854775809'), false)
  assert.equal(isInt64('1.0e3'), true)
  assert.equal(isInt64('1.01'), false)
  assert.equal(compareExactNumbers('9007199254740993', '9007199254740992'), 1)
  assert.equal(compareExactNumbers('-9007199254740993', '-9007199254740992'), -1)
  assert.equal(compareExactNumbers('1.00', '1e0'), 0)
  assert.equal(compareExactNumbers('1e2147483647', '9e2147483646'), 1)
  assert.equal(isSupportedDecimal('79228162514264337593543950335'), true)
  assert.equal(isSupportedDecimal('79228162514264337593543950336'), false)
  assert.equal(isSupportedDecimal('9007199254740993.25'), true)
  assert.equal(isSupportedDecimal('0.00000000000000000000000000001'), false)
  assert.equal(isExactMultiple('0.3', '0.1'), true)
  assert.equal(isExactMultiple('0.3', '0.2'), false)
  assert.equal(isExactMultiple('15', '2.5'), true)
})

test('required defaults stay finite and optional recursive properties remain absent', () => {
  const model = schema()
  const draft = createDraft(model, pageId) as ObjectDraft
  assert.equal(Object.hasOwn(draft.properties, 'constructor'), false)
  assert.deepEqual(createDraft(model, recursiveId), { typeId: recursiveId, kind: 'object', properties: {} })
  const recursive = model.types.find(item => item.id === recursiveId)!
  recursive.properties[0].isRequired = true
  assert.throws(() => createDraft(model, recursiveId), /глубина/)
})

test('loading a DAG shares canonical nodes without confusing aliases with cycles', () => {
  const graph = values()
  graph.get('2000')!.properties[1].valueId = '3000'
  const draft = draftFromGraph('1000', graph, schema()) as ObjectDraft
  const widget = draft.properties.widget as ObjectDraft
  assert.equal(widget.properties.title, widget.properties.description)
  assert.deepEqual(toValueInput(draft), { reuseValueId: '1000' })
  const cycle = new Map<string, ContentValueDto>([['1', { id: '1', typeDefinitionId: recursiveId, literal: null, properties: [{ propertyDefinitionId: '16', code: 'child', valueId: '1' }], items: [] }]])
  assert.throws(() => draftFromGraph('1', cycle, schema()), /циклическая/)
  graph.delete('3000')
  assert.throws(() => draftFromGraph('1000', graph, schema()), /Не найдена/)
})

test('two leaf edits produce disjoint replacements and keep sibling identifiers', () => {
  const original = draftFromGraph('1000', values(), schema()) as ObjectDraft
  const edited = updateWidget(original, 'Changed', 'Changed description')
  assert.deepEqual(getReplacements(original, edited), [
    { path: '/widget/title', value: { value: 'Changed' } },
    { path: '/widget/description', value: { value: 'Changed description' } },
  ])
  assert.deepEqual(toValueInput(edited), { properties: {
    widget: { properties: { title: { value: 'Changed' }, description: { value: 'Changed description' } } },
    footer: { reuseValueId: '5000' },
  } })
  assert.equal((original.properties.widget as ObjectDraft).properties.title.kind, 'text')
  assert.equal(((original.properties.widget as ObjectDraft).properties.title as ScalarDraft).value, 'Title')
})

test('undoing changes restores a reused root and numeric-equivalent input is clean', () => {
  const original = draftFromGraph('1000', values(), schema()) as ObjectDraft
  const changed = updateWidget(original, 'Changed', 'Description')
  const restored = updateWidget(changed, 'Title', 'Description')
  assert.equal(draftEquals(original, restored), true)
  assert.deepEqual(getReplacements(original, restored), [])
  assert.deepEqual(toValueInput(restored), { reuseValueId: '1000' })
  const integer: DraftNode = { typeId: integerId, kind: 'integer', value: '1', sourceId: '80' }
  const equivalent = withDraftChanges(integer, { ...integer, value: '1.0' })
  assert.deepEqual(getReplacements(integer, equivalent), [])
  assert.equal(draftEquals(integer, withDraftChanges(integer, { ...integer, value: '' })), false)
})

test('structural property changes replace their parent and preserve unchanged branches', () => {
  const original = draftFromGraph('1000', values(), schema()) as ObjectDraft
  const constructor = createDraft(schema(), textId) as ScalarDraft
  const edited = withDraftChanges(original, { ...original, properties: { ...original.properties, constructor: { ...constructor, value: 'Constructor' } } })
  assert.deepEqual(getReplacements(original, edited), [{ path: '', value: { properties: {
    widget: { reuseValueId: '2000' }, footer: { reuseValueId: '5000' }, constructor: { value: 'Constructor' },
  } } }])
  assert.equal(validateDraft(edited, schema()).length, 0)
})

test('array reorder and removal replace the array using existing child references', () => {
  const one: ScalarDraft = { kind: 'text', typeId: textId, value: 'One', sourceId: '1' }
  const two: ScalarDraft = { kind: 'text', typeId: textId, value: 'Two', sourceId: '2' }
  const original: DraftNode = { kind: 'array', typeId: arrayId, items: [one, two], sourceId: '3' }
  const reordered = withDraftChanges(original, { ...original, items: [two, one] })
  assert.deepEqual(getReplacements(original, reordered), [{ path: '', value: { items: [{ reuseValueId: '2' }, { reuseValueId: '1' }] } }])
  const removed = withDraftChanges(original, { ...original, items: [one] })
  assert.deepEqual(getReplacements(original, removed), [{ path: '', value: { items: [{ reuseValueId: '1' }] } }])
})

test('client validation applies exact type and property constraints with Unicode lengths', () => {
  const model = schema()
  const integer = model.types.find(item => item.id === integerId)!
  integer.constraints = [
    { code: 'maximum', argument: { kind: 'decimal', value: '9007199254740992' } },
    { code: 'multiple_of', argument: { kind: 'decimal', value: '2' } },
  ]
  assert.equal(validateDraft({ kind: 'integer', typeId: integerId, value: '9007199254740993' }, model).length, 2)
  const page = model.types.find(item => item.id === pageId)!
  page.properties.find(property => property.code === 'footer')!.constraints = [{ code: 'min_length', argument: { kind: 'integer', value: '2' } }]
  const text = model.types.find(item => item.id === textId)!
  text.constraints = [{ code: 'pattern', argument: { kind: 'text', value: '^[[:alpha:]]+$' } }]
  const draft = createDraft(model, pageId) as ObjectDraft
  const footer = withDraftChanges(draft.properties.footer as ScalarDraft, { ...draft.properties.footer as ScalarDraft, value: '😀' })
  const result = withDraftChanges(draft, { ...draft, properties: { ...draft.properties, footer } })
  assert.deepEqual(validateDraft(result, model), [{ path: '/footer', message: 'Минимум символов: 2.' }])
})

test('boolean enumeration retains native false and numeric enum uses exact equality', () => {
  const model = schema()
  model.types.find(item => item.id === booleanId)!.enumeration = [{ kind: 'boolean', value: false }, { kind: 'boolean', value: true }]
  assert.deepEqual(validateDraft({ typeId: booleanId, kind: 'boolean', value: false }, model), [])
  assert.notEqual(validateDraft({ typeId: booleanId, kind: 'boolean', value: 'false' }, model).length, 0)
  model.types.find(item => item.id === decimalId)!.enumeration = [{ kind: 'decimal', value: '1.00' }]
  assert.deepEqual(validateDraft({ typeId: decimalId, kind: 'decimal', value: '1' }, model), [])
})

test('timestamps compare UTC microseconds without discarding precision', () => {
  const a: DraftNode = { typeId: timestampId, kind: 'timestamp', value: '2026-11-28T12:00:00.1234560Z' }
  const b: DraftNode = { typeId: timestampId, kind: 'timestamp', value: '2026-11-28T15:00:00.123456+03:00' }
  assert.equal(draftEquals(a, b), true)
  assert.equal(draftEquals(a, { ...a, value: '2026-11-28T12:00:00.123457Z' }), false)
  assert.equal(validateDraft({ ...a, value: '2026-02-30T12:00:00Z' }, schema()).length, 1)
  assert.equal(validateDraft({ ...a, value: '2026-11-28T12:00:00.1234567Z' }, schema()).length, 1)
  assert.equal(validateDraft({ ...a, value: '2026-11-28T24:00:00Z' }, schema()).length, 1)
  assert.equal(validateDraft({ ...a, value: '2026-11-28T12:00:00+14:01' }, schema()).length, 1)
  assert.equal(validateDraft({ ...a, value: '0001-01-01T00:00:00Z' }, schema()).length, 1)
})

function aliasSchema(): ModelSchemaDto {
  const model = schema()
  const recursive = model.types.find(item => item.id === recursiveId)!
  recursive.properties = [
    { id: '17', code: 'left', typeDefinitionId: recursiveId, isRequired: false, constraints: [] },
    { id: '18', code: 'right', typeDefinitionId: recursiveId, isRequired: false, constraints: [] },
  ]
  return model
}

function recursiveValue(id: string, left?: string, right?: string): ContentValueDto {
  return { id, typeDefinitionId: recursiveId, literal: null, items: [], properties: [
    ...(left ? [{ propertyDefinitionId: '17', code: 'left', valueId: left }] : []),
    ...(right ? [{ propertyDefinitionId: '18', code: 'right', valueId: right }] : []),
  ] }
}

test('a small shared DAG cannot expand into an unbounded editor tree', () => {
  const graph = new Map<string, ContentValueDto>()
  for (let index = 13; index >= 0; index--) {
    const next = index === 13 ? undefined : (index + 1).toString()
    graph.set(index.toString(), recursiveValue(index.toString(), next, next))
  }
  assert.equal(graph.size, 14)
  assert.throws(() => draftFromGraph('0', graph, aliasSchema()), /размер редактора/)
})

test('a shallow cached alias cannot conceal an excessively deep second path', () => {
  const graph = new Map<string, ContentValueDto>()
  for (let index = 39; index >= 0; index--) {
    graph.set(`suffix${index}`, recursiveValue(`suffix${index}`, index === 39 ? undefined : `suffix${index + 1}`))
  }
  for (let index = 29; index >= 0; index--) {
    graph.set(`prefix${index}`, recursiveValue(`prefix${index}`, index === 29 ? 'suffix0' : `prefix${index + 1}`))
  }
  graph.set('root', recursiveValue('root', 'suffix0', 'prefix0'))
  assert.throws(() => draftFromGraph('root', graph, aliasSchema()), /глубина/)
})
