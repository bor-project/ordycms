import assert from 'node:assert/strict'
import test from 'node:test'
import type { Blueprint, BlueprintSummary, ChildRule, RegionRule } from '../src/modules/content/builder/contracts.ts'
import { acceptsChild, blueprintIssue, newBlueprint, references, toBlueprint } from '../src/modules/content/builder/model.ts'
import { appendRegion, initialRegion, moveRegion, removeRegion, updateRegion } from '../src/modules/content/builder/region-editor.ts'
import { fieldType } from './field-type.fixture.ts'

const part: BlueprintSummary = {
  publicId: 'item', code: 'item', name: 'Элемент', latestVersion: '5',
  activeName: 'Часть', activeVersion: '3', activeSequence: '4', children: [], activeChildren: [],
  isPrivate: true, allowedParents: ['panel'], activeIsPrivate: true, activeAllowedParents: ['list'],
}
const child: ChildRule = { publicId: 'item', version: '3', required: false, unique: false }
const list: RegionRule = { code: 'items', name: 'Элементы', width: 12, children: [child], min: 1, max: 10 }
const widget: Blueprint = { ...newBlueprint('widget'), code: 'list', name: 'Список', regions: [list] }
const types = [fieldType('text')]

function issue(patch: Partial<Blueprint>) {
  return blueprintIssue({ ...widget, ...patch }, [part], 'list', types)
}

test('the picker uses published privacy and never exposes a private widget on a page or site', () => {
  assert.equal(acceptsChild(part, 'list'), true)
  assert.equal(acceptsChild(part, 'panel'), false)
  assert.equal(acceptsChild(part, ''), false)
  assert.equal(acceptsChild(part), false)
  assert.equal(acceptsChild({ ...part, activeIsPrivate: false }), true)
  assert.equal(acceptsChild({ ...part, activeIsPrivate: false, activeVersion: null }), false)
  assert.equal(acceptsChild({ ...part, activeIsPrivate: false }, 'item'), false)
  assert.equal(acceptsChild({ ...part, activeChildren: ['list'] }, 'list'), false)
})

test('private widget parents are stable type identifiers and may refer to a draft', () => {
  const parent = { ...part, publicId: 'group', code: 'group', activeVersion: null }
  const item = { ...widget, isPrivate: true, allowedParents: ['group'] }
  assert.equal(blueprintIssue(item, [parent], 'list', types), '')
  assert.match(issue({ isPrivate: true }), /родительский/)
  for (const allowedParents of [['list'], ['unknown'], ['item', 'item']]) {
    assert.match(issue({ isPrivate: true, allowedParents }), /родителей/)
  }
  const version = toBlueprint(item, types)
  assert.equal(version.isPrivate, true)
  assert.deepEqual(version.allowedParents, ['group'])
  assert.equal(toBlueprint({ ...item, isPrivate: false }, types).allowedParents, undefined)
})

test('a container widget can consist of lists only, with distinct fields and valid limits', () => {
  assert.equal(issue({}), '')
  for (const code of ['children', 'skeleton']) assert.match(issue({ regions: [{ ...list, code }] }), /зарезервирован/)
  assert.match(issue({ regions: [list, list] }), /занят/)
  assert.match(issue({ fields: [{ kind: 'text', name: 'Текст', code: 'items' }] }), /занят/)
  assert.match(issue({ regions: [{ ...list, min: 11 }] }), /максимум/)
  assert.match(issue({ regions: [{ ...list, children: [] }] }), /допустимые типы/)
  assert.match(issue({ regions: [{ ...list, children: [{ ...child, publicId: 'list' }] }] }), /себя/)
})

test('nested lists keep only type constraints and version pins after reordering', () => {
  const parent = { ...part, publicId: 'list', children: ['item'], activeChildren: ['item'] }
  assert.deepEqual(references([parent], 'item').map(value => value.version), ['5', '3'])
  const draft = updateRegion(appendRegion(widget), 1, {
    name: 'Карточки', code: 'cards', children: [{ ...child, publicId: 'card' }],
  })
  const reordered = moveRegion(draft, 1, 0)
  assert.equal(initialRegion(reordered, 'item'), 1)
  const target = { ...widget, code: 'item', regions: [] }
  const pinned = { ...child, typeCode: 'nested_3', target }
  const version = toBlueprint(updateRegion(reordered, 1, { children: [pinned] }), types)
  assert.deepEqual(version.regions?.[1].children, [child])
  assert.deepEqual(version.regions?.[0].children, [{ ...child, publicId: 'card' }])
  assert.deepEqual(version.children, [])
  assert.deepEqual(removeRegion(reordered, 0), widget)
})
