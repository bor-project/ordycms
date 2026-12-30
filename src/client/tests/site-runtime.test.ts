import assert from 'node:assert/strict'
import test from 'node:test'
import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { SiteFields } from '../src/modules/content/components/SiteFields.tsx'
import type { DraftNode, ModelSchemaDto, ObjectDraft, TypeSchemaDto } from '../src/modules/content/contracts.ts'
import { sitePropertyIssue } from '../src/modules/content/components/site-metadata.ts'
import { getReplacements, toValueInput, validateDraft, withDraftChanges } from '../src/modules/content/draft.ts'
import { createMaterialDraft, rootChoices } from '../src/modules/content/layout/model.ts'
import type { PageSlot } from '../src/modules/content/page-builder/contracts.ts'
import type { SiteNode } from '../src/modules/content/site-builder/contracts.ts'
import { siteTree } from '../src/modules/content/site-builder/model.ts'
import { pageSlotAt, pageSlots, widgetFieldStates } from '../src/modules/content/widgets/runtime.ts'

function type(code: string, kind: TypeSchemaDto['kind']): TypeSchemaDto {
  return { id: 'id_' + code, code, kind, constraints: [], properties: [], itemTypeId: null, enumeration: null }
}

function property(code: string, target: TypeSchemaDto, isRequired = true) {
  return { id: 'property_' + code, code, typeDefinitionId: target.id, isRequired, constraints: [] }
}

const site = type('journal', 'object')
const page = type('article', 'object')
const widget = type('card', 'object')
const flag = type('flag', 'boolean')
const text = type('text', 'text')
const slot: PageSlot = {
  code: 'hero', label: 'Заголовок', width: 12, publicId: 'w', version: '2', typeCode: widget.code,
  conditions: [{ source: 'visible', field: 'caption', effect: 'show', value: 'true' }],
}
const nodes: SiteNode[] = ['home', 'news', 'story'].map((code, index, entries) => ({
  code, label: code, publicId: 'p', version: '3', typeCode: page.code, slots: [slot],
  parent: index ? entries[index - 1] : null, slug: index ? code : '',
}))
site.properties = [property('site_name', text), property('domain', text), ...nodes.map(node => property(node.code, page))]
page.properties = [property(slot.code, widget)]
widget.properties = [property('visible', flag), {
  ...property('caption', text, false), field: { name: 'Заголовок', code: 'caption', kind: 'text', required: true },
}]
const schema: ModelSchemaDto = {
  id: 'model', version: '1', modelPublicId: 'site', types: [site, page, widget, flag, text],
  designer: {
    editors: [], areas: [], blocks: [], site: { code: site.code, name: 'Журнал', nodes },
    types: [site, page, widget].map(type => ({
      code: type.code, role: type === widget ? 'element' : 'document', label: type.code, children: [], compositions: [], tabs: [],
    })),
  },
}

function string(value: string): DraftNode { return { kind: 'text', typeId: text.id, value } }

function card(visible: boolean, caption?: string): ObjectDraft {
  const properties: Record<string, DraftNode> = { visible: { kind: 'boolean', typeId: flag.id, value: visible } }
  if (caption !== undefined) properties.caption = string(caption)
  return { kind: 'object', typeId: widget.id, properties }
}

function article(hero: ObjectDraft): ObjectDraft {
  return { kind: 'object', typeId: page.id, properties: { hero } }
}

function journal(replacements: Record<string, DraftNode> = {}): ObjectDraft {
  return { kind: 'object', typeId: site.id, properties: {
    site_name: string('Новости'), domain: string('example.org'),
    home: article(card(false)), news: article(card(false)), story: article(card(false)), ...replacements,
  } }
}

