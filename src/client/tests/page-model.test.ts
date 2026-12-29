import assert from 'node:assert/strict'
import test from 'node:test'
import type { PageDefinition, PageSummary } from '../src/modules/content/page-builder/contracts.ts'
import type { WidgetSummary } from '../src/modules/content/widgets/contracts.ts'
import { moveSlot, newSlot, pageInput, pageIssue, pagePlacements, slotLimit } from '../src/modules/content/page-builder/model.ts'
import { typeAddress } from '../src/modules/content/components/type-directory.ts'
import { fieldReferences } from '../src/modules/content/fields/model.ts'

const widget: WidgetSummary = { code: 'poll', name: 'Черновик', publicId: 'w', fieldCount: 2,
  activeName: 'Опрос', latestVersion: '4', activeVersion: '2', activeSequence: '3' }
const page: PageDefinition = { name: 'Главная', code: 'home', slots: [] }
const left = newSlot(page, widget)
const right = newSlot({ ...page, slots: [left] }, widget)
const pair = { ...page, slots: [{ ...left, width: 4 }, { ...right, width: 8 }] }
const row: PageSummary = { ...pair, publicId: 'p', latestVersion: '2', activeVersion: '1',
  activeSequence: '1', activeName: 'Старая', activeSlots: [{ ...left, version: '1' }] }

test('a repeated widget uses the published name and version and independent slot codes', () => {
  assert.deepEqual(left, { code: 'poll', label: 'Опрос', publicId: 'w', version: '2', width: 12 })
  assert.equal(right.code, 'poll_2')
  assert.equal(right.label, 'Опрос 2')
  assert.equal(newSlot(pair, widget).code, 'poll_3')
  assert.throws(() => newSlot(page, { ...widget, activeVersion: null }), /опубликуйте/)
  assert.equal(pageIssue(pair, [row], row.publicId), '')
})

test('drag and keyboard moves keep codes, widths and pins, with immutable history', () => {
  const result = moveSlot(pair, 1, 0)
  assert.equal(result.slots[0], pair.slots[1])
  assert.equal(result.slots[1], pair.slots[0])
  assert.deepEqual(pair.slots.map(slot => slot.width), [4, 8])
  assert.equal(moveSlot(pair, 0, -1), pair)
  assert.equal(moveSlot(pair, 1, 2), pair)
  const pin = { ...left, typeCode: 'widget_107', conditions: [], label: ' Опрос ' }
  assert.deepEqual(pageInput({ ...row, slots: [pin] }), { ...page, slots: [left] })
})

test('a page rejects duplicate slot keys, invalid widths and code collisions', () => {
  assert.match(pageIssue(page, [], ''), /Добавьте/)
  assert.match(pageIssue(pair, [row], ''), /занят/)
  assert.match(pageIssue({ ...pair, slots: [left, left] }, [], ''), /Место 2/)
  for (const width of [0, 0.1, 13]) assert.match(pageIssue({ ...pair, slots: [{ ...left, width }] }, [], ''), /ширину/)
  assert.match(pageIssue({ ...page, slots: Array(slotLimit + 1).fill(left) }, [], ''), /не более/)
})

test('usage lists every placement from distinct draft and published pages and navigates to the selected slot', () => {
  const uses = pagePlacements([row], 'w')
  assert.deepEqual(uses.map(item => [item.name, item.slot.code, item.slot.version]), [
    ['Главная', 'poll', '2'], ['Главная', 'poll_2', '2'], ['Старая', 'poll', '1'],
  ])
  assert.equal(pagePlacements([{ ...row, activeVersion: '2' }], 'w').length, 2)
  assert.equal(pagePlacements([row], 'other').length, 0)
  const back = typeAddress('widget', { widget: 'w', tab: 'usage' })
  const address = typeAddress('page', { page: 'p', version: '2', focus: uses[1].slot.code, back })
  const url = new URL(address, 'http://localhost')
  assert.equal(url.pathname, '/pages')
  assert.equal(url.searchParams.get('focus'), 'poll_2')
  assert.equal(url.searchParams.get('back'), back)
  const links = fieldReferences(row, [{ publicId: 'link', code: 'related', latestVersion: '1', activeVersion: null,
    activeSequence: '0', active: null, latest: { name: 'Похожие', kind: 'relationship', code: 'related', targets: ['p@1:home'] } }])
  assert.equal(links[0].targetVersion, '1')
})
