import assert from 'node:assert/strict'
import test from 'node:test'
import { fieldType } from './field-type.fixture.ts'
import type { Blueprint, ChildRule } from '../src/modules/content/builder/contracts.ts'
import { changeField, newBlueprint, toBlueprint } from '../src/modules/content/builder/model.ts'
import {
  appendRegion, editableRegions, initialRegion, isMain, moveRegion, removeRegion, updateRegion,
} from '../src/modules/content/builder/region-editor.ts'

const article: ChildRule = { publicId: 'article', version: '1', required: true, unique: false }
const poll: ChildRule = { publicId: 'poll', version: '2', required: false, unique: true }
const site: Blueprint = {
  ...newBlueprint('site'), name: 'Журнал', code: 'journal', children: [article], allowLayout: true,
  fields: [{ name: 'Область 1', code: 'oblast_1', kind: 'text' }],
}

test('new regions avoid both field and region codes and preserve previous edits', () => {
  const draft = appendRegion(appendRegion(site))
  assert.deepEqual(draft.regions?.map(region => region.code), ['children', 'oblast_2', 'oblast_3'])
  assert.equal(draft.children, site.children)
  assert.equal(draft.allowLayout, true)
  assert.equal(site.regions?.length, 1)
  assert.deepEqual(editableRegions(newBlueprint('widget')), [])
})

test('links from usages open the region that contains the referenced type after reordering', () => {
  const draft = updateRegion(appendRegion(site), 1, { name: 'Шапка', width: 4, children: [poll] })
  const next = moveRegion(draft, 1, 0)
  assert.equal(initialRegion(next, 'poll'), 0)
  assert.equal(initialRegion(next, 'article'), 1)
  assert.equal(initialRegion(next, 'missing'), 1)
  assert.equal(initialRegion(next, ''), 1)
  assert.equal(next.regions?.[0], draft.regions?.[1])
  assert.equal(next.regions?.[0].width, 4)
  assert.equal(moveRegion(draft, 0, -1), draft)
})

test('field changes and separate list settings save together without copying rules into the main marker', () => {
  const sidebar = updateRegion(appendRegion(site), 1, { min: 0, max: 1, children: [poll], width: 4 })
  const renamed = changeField(sidebar, 0, { ...site.fields[0], name: 'Логотип' })
  const draft = updateRegion(renamed, 0, { width: 8, max: 12, name: 'Содержимое', children: [{ ...article, version: '3' }] })
  const version = toBlueprint(draft, [fieldType('text')])
  const [main, extra] = version.regions!
  assert.equal(version.fields[0].name, 'Логотип')
  assert.equal(version.max, 12)
  assert.equal(version.children[0].version, '3')
  assert.equal(main.width, 8)
  assert.ok(isMain(main))
  assert.deepEqual(main.children, [])
  assert.equal(extra.max, 1)
  assert.deepEqual(extra.children, [poll])
  assert.equal(site.children[0].version, '1')
  assert.equal(site.fields[0].name, 'Область 1')
})

test('the main region cannot be removed or renamed by its code, even when editing an older page', () => {
  const page = { ...newBlueprint('page'), regions: undefined, children: [poll] }
  const main = updateRegion(page, 0, { code: 'changed', name: 'Главная область', min: 1, max: 2 })
  assert.equal(main.regions?.[0].code, 'children')
  assert.equal(main.regions?.[0].name, 'Главная область')
  assert.equal(main.max, 2)
  assert.equal(initialRegion(page, 'poll'), 0)
  assert.equal(removeRegion(main, 0), main)
  assert.deepEqual(removeRegion(appendRegion(main), 1), main)
})
