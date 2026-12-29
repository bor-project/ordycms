import assert from 'node:assert/strict'
import test from 'node:test'
import type { ModelSchemaDto, ObjectDraft, TypeSchemaDto } from '../src/modules/content/contracts.ts'
import { bindFields } from '../src/modules/content/components/bind-fields.ts'
import { getReplacements, toValueInput, validateDraft, withDraftChanges } from '../src/modules/content/draft.ts'
import { createMaterialDraft, rootChoices, sharedRoot } from '../src/modules/content/layout/model.ts'
import type { PageSlot } from '../src/modules/content/page-builder/contracts.ts'
import { pageSlotAt, widgetFieldStates } from '../src/modules/content/widgets/runtime.ts'

function type(code: string, kind: TypeSchemaDto['kind']): TypeSchemaDto {
  return { id: 'id_' + code, code, kind, constraints: [], properties: [], itemTypeId: null, enumeration: null }
}

function property(code: string, target: TypeSchemaDto, isRequired: boolean) {
  return { id: 'property_' + code, code, typeDefinitionId: target.id, isRequired, constraints: [] }
}

const page = type('article', 'object')
const widget = type('card', 'object')
const flag = type('flag', 'boolean')
const text = type('text', 'text')
const slots: PageSlot[] = ['left', 'right'].map((code, index) => ({
  code, label: code, publicId: 'card', version: '2', typeCode: widget.code, width: index ? 8 : 4,
  conditions: [{ source: 'visible', field: 'name', effect: 'show', value: 'true' }],
}))
page.properties = slots.map(slot => property(slot.code, widget, true))
widget.properties = [property('visible', flag, true), property('name', text, false)]
const schema: ModelSchemaDto = {
  id: 'model', version: '1', modelPublicId: 'page', types: [page, widget, flag, text],
  designer: {
    editors: [], areas: [], blocks: [], page: { code: page.code, name: 'Статья', slots },
    types: [
      { code: page.code, role: 'document', label: 'Статья', children: [], compositions: [], tabs: [] },
      { code: widget.code, role: 'element', label: 'Карточка', children: [], compositions: [],
        tabs: [{ label: 'Основа', groups: [{ label: 'Поля', fields: widget.properties.map(({ code }) => ({
          code, label: code, fieldRef: { publicId: code, version: '1' },
        })) }] }] },
    ],
  },
}

function card(value: boolean, name?: string): ObjectDraft {
  const properties: Record<string, ObjectDraft['properties'][string]> = {
    visible: { kind: 'boolean', typeId: flag.id, value },
  }
  if (name !== undefined) properties.name = { kind: 'text', typeId: text.id, value: name }
  return { kind: 'object', typeId: widget.id, properties }
}

function article(left: ObjectDraft, right: ObjectDraft): ObjectDraft {
  return { kind: 'object', typeId: page.id, properties: { left, right } }
}

test('published page opens directly at its document and creates independent copies of repeated placements', () => {
  assert.deepEqual(rootChoices(schema), [{ id: page.id, label: 'Статья' }])
  const session = createMaterialDraft(schema, '')
  assert.ok(session?.draft.kind === 'object')
  assert.equal(session.layout, null)
  assert.deepEqual(session.draft, article(card(false), card(false)))
  const { left, right } = session.draft.properties
  assert.notEqual(left, right)
  assert.equal(pageSlotAt(schema, widget, ['left']), slots[0])
  assert.equal(pageSlotAt(schema, widget, ['right']), slots[1])
  assert.equal(pageSlotAt(schema, widget, ['left', 'right']), undefined)
  assert.equal(pageSlotAt(schema, page, ['left']), undefined)
})

test('the same widget in two slots evaluates each placement against its own values and pinned fields', async () => {
  const bound = await bindFields(schema, async code => [
    { version: '1', createdAt: '', definition: { name: code, code, kind: code === 'visible' ? 'flag' : 'text', required: true } },
    { version: '2', createdAt: '', definition: { name: code, code, kind: 'text', required: false } },
  ])
  const pinned = bound.types.find(t => t.id === widget.id)
  assert.deepEqual(widgetFieldStates(bound, pinned, card(true), ['left'])?.get('name'), { visible: true, required: true })
  assert.deepEqual(widgetFieldStates(bound, pinned, card(false), ['right'])?.get('name'), { visible: false, required: false })
  assert.deepEqual(validateDraft(article(card(true), card(false)), bound).map(issue => issue.path), ['/left/name'])
  assert.deepEqual(validateDraft(article(card(false), card(true, ' ')), bound).map(issue => issue.path), ['/right/name'])
  assert.deepEqual(validateDraft(article(card(true, 'Текст'), card(false)), bound), [])
})

test('changes to one placement send only its difference and retain the other reference', () => {
  const left = { ...card(true, 'Первый'), sourceId: '10' }
  const right = { ...card(true, 'Второй'), sourceId: '20' }
  const before = { ...article(left, right), sourceId: '1' }
  const updated = withDraftChanges(left, card(true, 'Изменённый'))
  const after = withDraftChanges(before, article(updated, right))
  assert.deepEqual(getReplacements(before, after), [{ path: '/left/name', value: { value: 'Изменённый' } }])
  assert.deepEqual(toValueInput(after).properties?.right, { reuseValueId: '20' })
})

test('standalone widgets also open automatically while legacy models preserve their explicit choice and shared areas', () => {
  const designer = { types: [], editors: [], areas: [], blocks: [] }
  const standalone = { ...schema, designer: { ...designer, widget: { code: widget.code, conditions: [] } } }
  assert.deepEqual(createMaterialDraft(standalone, '')?.draft, card(false))
  const legacy = { ...schema, designer, types: [...schema.types, type(sharedRoot, 'object')] }
  assert.equal(createMaterialDraft(legacy, ''), null)
  assert.deepEqual(createMaterialDraft(legacy, text.id)?.draft, { typeId: text.id, kind: 'text', value: '' })
  const shared = createMaterialDraft(legacy, 'area:main')
  assert.equal(shared?.draft.typeId, 'id_' + sharedRoot)
  assert.equal(shared?.layout?.sharedType, 'main')
})
