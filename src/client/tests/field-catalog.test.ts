import assert from 'node:assert/strict'
import test from 'node:test'
import { bindField } from '../src/modules/content/fields/binding.ts'
import { slug } from '../src/modules/content/fields/contracts.ts'
import type { FieldDefinition } from '../src/modules/content/fields/contracts.ts'
import { asTarget, atLimit, countIssue, fieldAddress, listDefaults, listIssue, matches } from '../src/modules/content/fields/model.ts'
import { getFields } from '../src/modules/content/schema/designer.ts'
import { newSchemaDraft, toSchemaTypes } from '../src/modules/content/schema/model.ts'

const title: FieldDefinition = { kind: 'text', code: 'title', name: 'Заголовок', min: '3', max: '15' }
const first = { id: 'a@1', min: '1', max: '1' }
const rest = { id: 'b@2', min: '1', max: '3' }
const list: FieldDefinition = { ...listDefaults, kind: 'list', code: 'body', name: 'Текст', rules: [first, rest] }
const targets = [asTarget('a@1', title), asTarget('b@2', { ...title, name: 'Цитата', code: 'quote' })]

test('catalog search handles Cyrillic, API code and return links', () => {
  assert.equal(slug('Ёжик в тумане!'), 'ezhik_v_tumane')
  assert.equal(slug('10 полей'), 'f_10_poley')
  assert.ok(matches('Счётчик email_address', 'счетчик'))
  assert.ok(matches('email_address', 'Email addr'))
  const url = fieldAddress({ q: 'тайтл&code', field: 'a', tab: 'usage' })
  assert.equal(new URL(url, 'http://localhost').searchParams.get('q'), 'тайтл&code')
})

test('list rejects incompatible absolute and per-kind quotas', () => {
  const check = (patch: Partial<FieldDefinition>) => listIssue({ ...list, ...patch }, targets, 'x')
  assert.equal(check({}), '')
  for (const patch of [{ min: '-1' }, { max: '0' }, { min: '1.2' }, { max: '1' },
    { min: '5' }, { rules: [] }, { rules: [first, first] }, { rules: [{ ...first, min: '2' }] }]) {
    assert.ok(check(patch), JSON.stringify(patch))
  }
})

test('list pinning detects logical cycles across versions and enforces depth', () => {
  const parent = { ...list, nested: true, depth: '2', rules: [{ ...first, id: 'c@2' }] }
  const all = [...targets, asTarget('c@2', list)]
  assert.equal(listIssue(parent, all, 'd'), '')
  assert.ok(listIssue(parent, all, 'a'))
  assert.ok(listIssue({ ...parent, nested: false }, all, 'd'))
  const outer = { ...parent, rules: [{ ...first, id: 'd@1' }] }
  assert.ok(listIssue(outer, [...all, asTarget('d@1', parent)], 'e'))
})

test('list allows repeated types and distinguishes repeating the same instance', () => {
  const rows = [{ key: 1, id: 'a@1', value: 'foo' }, { key: 2, id: 'b@2', value: 'foo' },
    { key: 3, id: 'b@2', value: 'foo' }]
  assert.equal(countIssue(list, rows, targets), '')
  assert.equal(atLimit(list, first, rows), true)
  assert.equal(atLimit(list, rest, rows), false)
  const repeated = rows.map(row => row.key === 1 ? row : { ...row, ref: 'id' })
  assert.ok(countIssue(list, repeated, targets))
  assert.equal(countIssue({ ...list, repeats: true }, repeated, targets), '')
  assert.ok(countIssue({ ...list, repeats: true, staticItems: false }, repeated, targets))
})

test('schema binding generates typed arrays, nested field pins and stable enum codes', () => {
  const draft = newSchemaDraft()
  const ref = { publicId: 'parent', version: '2' }
  const parent = { ...list, nested: true, code: 'parent', rules: [first, { ...rest, id: 'c@5' }] }
  const bound = bindField(draft, parent, ref, [...targets, asTarget('c@5', list)])
  const types = toSchemaTypes({ ...draft, types: bound.types })
  assert.deepEqual(types.find(t => t.code === 'parent_v2_type')?.enumeration, ['a@1', 'c@5'])
  const member = types.find(t => t.code === 'parent_v2_item')?.properties?.find(p => p.code === 'children_1')
  assert.equal(member?.valueTypeCode, 'body_v5')
  assert.equal(member?.isRequired, false)
  const parentForm = bound.forms.find(form => form.code === 'parent_v2_item')!
  assert.deepEqual(getFields(parentForm).at(-1)?.fieldRef, { publicId: 'c', version: '5' })
  assert.equal(draft.types.length, 0)
  const options = bindField(draft, { ...title, kind: 'options', pairs: [['Заголовок', 'title']] }, ref)
  assert.deepEqual(options.value.enumeration, ['title'])
  const text = bindField(draft, title, ref)
  assert.deepEqual(text.value.constraints.map(c => [c.code, c.value]), [['min_length', '3'], ['max_length', '15']])
})
