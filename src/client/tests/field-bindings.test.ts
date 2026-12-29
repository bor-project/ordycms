import assert from 'node:assert/strict'
import test from 'node:test'
import type { ArrayDraft, ModelSchemaDto, TypeSchemaDto } from '../src/modules/content/contracts.ts'
import type { FieldDefinition } from '../src/modules/content/fields/contracts.ts'
import { bindFields } from '../src/modules/content/components/bind-fields.ts'
import { listRows, withListRows } from '../src/modules/content/components/list-draft.ts'
import { createDraft, toValueInput, validateDraft } from '../src/modules/content/draft.ts'

function type(id: string, kind: TypeSchemaDto['kind'], itemTypeId: string | null = null): TypeSchemaDto {
  return { id, code: id, kind, properties: [], itemTypeId, constraints: [], enumeration: null }
}

function property(code: string, typeDefinitionId: string, isRequired = true, field?: FieldDefinition) {
  return { id: code, code, typeDefinitionId, isRequired, constraints: [], field }
}

function schema(...types: TypeSchemaDto[]): ModelSchemaDto {
  return { id: '1', modelPublicId: 'page', version: '1', types }
}

test('editor pins composed fields by exact version, fetches history once and never mutates the schema', async () => {
  const page = type('page', 'object')
  page.properties = [property('title', 'text'), property('subtitle', 'text', false)]
  const model = schema(page, type('text', 'text'))
  const fields = ['title', 'subtitle'].map((code, index) => ({
    code, label: code, fieldRef: { publicId: 'heading', version: String(index + 1) },
  }))
  model.designer = {
    editors: [], areas: [], blocks: [],
    types: [
      { code: 'page', label: 'Страница', role: 'document', children: [], compositions: ['meta'], tabs: [] },
      { code: 'meta', label: 'Мета', role: 'composition', children: [], compositions: [],
        tabs: [{ label: 'Основное', groups: [{ label: 'Текст', fields }] }] },
    ],
  }
  const requests: string[] = []
  const bound = await bindFields(model, async id => {
    requests.push(id)
    return ['1', '2', '3'].map(version => ({
      version, createdAt: '', definition: { kind: 'text', code: 'heading', name: 'Заголовок', initial: 'v' + version },
    }))
  })
  assert.deepEqual(requests, ['heading'])
  assert.deepEqual(toValueInput(createDraft(bound, 'page')), { properties: {
    title: { value: 'v1' }, subtitle: { value: 'v2' },
  } })
  assert.equal(page.properties[0].field, undefined)
  await assert.rejects(() => bindFields(model, async () => []), /Версия поля недоступна/)
})

test('field defaults initialize booleans and arrays, validation checks actual email values', () => {
  const page = type('page', 'object')
  page.properties = [
    property('visible', 'flag', true, { kind: 'flag', name: 'Да', code: 'visible', initial: 'true' }),
    property('emails', 'tags', true, { kind: 'text', name: 'Теги', code: 'tags', many: true, initial: 'a' }),
    property('contact', 'text', true, { kind: 'email', name: 'Почта', code: 'email', initial: 'bad' }),
  ]
  const model = schema(page, type('text', 'text'), type('flag', 'boolean'), type('tags', 'array', 'text'))
  const draft = createDraft(model, 'page')
  assert.deepEqual(toValueInput(draft), { properties: {
    visible: { value: true }, emails: { items: [{ value: 'a' }] }, contact: { value: 'bad' },
  } })
  assert.deepEqual(validateDraft(draft, model).map(issue => issue.path), ['/contact'])
})

test('list edits retain untouched nodes, preserve static references and support reordering', () => {
  const item = type('item', 'object')
  item.properties = [property('type', 'text'), property('value', 'text'), property('static_id', 'text', false)]
  const model = schema(type('text', 'text'), item, type('list', 'array', 'item'))
  const field = listField('image@1', 'poll@1:widget')
  const original = createDraft(model, 'list') as ArrayDraft
  const list = withListRows(model, original, field, [
    { key: 1, id: 'image@1', value: 'image.jpg' },
    { key: 2, id: 'poll@1:widget', value: '', ref: '1' },
  ])
  const [image, poll] = listRows(model, list, field)
  const next = withListRows(model, list, field, [poll, { ...image, value: 'next.jpg' }])
  assert.equal(next.items[0], list.items[1])
  assert.notEqual(next.items[1], list.items[0])
  assert.equal(listRows(model, list, field)[0].value, 'image.jpg')
  assert.deepEqual(listRows(model, next, field)[0], { ...poll, key: 0 })
  const unlinked = withListRows(model, next, field, [{ ...listRows(model, next, field)[0], ref: undefined }])
  assert.equal(listRows(model, unlinked, field)[0].ref, undefined)
  assert.deepEqual(validateDraft(next, model), [])
})

function listField(...ids: string[]): FieldDefinition {
  return { kind: 'list', code: 'parts', name: 'Части', rules: ids.map(id => ({ id, min: '0', max: '' })) }
}

test('nested list edits update only the affected child and its ancestors', () => {
  const parent = listField('title@1', 'gallery@2')
  const gallery = listField('image@1')
  const row = type('row', 'object')
  const image = type('image', 'object')
  image.properties = [property('type', 'text'), property('value', 'text')]
  row.properties = [...image.properties, property('children_1', 'images', false, gallery)]
  const model = schema(type('text', 'text'), row, image, type('content', 'array', 'row'), type('images', 'array', 'image'))
  const original = createDraft(model, 'content') as ArrayDraft
  const draft = withListRows(model, original, parent, [
    { key: 0, id: 'title@1', value: 'Снимки' },
    { key: 1, id: 'gallery@2', value: '', children: [
      { key: 0, id: 'image@1', value: 'one.jpg' },
      { key: 1, id: 'image@1', value: 'two.jpg' },
    ] },
  ])
  const rows = listRows(model, draft, parent)
  assert.equal(rows[0].children, undefined)
  assert.equal(rows[1].children?.length, 2)
  assert.equal(withListRows(model, draft, parent, rows), draft)
  rows[1].children![0].value = 'changed.jpg'
  const updated = withListRows(model, draft, parent, rows)
  const nested = (root: ArrayDraft) => {
    const second = root.items[1]
    assert.equal(second.kind, 'object')
    const child = second.properties.children_1
    assert.equal(child.kind, 'array')
    return child
  }
  assert.equal(updated.items[0], draft.items[0])
  assert.notEqual(updated.items[1], draft.items[1])
  assert.notEqual(nested(updated).items[0], nested(draft).items[0])
  assert.equal(nested(updated).items[1], nested(draft).items[1])
  assert.equal(listRows(model, draft, parent)[1].children![0].value, 'one.jpg')
  assert.equal(listRows(model, updated, parent)[1].children![0].value, 'changed.jpg')
  assert.deepEqual(validateDraft(updated, model), [])
})
