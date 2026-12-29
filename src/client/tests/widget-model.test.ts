import assert from 'node:assert/strict'
import test from 'node:test'
import type { ModelSchemaDto } from '../src/modules/content/contracts.ts'
import type { FieldDefinition, FieldSummary } from '../src/modules/content/fields/contracts.ts'
import { asTarget, fieldReferences, listDefaults } from '../src/modules/content/fields/model.ts'
import { rootChoices } from '../src/modules/content/layout/model.ts'
import type { WidgetDraft, WidgetSummary } from '../src/modules/content/widgets/contracts.ts'
import { widgetAddress } from '../src/modules/content/widgets/address.ts'
import { compileWidget, moveMember, publishedMember, readWidget, removeMember, widgetIssue } from '../src/modules/content/widgets/model.ts'

const heading: FieldDefinition = { name: 'Заголовок', code: 'title', kind: 'text', required: true }
const flag: FieldDefinition = { name: 'Показать', code: 'enabled', kind: 'flag' }
const field: FieldSummary = {
  publicId: 'text', code: 'title', latestVersion: '2', activeVersion: '1', activeSequence: '1',
  latest: { ...heading, name: 'Черновик' }, active: heading,
}
const draft: WidgetDraft = {
  code: 'card', name: 'Карточка',
  members: [{ publicId: 'flag', version: '4', definition: flag }, publishedMember(field)!],
  conditions: [{ source: 'enabled', value: 'true', field: 'title', effect: 'show' }],
}
const row: WidgetSummary = {
  publicId: 'widget', code: 'card', name: 'Карточка', latestVersion: '2',
  activeName: 'Карточка', activeSequence: '1', activeVersion: '1', fieldCount: 2,
}

test('widget pins the published field, keeps property order and resolves an older definition by exact identity', () => {
  assert.equal(publishedMember({ ...field, active: null, activeVersion: null }), undefined)
  const schema = compileWidget(draft, [])
  assert.equal(schema.code, 'ordy_widget_card')
  const root = schema.types[0]
  assert.deepEqual(root.properties.map(p => [p.code, p.isRequired]), [['enabled', false], ['title', false]])
  assert.equal(compileWidget({ ...draft, conditions: [] }, []).types[0].properties[1].isRequired, true)
  const stored: ModelSchemaDto = {
    id: 'id', modelPublicId: 'widget', version: '2', designer: schema.designer,
    types: [{ id: 'root', code: 'card', kind: 'object', constraints: [], itemTypeId: null, properties: [], enumeration: null }],
  }
  assert.deepEqual(rootChoices(stored), [{ id: 'root', label: 'Карточка' }])
  const targets = [asTarget('text@2', field.latest), asTarget('flag@4', flag)]
  assert.throws(() => readWidget(stored, targets), /Заголовок/)
  assert.deepEqual(readWidget(stored, [...targets, asTarget('text@1', heading, true)]), draft)
})

test('reordering is immutable, removing a source or a target clears only dependent conditions', () => {
  const reordered = moveMember(draft, 'enabled', 1)
  assert.equal(reordered.members[1], draft.members[0])
  assert.equal(draft.members[0].definition, flag)
  assert.deepEqual(reordered.conditions, draft.conditions)
  assert.deepEqual(removeMember(reordered, 'enabled').conditions, [])
  assert.deepEqual(removeMember(reordered, 'title').conditions, [])
  assert.equal(widgetIssue(draft, [row], row.publicId), '')
  assert.match(widgetIssue(draft, [row], ''), /код уже занят/)
  assert.match(widgetIssue({ ...draft, members: [] }, [], ''), /Добавьте/)
  assert.match(widgetIssue({ ...draft, members: [...draft.members, draft.members[0]] }, [], ''), /повторяющиеся/)
})

test('nested lists produce helper types without adding them to the selectable widget roots', () => {
  const list: FieldDefinition = { ...listDefaults, kind: 'list', code: 'lines', name: 'Строки',
    rules: [{ id: 'text@1', min: '0', max: '' }] }
  const outer: FieldDefinition = { ...list, nested: true, name: 'Блоки', code: 'blocks',
    rules: [{ id: 'lines@3', min: '0', max: '' }] }
  const schema = compileWidget({
    ...draft, members: [...draft.members, { publicId: 'blocks', version: '5', definition: outer }],
  }, [asTarget('text@1', heading), asTarget('lines@3', list)])
  assert.equal(schema.types.filter(type => type.kind === 'array').length, 2)
  assert.equal(schema.designer?.types.length, 3)
  const stored: ModelSchemaDto = { id: 'id', modelPublicId: 'widget', version: '1', designer: schema.designer,
    types: [{ id: 'root', code: 'card', kind: 'object', constraints: [], itemTypeId: null, properties: [], enumeration: null }] }
  assert.deepEqual(rootChoices(stored), [{ id: 'root', label: 'Карточка' }])
})

test('usage links retain both published and draft references and preserve the return address', () => {
  const parent: FieldSummary = { ...field, code: 'cards',
    active: { name: 'Карточки', code: 'cards', kind: 'list', rules: [{ id: 'widget@1:card', min: '0', max: '' }] },
    latest: { name: 'Карточки', code: 'cards', kind: 'relationship', targets: ['widget@2:card', 'widget@2:other'] } }
  assert.deepEqual(fieldReferences(row, [parent]).map(l => [l.targetVersion, l.tab]), [['2', 'basic'], ['1', 'rules']])
  const back = '/fields?field=text&tab=usage'
  const url = new URL(widgetAddress({ widget: 'widget', version: '1', q: '', back }), 'http://localhost')
  assert.equal(url.searchParams.get('back'), back)
  assert.equal(url.searchParams.has('q'), false)
})