test('site instance initializes all page placements and exposes only its own root', () => {
  assert.deepEqual(rootChoices(schema), [{ id: site.id, label: 'Журнал' }])
  const session = createMaterialDraft(schema, '')
  assert.ok(session?.draft.kind === 'object')
  assert.equal(session.layout, null)
  assert.deepEqual(session.draft, journal({ site_name: string(''), domain: string('') }))
  assert.notEqual(session.draft.properties.home, session.draft.properties.story)
  assert.deepEqual(validateDraft(session.draft, schema).map(issue => issue.path), ['/site_name', '/domain'])
  assert.deepEqual(siteTree(nodes).map(entry => entry.path), ['/', '/news', '/news/story'])
  assert.deepEqual(pageSlots(schema, page, ['story']), [slot])
  assert.equal(pageSlots(schema, page, ['news', 'story']), undefined)
})

test('site name and lowercase DNS labels are validated only on the site root', () => {
  for (const invalid of ['', ' ', ' x', 'x ', 'x'.repeat(161)]) {
    assert.ok(sitePropertyIssue('site_name', invalid))
  }
  assert.equal(sitePropertyIssue('site_name', 'С'.repeat(160)), '')
  for (const invalid of ['', 'a', 'news..org', '.org', 'a.', 'ab-.org', '-a.org', 'a.b-c-', 'a_b.org', 'Foo.org',
    'example.org ', 'пример.рф', 'https://a.org', 'a.org/path', 'a.org:8080', 'a'.repeat(64) + '.org', 'a.'.repeat(127) + 'b']) {
    assert.ok(sitePropertyIssue('domain', invalid), invalid)
  }
  for (const valid of ['a.b', 'a-1.example.org', 'a'.repeat(63) + '.org', 'a.'.repeat(126) + 'b']) {
    assert.equal(sitePropertyIssue('domain', valid), '')
  }
  const bad = journal({ site_name: string(' '), domain: string('a.org:8080') })
  assert.deepEqual(validateDraft(bad, schema).map(issue => issue.path), ['/site_name', '/domain'])
  assert.deepEqual(validateDraft(bad, { ...schema, designer: undefined }), [])
})

test('conditional fields stay independent across repeated pages with the same widget', () => {
  assert.equal(pageSlotAt(schema, widget, ['story', 'hero']), slot)
  assert.equal(pageSlotAt(schema, widget, ['hero']), undefined)
  assert.equal(pageSlotAt(schema, widget, ['unknown', 'hero']), undefined)
  assert.deepEqual(widgetFieldStates(schema, widget, card(true), ['home', 'hero'])?.get('caption'), { visible: true, required: true })
  assert.deepEqual(widgetFieldStates(schema, widget, card(false), ['story', 'hero'])?.get('caption'), { visible: false, required: false })
  const invalid = journal({ home: article(card(true, 'Портал')), story: article(card(true)) })
  assert.deepEqual(validateDraft(invalid, schema).map(issue => issue.path), ['/story/hero/caption'])
  assert.deepEqual(validateDraft(journal({ story: article(card(true, 'Новость')) }), schema), [])
})

test('saving a child page changes only its own branch and retains the other pages', () => {
  const home = { ...article(card(true, 'Введение')), sourceId: '10' }
  const story = { ...article(card(true, 'Новость')), sourceId: '20' }
  const before = { ...journal({ home, story }), sourceId: '1' }
  const changedStory = withDraftChanges(story, article(card(true, 'Репортаж')))
  const after = withDraftChanges(before, journal({ home, story: changedStory }))
  assert.deepEqual(getReplacements(before, after), [{ path: '/story/hero/caption', value: { value: 'Репортаж' } }])
  assert.deepEqual(toValueInput(after).properties?.home, { reuseValueId: '10' })
})

test('site editor renders the selected page and links every page with its own address and error count', () => {
  const value = journal({ story: article(card(true)) })
  const rendered: string[] = []
  const output = renderToStaticMarkup(createElement(SiteFields, {
    site: schema.designer!.site!, value, disabled: false, issues: validateDraft(value, schema),
    change: () => assert.fail('Unexpected site update'),
    renderPage(node) { rendered.push(node.code); return node.code },
  }))
  assert.deepEqual(rendered, ['home'])
  assert.equal(output.match(/aria-current="page"/g)?.length, 1)
  assert.equal(output.match(/aria-label="Ошибок 1"/g)?.length, 1)
  assert.ok(output.includes('example.org/'))
  assert.ok(output.includes('/news/story'))
})
