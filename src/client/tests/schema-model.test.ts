import assert from 'node:assert/strict'
import test from 'node:test'
import type { ModelSchemaDto, ScalarKind, ValueKind } from '../src/modules/content/contracts.ts'
import type { SchemaCatalogDto, SchemaDraft, SchemaRuleDraft, SchemaTypeDraft } from '../src/modules/content/schema/contracts.ts'
import { fromSchema, newProperty, newRule, newSchemaDraft, newType, schemaDraftEquals, toSchemaTypes, validateSchemaDraft } from '../src/modules/content/schema/model.ts'

const kinds: ValueKind[] = ['text', 'integer', 'decimal', 'boolean', 'timestamp', 'uuid', 'binary', 'object', 'array']
const catalog: SchemaCatalogDto = {
  kinds: kinds.map(code => ({ code, isScalar: code !== 'object' && code !== 'array' })),
  constraints: [
    { code: 'min_length', argumentKind: 'integer', applicableKinds: ['text'] },
    { code: 'max_length', argumentKind: 'integer', applicableKinds: ['text'] },
    { code: 'pattern', argumentKind: 'text', applicableKinds: ['text'] },
    { code: 'minimum', argumentKind: 'decimal', applicableKinds: ['integer', 'decimal'] },
    { code: 'maximum', argumentKind: 'decimal', applicableKinds: ['integer', 'decimal'] },
    { code: 'multiple_of', argumentKind: 'decimal', applicableKinds: ['integer', 'decimal'] },
    { code: 'min_items', argumentKind: 'integer', applicableKinds: ['array'] },
    { code: 'max_items', argumentKind: 'integer', applicableKinds: ['array'] },
  ],
  limits: { maxTypes: 128, maxPropertiesPerType: 128, maxEnumerationItems: 128, maxElements: 2048, maxPatternLength: 4096, maxCodeLength: 128 },
}

function type(code: string, kind: ValueKind = 'text'): SchemaTypeDraft {
  return { ...newType(kind), code }
}
function draft(...types: SchemaTypeDraft[]): SchemaDraft { return { code: 'article', types } }
function rule(code: string, value: string): SchemaRuleDraft { return { key: code, code, value } }

test('editor factories work over LAN HTTP without secure-context randomUUID', () => {
  const descriptor = Object.getOwnPropertyDescriptor(crypto, 'randomUUID')
  Object.defineProperty(crypto, 'randomUUID', { configurable: true, value: undefined })
  try {
    const keys = [newType().key, newProperty().key, newRule('pattern', 'text').key]
    assert.equal(new Set(keys).size, 3)
    assert.equal(keys.every(key => /^new:[a-f0-9]{32}$/.test(key)), true)
  } finally {
    if (descriptor) Object.defineProperty(crypto, 'randomUUID', descriptor)
    else Reflect.deleteProperty(crypto, 'randomUUID')
  }
})

test('schema snapshots retain exact IDs and recursive references while wire codes follow renames', () => {
  const schema: ModelSchemaDto = { id: '1', modelPublicId: 'public', version: '2', types: [
    { id: '9007199254740993', code: 'text', kind: 'text', properties: [], itemTypeId: null, enumeration: null, constraints: [] },
    { id: '9007199254740994', code: 'page', kind: 'object', itemTypeId: null, enumeration: null, constraints: [], properties: [
      { id: '9007199254740995', code: 'title', typeDefinitionId: '9007199254740993', isRequired: true, constraints: [] },
      { id: '9007199254740996', code: 'child', typeDefinitionId: '9007199254740994', isRequired: false, constraints: [] },
    ] },
  ] }
  const value = fromSchema(schema, 'article')
  assert.equal(value.types[0].key, '9007199254740993')
  value.types[0].code = 'heading'
  value.types[1].code = 'document'
  assert.deepEqual(toSchemaTypes(value)[1].properties?.map(property => property.valueTypeCode), ['heading', 'document'])
  assert.deepEqual(validateSchemaDraft(value, catalog, true), [])
})

test('removing referenced types reports dangling properties and array items without cascading', () => {
  const text = type('text')
  const page = type('page', 'object')
  page.properties = [{ ...newProperty(text.key), code: 'title' }]
  const list = { ...type('list', 'array'), itemTypeKey: text.key }
  const value = draft(page, list)
  const issues = validateSchemaDraft(value, catalog)
  assert.equal(issues.some(issue => issue.path.endsWith('/typeKey')), true)
  assert.equal(issues.some(issue => issue.path.endsWith('/itemTypeKey')), true)
  assert.equal(page.properties.length, 1)
  assert.equal(toSchemaTypes(value)[0].properties?.[0].valueTypeCode, '')
})

test('recursive object and array types validate without expanding the graph', () => {
  const page = type('page', 'object')
  const list = type('children', 'array')
  list.itemTypeKey = page.key
  page.properties = [{ ...newProperty(list.key), code: 'children' }]
  assert.deepEqual(validateSchemaDraft(draft(page, list), catalog), [])
  list.itemTypeKey = list.key
  assert.deepEqual(validateSchemaDraft(draft(page, list), catalog), [])
})

test('model and member codes use PostgreSQL-compatible syntax and reject duplicates', () => {
  const text = type('constructor')
  const page = type('page', 'object')
  page.properties = [
    { ...newProperty(text.key), code: 'constructor' },
    { ...newProperty(text.key), code: 'constructor' },
  ]
  const value = draft(text, page, type('constructor'))
  value.code = 'Bad Code'
  assert.equal(validateSchemaDraft(value, catalog, true).filter(issue => issue.message.includes('повторяется')).length, 2)
  assert.equal(validateSchemaDraft(value, catalog, true).some(issue => issue.path === '/code'), true)
  assert.equal(validateSchemaDraft(value, catalog, false).some(issue => issue.path === '/code'), false)
})

