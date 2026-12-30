import assert from 'node:assert/strict'
import test from 'node:test'
import type { Blueprint, RegionRule } from '../src/modules/content/builder/contracts.ts'
import { bindBlueprint, regionRows, reorderSkeleton } from '../src/modules/content/builder/structure.ts'
import type { DraftNode, ModelSchemaDto, ObjectDraft, TypeSchemaDto } from '../src/modules/content/contracts.ts'
import { createDraft, getReplacements, linkInstance, toValueInput, validateDraft, withDraftChanges } from '../src/modules/content/draft.ts'
import {
  availableTypes, movePlacement, newPlacement, placements, removePlacement, savePlacement,
} from '../src/modules/content/instances/model.ts'
import type { ChildType } from '../src/modules/content/instances/model.ts'
import { pagePathIssue } from '../src/modules/content/instances/path.ts'

function childRule(code: string, required = false, unique = false, kind: Blueprint['kind'] = 'widget'): ChildType {
  const target: Blueprint = { code, kind, name: code, fields: [], conditions: [], children: [], min: 0, max: 0 }
  return { publicId: code, version: '4', typeCode: 'nested_' + code, required, unique, target }
}

const poll = childRule('poll', true, true)
const text = childRule('text_block')
const page = childRule('article', true, false, 'page')
const main: RegionRule = { code: 'children', name: 'Страницы', width: 12, children: [page], min: 1, max: 20 }
const side: RegionRule = { code: 'side', name: 'Виджеты', width: 4, children: [poll, text], min: 1, max: 3 }

function type(code: string, kind: TypeSchemaDto['kind'], itemTypeId: string | null = null): TypeSchemaDto {
  return { code, id: code, kind, properties: [], itemTypeId, constraints: [], enumeration: null }
}

const pageItem = type('page_item', 'object')
pageItem.properties.push({ code: 'path', id: 'address', typeDefinitionId: 'string', isRequired: true, constraints: [] })
const schema: ModelSchemaDto = {
  id: '1', version: '1', modelPublicId: 'site',
  types: [
    type('pages', 'array', pageItem.id), pageItem, type('string', 'text'),
    type('widgets', 'array', 'widget_item'), type('widget_item', 'object'),
    ...[poll, text, page].map(rule => type(rule.typeCode, 'object')),
  ],
}
const site: ObjectDraft = { typeId: 'site', kind: 'object', properties: {
  children: { typeId: 'pages', kind: 'array', items: [] },
  side: { typeId: 'widgets', kind: 'array', items: [] },
} }

function append(parent: ObjectDraft, region: RegionRule, rule: ChildType) {
  const entry = newPlacement(schema, parent, region, rule)
  return savePlacement(parent, region, placements(parent, region).length, entry)
}

test('type choices reserve space for required entries and suppress repeated unique types', () => {
  const first = append(site, side, text)
  const second = append(first, side, text)
  const full = append(second, side, poll)
  assert.deepEqual(availableTypes(side, placements(first, side)), [poll, text])
  assert.deepEqual(availableTypes(side, placements(second, side)), [poll])
  assert.deepEqual(availableTypes(side, placements(full, side)), [])
  assert.deepEqual(availableTypes(side, placements(removePlacement(full, side, 1), side)), [text])
})

test('moving an item only changes its own region and keeps the original order in the previous version', () => {
  const original = append(append(append(site, main, page), side, poll), side, text)
  const moved = movePlacement(original, side, 1, 0)
  assert.equal(moved.properties.children, original.properties.children)
  assert.deepEqual(placements(original, side).map(item => item.rule), [poll, text])
  assert.deepEqual(placements(moved, side).map(item => item.rule), [text, poll])
  assert.equal(placements(moved, side)[0].child, placements(original, side)[1].child)
  assert.equal(movePlacement(original, side, 0, -1), original)
})

test('page address belongs to the site placement, including when a shared page is selected', () => {
  const first = newPlacement(schema, site, main, page)
  assert.equal(first.path?.value, '/')
  const shared = { publicId: 'global', name: 'Новости', version: '2', rootValueId: '33', isPublished: true }
  const linked = savePlacement(site, main, 0, { ...first, child: linkInstance(first.child, shared) })
  assert.equal(newPlacement(schema, linked, main, page).path?.value, '')
  assert.deepEqual(toValueInput(linked).properties?.children.items?.[0].properties, {
    path: { value: '/' }, article: { instancePublicId: 'global' },
  })
  assert.equal(placements(removePlacement(linked, main, 0), main).length, 0)
  assert.equal(placements(linked, main)[0].child.instanceRef?.publicId, 'global')
})

test('a static widget is marked on its child value, not on the placement or parent', () => {
  const original = append(site, side, text)
  const entry = placements(original, side)[0]
  const next = savePlacement(original, side, 0, { ...entry, child: { ...entry.child, makeStatic: true } })
  const value = toValueInput(next)
  assert.equal(value.properties?.side.items?.[0].properties?.text_block.makeStatic, true)
  assert.ok(!value.makeStatic)
  assert.ok(!value.properties?.side.items?.[0].makeStatic)
  assert.ok(!placements(original, side)[0].child.makeStatic)
})

