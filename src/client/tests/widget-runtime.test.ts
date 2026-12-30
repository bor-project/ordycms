import assert from 'node:assert/strict'
import test from 'node:test'
import type { ArrayDraft, ModelSchemaDto, ObjectDraft, PropertySchemaDto, ScalarDraft, TypeSchemaDto } from '../src/modules/content/contracts.ts'
import { createDraft, getReplacements, toValueInput, validateDraft, withDraftChanges } from '../src/modules/content/draft.ts'
import type { FieldDefinition } from '../src/modules/content/fields/contracts.ts'
import { newBlueprint } from '../src/modules/content/builder/model.ts'
import { widgetFieldStates } from '../src/modules/content/widgets/runtime.ts'

function property(code: string, type: string, field: Partial<FieldDefinition>): PropertySchemaDto {
  return { id: code, code, typeDefinitionId: type, isRequired: false, constraints: [],
    field: { name: code, code, kind: 'text', ...field } }
}

function type(id: string, kind: TypeSchemaDto['kind']): TypeSchemaDto {
  return { id, code: id, kind, constraints: [], properties: [], itemTypeId: null, enumeration: null }
}

const root = type('poll', 'object')
root.properties = [
  property('enabled', 'flag', { kind: 'flag' }),
  property('channels', 'many', { kind: 'options', many: true, pairs: [['Письмо', 'mail'], ['СМС', 'sms']] }),
  property('address', 'text', { kind: 'email', required: true }),
  property('consent', 'flag', { kind: 'flag' }),
  property('reasons', 'many', { kind: 'text', many: true }),
]
const schema: ModelSchemaDto = {
  id: '1', version: '1', modelPublicId: 'poll',
  types: [root, type('flag', 'boolean'), type('text', 'text'), { ...type('many', 'array'), itemTypeId: 'text' }],
  designer: { types: [], editors: [], blocks: [], areas: [], widget: { code: root.code, conditions: [
    { source: 'enabled', value: 'true', field: 'channels', effect: 'show' },
    { source: 'channels', value: 'mail', field: 'address', effect: 'show' },
    { source: 'enabled', value: 'false', field: 'reasons', effect: 'require' },
    { source: 'enabled', value: 'false', field: 'consent', effect: 'require' },
  ] } },
}

function flag(value: boolean): ScalarDraft { return { typeId: 'flag', kind: 'boolean', value } }
function text(value: string): ScalarDraft { return { typeId: 'text', kind: 'text', value } }
function many(...values: string[]): ArrayDraft { return { typeId: 'many', kind: 'array', items: values.map(text) } }
function poll(properties: ObjectDraft['properties']): ObjectDraft { return { kind: 'object', typeId: root.id, properties } }

test('a new widget distinguishes an absent switch from false, and false satisfies a required switch', () => {
  const draft = createDraft(schema, root.id)
  assert.deepEqual(draft, poll({}))
  assert.deepEqual(validateDraft(draft, schema), [])
  assert.deepEqual(validateDraft(poll({ enabled: flag(false) }), schema).map(issue => issue.path), ['/consent', '/reasons'])
  const properties = { enabled: flag(false), consent: flag(false) }
  assert.deepEqual(validateDraft(poll({ ...properties, reasons: many() }), schema).map(issue => issue.path), ['/reasons'])
  assert.deepEqual(validateDraft(poll({ ...properties, reasons: many('other') }), schema), [])
})

test('the pinned field becomes required when a visible multi-select contains the matching code', () => {
  const fields = { enabled: flag(true), channels: many('sms', 'mail') }
  assert.deepEqual(widgetFieldStates(schema, root, poll(fields))?.get('address'), { visible: true, required: true })
  assert.deepEqual(validateDraft(poll(fields), schema).map(issue => issue.path), ['/address'])
  assert.deepEqual(validateDraft(poll({ ...fields, address: text('   ') }), schema).map(issue => issue.path), ['/address'])
  assert.deepEqual(validateDraft(poll({ ...fields, address: text('me@example.org') }), schema), [])
  assert.deepEqual(validateDraft(poll({ ...fields, channels: many('sms') }), schema), [])
})

test('a hidden member keeps its stored value and stops driving conditions until shown again', () => {
  const properties = { channels: { ...many('mail'), sourceId: '3' }, address: { ...text('old'), sourceId: '4' } }
  const original = { ...poll(properties), sourceId: '2' }
  assert.deepEqual(widgetFieldStates(schema, root, original)?.get('address'), { visible: false, required: false })
  const shown = withDraftChanges(original, { ...original, properties: { ...properties, enabled: flag(true) } })
  assert.deepEqual(validateDraft(shown, schema).map(issue => issue.path), ['/address'])
  assert.deepEqual(toValueInput(shown).properties?.address, { reuseValueId: '4' })
  const hidden = withDraftChanges(shown, { ...shown, properties: {
    ...properties, enabled: flag(false), reasons: many('other'), consent: flag(false),
  } })
  assert.deepEqual(validateDraft(hidden, schema), [])
  assert.deepEqual(toValueInput(hidden).properties?.address, { reuseValueId: '4' })
  assert.deepEqual(getReplacements(original, hidden)[0]?.value.properties?.channels, { reuseValueId: '3' })
})

test('unrelated schemas and nested types retain their own required flags', () => {
  const draft = poll({ enabled: flag(false) })
  assert.equal(widgetFieldStates(schema, type('item', 'object'), draft), undefined)
  const legacy = { ...schema, designer: undefined }
  assert.deepEqual(validateDraft(draft, legacy), [])
  const required = { ...root, properties: root.properties.map(p => ({ ...p, isRequired: p.code === 'consent' })) }
  assert.deepEqual(validateDraft(draft, { ...legacy, types: [required, ...legacy.types.slice(1)] }).map(issue => issue.path), ['/consent'])
})

test('card sends the URL with either flag and updates the flag independently', () => {
  const button = { ...property('show_button', 'flag', { kind: 'flag', required: true }), isRequired: true }
  const link = { ...property('url', 'text', { required: true }), isRequired: true }
  const card = { ...type('card', 'object'), properties: [button, link] }
  const blueprint = { ...newBlueprint('widget'), code: 'card', name: 'Card', fields: [button.field!, link.field!] }
  const model: ModelSchemaDto = {
    ...schema, types: [card, type('flag', 'boolean'), type('text', 'text')],
    designer: { types: [], editors: [], blocks: [], areas: [], blueprint },
  }
  const address = 'https://example.org/card'
  const url = text(address)
  const state = (on: boolean): ObjectDraft => ({
    kind: 'object', typeId: card.id, properties: { show_button: flag(on), url },
  })
  for (const on of [false, true]) {
    const draft = state(on)
    assert.equal(widgetFieldStates(model, card, draft), undefined)
    assert.deepEqual(validateDraft(draft, model), [])
    assert.deepEqual(toValueInput(draft).properties, { show_button: { value: on }, url: { value: address } })
  }
  assert.deepEqual(getReplacements(state(false), state(true)), [{ path: '/show_button', value: { value: true } }])
  const missing = { ...state(false), properties: { show_button: flag(false) } }
  assert.deepEqual(validateDraft(missing, model).map(issue => issue.path), ['/url'])
})