test('constraint applicability follows catalog and property target kinds', () => {
  const text = type('text')
  text.constraints = [rule('minimum', '1')]
  const page = type('page', 'object')
  page.properties = [{ ...newProperty(text.key), code: 'title', constraints: [rule('min_items', '1')] }]
  const issues = validateSchemaDraft(draft(text, page), catalog)
  assert.equal(issues.filter(issue => issue.message.includes('не применяется')).length, 2)
})

test('integer and decimal rule validation keeps Int64 and decimal precision', () => {
  const text = type('text')
  text.constraints = [rule('min_length', '9007199254740993'), rule('max_length', '9007199254740992')]
  assert.equal(validateSchemaDraft(draft(text), catalog).some(issue => issue.message === 'Минимум превышает максимум.'), true)
  text.constraints = [rule('min_length', '9223372036854775808')]
  assert.equal(validateSchemaDraft(draft(text), catalog).length, 1)
  text.constraints = [rule('min_length', '-1')]
  assert.equal(validateSchemaDraft(draft(text), catalog).length, 1)
  const number = type('number', 'decimal')
  number.constraints = [rule('minimum', '0.1234567890123456789012345678'), rule('maximum', '0.1234567890123456789012345677'), rule('multiple_of', '0')]
  assert.equal(validateSchemaDraft(draft(number), catalog).length, 2)
  number.constraints = [rule('minimum', '79228162514264337593543950336')]
  assert.equal(validateSchemaDraft(draft(number), catalog).length, 1)
})

test('enumeration validation accepts every scalar kind and exact UTC microseconds', () => {
  const values: Record<ScalarKind, string | boolean> = {
    text: 'Заголовок', integer: '9223372036854775807', decimal: '0.1234567890123456789012345678', boolean: false,
    timestamp: '2026-11-28T12:34:56.123456Z', uuid: '12345678-1234-1234-1234-123456789abc', binary: 'YQ==',
  }
  const types = Object.entries(values).map(([kind, value]) => ({ ...type(kind, kind as ScalarKind), enumeration: [value] }))
  assert.deepEqual(validateSchemaDraft(draft(...types), catalog), [])
  const time = types.find(item => item.kind === 'timestamp')!
  time.enumeration = ['2026-11-28T12:34:56.1234567Z']
  assert.equal(validateSchemaDraft(draft(...types), catalog).some(issue => issue.path.includes('/enumeration/0')), true)
})

test('enumeration duplicate detection compares exact numbers, timestamps, UUIDs, and binary values', () => {
  const number = { ...type('number', 'decimal'), enumeration: ['1', '1.00'] }
  const time = { ...type('time', 'timestamp'), enumeration: ['2026-11-28T12:00:00.123456Z', '2026-11-28T15:00:00.123456+03:00'] }
  const uuid = { ...type('id', 'uuid'), enumeration: ['12345678-1234-1234-1234-123456789ABC', '12345678-1234-1234-1234-123456789abc'] }
  const binary = { ...type('file', 'binary'), enumeration: ['YQ==', 'YR=='] }
  assert.equal(validateSchemaDraft(draft(number, time, uuid, binary), catalog).filter(issue => issue.message === 'Значение перечисления повторяется.').length, 4)
})

test('enum bounds handle exponent integer arguments and PostgreSQL regular expressions', () => {
  const text = { ...type('text'), enumeration: ['abc'], constraints: [rule('min_length', '2.0e0'), rule('pattern', '[[:alpha:]]+(?=x)')] }
  assert.deepEqual(validateSchemaDraft(draft(text), catalog), [])
  text.constraints = [rule('min_length', '4e0')]
  assert.equal(validateSchemaDraft(draft(text), catalog).some(issue => issue.path.endsWith('/enumeration/0')), true)
  text.constraints = [rule('min_length', 'not_a_number')]
  assert.doesNotThrow(() => validateSchemaDraft(draft(text), catalog))
})

test('semantic equality ignores editor keys, type ordering, inactive fields, and equivalent numeric formatting', () => {
  const a = { ...type('count', 'integer'), enumeration: ['1'], constraints: [rule('minimum', '1')] }
  const b = { ...type('count', 'integer'), enumeration: ['1e0'], constraints: [rule('minimum', '1.00')] }
  const left = draft(a, type('text'))
  const right = draft(type('text'), b)
  right.types[0].properties = [{ ...newProperty(a.key), code: 'inactive' }]
  assert.equal(schemaDraftEquals(left, right), true)
  b.enumeration = ['2']
  assert.equal(schemaDraftEquals(left, right), false)
})

test('catalog limits reject oversized schema members and empty enumerations', () => {
  const text = { ...type('text'), enumeration: [] }
  const page = type('page', 'object')
  page.properties = [{ ...newProperty(text.key), code: 'one' }, { ...newProperty(text.key), code: 'two' }]
  const small: SchemaCatalogDto = { ...catalog, limits: { ...catalog.limits, maxTypes: 1, maxPropertiesPerType: 1, maxElements: 3 } }
  const issues = validateSchemaDraft(draft(text, page), small)
  assert.equal(issues.some(issue => issue.message.includes('Максимум типов')), true)
  assert.equal(issues.some(issue => issue.message.includes('Максимум свойств')), true)
  assert.equal(issues.some(issue => issue.message.includes('Максимум элементов')), true)
  assert.equal(issues.some(issue => issue.message.includes('Добавьте значение')), true)
  assert.equal(validateSchemaDraft(newSchemaDraft(), catalog).some(issue => issue.path === '/types'), true)
})