test('page paths allow the home page and nested lowercase slugs only', () => {
  for (const path of ['/', '/news', '/news/dec-12', '/a'.repeat(12), '/' + 'a'.repeat(80)]) {
    assert.equal(pagePathIssue(path), null, path)
  }
  for (const path of ['', 'news', '//', '/News', '/a-', '/a--b', '/a/', '/a b', '/a/..', '/a'.repeat(13),
    '/' + 'a'.repeat(81), ('/' + 'a'.repeat(75)).repeat(7)]) {
    assert.ok(pagePathIssue(path), path)
  }
})

function objectType(code: string, fields: Record<string, string>, optional: string[] = []) {
  const descriptor = type(code, 'object')
  descriptor.properties = Object.entries(fields).map(([name, typeDefinitionId]) => ({
    id: name, code: name, typeDefinitionId, constraints: [], isRequired: !optional.includes(name),
  }))
  return descriptor
}

function saved(value: DraftNode, sourceId = 'root'): DraftNode {
  if (value.kind === 'array') {
    return { kind: value.kind, typeId: value.typeId, sourceId, items: value.items.map((row, i) => saved(row, sourceId + '/' + i)) }
  }
  if (value.kind === 'object') {
    const properties = Object.fromEntries(Object.entries(value.properties).map(([key, row]) => [key, saved(row, sourceId + '/' + key)]))
    return { kind: value.kind, typeId: value.typeId, sourceId, properties }
  }
  return { kind: value.kind, typeId: value.typeId, sourceId, value: value.value }
}

function nestedSite() {
  const vote = childRule('vote', true, true)
  vote.target.fields.push({ kind: 'text', code: 'question', name: 'Вопрос', required: true, initial: 'Какой раздел выбрать?' })
  const article = childRule('article', true, false, 'page')
  const body: RegionRule = { ...main, width: 8, name: 'Основная', children: [vote] }
  const sidebar: RegionRule = { ...side, children: [{ ...vote, required: false }], min: 0 }
  article.target = { ...article.target, min: 1, max: 3, allowLayout: true, children: [vote], regions: [body, sidebar] }
  const pages = { ...main, children: [article] }
  const blueprint: Blueprint = {
    code: 'site', kind: 'site', name: 'Сайт', min: 1, max: 20,
    children: [article], fields: [], conditions: [], regions: [pages],
  }
  const model = bindBlueprint({
    ...schema, designer: { blueprint, types: [], editors: [], areas: [], blocks: [] },
    types: [
      objectType('site', { children: 'pages', skeleton: 'layout' }),
      objectType(article.typeCode, { children: 'widgets', side: 'widgets', skeleton: 'layout' }),
      objectType(vote.typeCode, { question: 'string' }),
      objectType('page_item', { path: 'string', article: article.typeCode }, ['article']),
      objectType('widget_item', { vote: vote.typeCode }, ['vote']),
      objectType('region', { key: 'string', width: 'number' }),
      type('pages', 'array', 'page_item'), type('widgets', 'array', 'widget_item'),
      type('layout', 'array', 'region'), type('string', 'text'), type('number', 'integer'),
    ],
  })
  const root = createDraft(model, 'site')
  assert.equal(root.kind, 'object')
  const entry = newPlacement(model, root, pages, article)
  assert.ok(validateDraft(entry.child, model).some(issue => issue.path === '/children'))
  const widget = newPlacement(model, entry.child, body, vote)
  const child = savePlacement(entry.child, body, 0, widget)
  const original = saved(savePlacement(root, pages, 0, { ...entry, child }))
  assert.equal(original.kind, 'object')
  assert.deepEqual(validateDraft(original, model), [])
  return { original, model, pages, body, article: placements(original, pages)[0] }
}

test('marking a previously saved nested widget as static emits its full values without editing a field', () => {
  const { original, pages, body, article } = nestedSite()
  const widget = placements(article.child, body)[0]
  const promoted = withDraftChanges(widget.child, { ...widget.child, makeStatic: true })
  const child = savePlacement(article.child, body, 0, { ...widget, child: promoted })
  const changed = savePlacement(original, pages, 0, { ...article, child })
  assert.deepEqual(getReplacements(original, changed), [{
    path: '/children/0/article/children/0/vote',
    value: { makeStatic: true, properties: { question: { value: 'Какой раздел выбрать?' } } },
  }])
})

test('reordering and resizing nested regions keeps unaffected values in the saved graph', () => {
  const { original, model, pages, article } = nestedSite()
  const skeleton = article.child.properties.skeleton
  assert.equal(skeleton.kind, 'array')
  const [body, sidebar] = regionRows(article.rule.target, skeleton)
  const layout = reorderSkeleton(skeleton, [{ ...sidebar, width: 3 }, body])
  const properties = { ...article.child.properties, skeleton: layout }
  const child = withDraftChanges(article.child, { ...article.child, properties })
  const changed = savePlacement(original, pages, 0, { ...article, child })
  assert.deepEqual(validateDraft(changed, model), [])
  const prefix = '/children/0/article/skeleton'
  assert.deepEqual(getReplacements(original, changed), [{
    path: prefix,
    value: { items: [
      { properties: { key: { reuseValueId: 'root' + prefix + '/1/key' }, width: { value: '3' } } },
      { reuseValueId: 'root' + prefix + '/0' },
    ] },
  }])
  const serialized = toValueInput(changed).properties?.children.items?.[0].properties?.article.properties
  assert.equal(serialized?.children.reuseValueId, 'root/children/0/article/children')
  assert.equal(serialized?.skeleton.items?.[0].properties?.width.value, '3')
})
