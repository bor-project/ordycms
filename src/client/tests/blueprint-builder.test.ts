import assert from 'node:assert/strict'
import test from 'node:test'
import type { Blueprint, BlueprintSummary, ChildRule } from '../src/modules/content/builder/contracts.ts'
import {
  blueprintIssue, changeField, newBlueprint, newField, references, rulesIssue, toBlueprint,
} from '../src/modules/content/builder/model.ts'
import { fieldType } from './field-type.fixture.ts'

const text = fieldType('text', [
  { key: 'format', label: 'Формат', tab: 'basic', order: 30, editor: 'text' },
  { key: 'required', label: 'Обязательно', tab: 'basic', order: 40, editor: 'checkbox' },
  { key: 'min', label: 'Мин.', tab: 'basic', order: 50, editor: 'number' },
  { key: 'max', label: 'Макс.', tab: 'basic', order: 60, editor: 'number' },
])
const flag = fieldType('flag', [
  { key: 'flagStyle', label: 'Вид', tab: 'basic', order: 30, editor: 'text' },
])
const types = [text, flag]
const widget: Blueprint = {
  ...newBlueprint('widget'), code: 'banner', name: 'Баннер',
  fields: [
    { ...newField(flag), name: 'Показывать', code: 'enabled' },
    { ...newField(text), name: 'Заголовок', code: 'title', min: '1', required: true },
  ],
  conditions: [{ source: 'enabled', value: 'true', field: 'title', effect: 'show' }],
}
const pin: ChildRule = { publicId: 'banner', version: '4', required: true, unique: true }
const page: Blueprint = {
  ...newBlueprint('page'), code: 'article', name: 'Статья',
  children: [{ ...pin, typeCode: 'widget_4', target: widget }],
}
const site: Blueprint = {
  ...newBlueprint('site'), code: 'journal', name: 'Журнал', allowLayout: true,
  children: [{ ...pin, publicId: 'article', target: page }],
  regions: [
    { code: 'aside', name: 'Колонка', children: page.children, min: 0, max: 10, width: 4 },
    { ...newBlueprint('site').regions![0], width: 8 },
  ],
}

function issue(value: Blueprint) {
  return blueprintIssue(value, [], '', types)
}

test('type settings are taken from the registry and stored in place', () => {
  assert.deepEqual(newField(text), { name: '', code: '', kind: 'text', format: 'short' })
  const field = { ...widget.fields[1], autocomplete: 'on', name: ' Title ' }
  const saved = toBlueprint({ ...widget, fields: [field] }, types).fields[0]
  assert.deepEqual(saved, { kind: 'text', code: 'title', name: 'Title', format: 'short', required: true, min: '1' })
  assert.match(blueprintIssue(widget, [], '', [text]), /Тип поля недоступен/)
  assert.equal(issue({ ...widget, fields: [] }), 'Добавьте хотя бы одно поле.')
  assert.equal(issue({ ...widget, fields: [newField(text)] }), 'Укажите название поля 1.')
  assert.match(issue({ ...widget, fields: [field, field] }), /занят/)
  assert.match(issue({ ...widget, fields: [{ ...field, max: '0' }] }), /максимум/)
})

test('new versions include fields and their own constraints without inheriting presentation rules', () => {
  const next = changeField(widget, 1, { ...widget.fields[1], code: 'heading' })
  const result = changeField(next, 0, { ...next.fields[0], code: 'visible' })
  const stored = toBlueprint(result, types)
  assert.equal(Object.hasOwn(stored, 'conditions'), false)
  assert.equal(Object.hasOwn(newBlueprint('widget'), 'conditions'), false)
  assert.deepEqual(stored.fields.map(field => field.code), ['visible', 'heading'])
  assert.equal(stored.fields[1].required, true)
  assert.equal(widget.fields[1].code, 'title')
  assert.deepEqual(widget.conditions, [{ source: 'enabled', value: 'true', field: 'title', effect: 'show' }])
  assert.deepEqual(toBlueprint(changeField(next, 0), types).fields, [stored.fields[1]])
})

test('the builder pins allowed versions without serializing nested schemas or concrete instances', () => {
  for (const draft of [widget, page, site]) assert.equal(issue(draft), '')
  assert.deepEqual(toBlueprint(page, types).children, [pin])
  const saved = toBlueprint(site, types)
  assert.deepEqual(saved.children, [{ ...pin, publicId: 'article' }])
  assert.deepEqual(saved.regions?.[0].children, [pin])
  assert.deepEqual(saved.regions?.map(region => [region.code, region.width]), [['aside', 4], ['children', 8]])
  assert.equal(saved.allowLayout, true)
  assert.equal(site.children[0].target, page)
})

test('each list rejects impossible limits, duplicate types and invalid keys', () => {
  assert.match(issue({ ...page, min: 2 }), /повторы/)
  assert.match(issue({ ...site, min: 0 }), /хотя бы одна/)
  assert.match(issue({ ...site, fields: [{ ...widget.fields[0], code: 'domain' }] }), /занят/)
  assert.match(issue({ ...page, children: [pin, { ...pin, version: '5' }] }), /повторяющиеся/)
  assert.match(issue({ ...site, regions: [{ ...site.regions![0], min: 2 }, site.regions![1]] }), /Колонка/)
  assert.match(issue({ ...site, regions: [{ ...site.regions![0], code: 'skeleton' }, site.regions![1]] }), /занят/)
  assert.match(rulesIssue({ min: 0, max: 1, children: [pin, { ...pin, publicId: 'second' }] }), /обязательность/)
  assert.equal(rulesIssue({ min: 2, max: 3, children: [{ ...pin, unique: false }] }), '')
})

test('usage links include the latest draft and distinct published version', () => {
  const summary: BlueprintSummary = {
    publicId: 'article', code: 'article', name: 'Статья', activeName: 'Новости',
    latestVersion: '5', activeVersion: '3', activeSequence: '1', children: ['banner'], activeChildren: ['banner'],
  }
  assert.deepEqual(references([summary], 'banner').map(item => [item.name, item.version]), [['Статья', '5'], ['Новости', '3']])
  assert.deepEqual(references([summary], 'unknown'), [])
  assert.equal(references([{ ...summary, activeVersion: '5' }], 'banner').length, 1)
  assert.equal(references([{ ...summary, children: [] }], 'banner')[0].version, '3')
})

test('region rules preserve a single main area and a twelve-column grid', () => {
  const [sidebar, content] = site.regions!
  assert.match(issue({ ...site, regions: [sidebar] }), /children/)
  assert.match(issue({ ...site, regions: [content, content] }), /children/)
  assert.match(issue({ ...site, regions: [content, { ...sidebar, width: 13 }] }), /ширину/)
  assert.match(issue({ ...site, regions: [content, sidebar, sidebar] }), /занят/)
  assert.match(issue({ ...site, fields: [{ ...widget.fields[0], code: 'aside' }] }), /занят/)
  assert.equal(issue({ ...site, regions: [content, { ...sidebar, width: 1 }] }), '')
})
