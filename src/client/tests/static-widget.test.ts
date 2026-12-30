import assert from 'node:assert/strict'
import test from 'node:test'
import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { InstanceList, InstanceTabs } from '../src/modules/content/components/InstanceTabs.tsx'
import { SiteFields } from '../src/modules/content/components/SiteFields.tsx'
import type {
  ContentValueDto, ModelSchemaDto, ObjectDraft, StaticInstanceDto, TypeSchemaDto,
} from '../src/modules/content/contracts.ts'
import {
  createDraft, draftEquals, draftFromGraph, getReplacements, linkInstance, toValueInput, unlinkInstance,
  validateDraft, withDraftChanges,
} from '../src/modules/content/draft.ts'
import { widgetFieldStates, instanceFocusPath } from '../src/modules/content/widgets/runtime.ts'

function type(code: string, kind: TypeSchemaDto['kind'], fields: Record<string, string> = {}): TypeSchemaDto {
  const properties = Object.entries(fields).map(([name, typeDefinitionId]) => ({
    id: name, code: name, typeDefinitionId, constraints: [], isRequired: true,
  }))
  return { id: code, code, kind, properties, constraints: [], enumeration: null, itemTypeId: null }
}

const widget = type('poll', 'object', { question: 'text' })
const slot = {
  code: 'survey', publicId: 'poll-type', typeCode: widget.code, label: 'Опрос', version: '2', width: 12,
  conditions: [{ source: 'question', field: 'details', effect: 'show' as const, value: 'Да' }],
}
const page = type('article', 'object', { survey: 'poll' })
const site = type('site', 'object', { home: 'article', news: 'article' })
const designer = { types: [], editors: [], areas: [], blocks: [] }
const pageSchema: ModelSchemaDto = {
  id: 'page', version: '1', modelPublicId: 'article-type', types: [page, widget, type('text', 'text')],
  designer: { ...designer, page: { code: page.code, name: 'Статья', slots: [slot] } },
}
const siteSchema: ModelSchemaDto = {
  ...pageSchema, id: 'site', modelPublicId: 'site-type', types: [site, ...pageSchema.types],
  designer: { ...designer, site: {
    code: site.code, name: 'Сайт', nodes: ['home', 'news'].map((code, index) => ({
      code, label: code, publicId: 'article-type', version: '1', typeCode: page.code,
      parent: index ? 'home' : null, slug: index ? code : '', slots: [slot],
    })),
  } },
}
const published: StaticInstanceDto = { publicId: 'first', name: 'Общий опрос', version: '3', rootValueId: '42', isPublished: true }
const another = { ...published, publicId: 'another' }
const local: ObjectDraft = { kind: 'object', typeId: widget.id, properties: {
  question: { kind: 'text', typeId: 'text', value: 'Собственный вопрос' },
} }

function article(survey: ObjectDraft): ObjectDraft {
  return { kind: 'object', typeId: page.id, properties: { survey } }
}

function journal(home: ObjectDraft, news: ObjectDraft): ObjectDraft {
  return { kind: 'object', typeId: site.id, properties: { home: article(home), news: article(news) } }
}

function graph(instance: StaticInstanceDto | null) {
  const values = new Map<string, ContentValueDto>()
  values.set('1', { id: '1', typeDefinitionId: page.id, literal: null, items: [], properties: [
    { propertyDefinitionId: 'survey', code: 'survey', valueId: '2' },
  ] })
  values.set('2', {
    id: '2', typeDefinitionId: 'poll', instancePublicId: published.publicId, instance, properties: [], items: [], literal: null,
  })
  return values
}

test('linking the same widget from multiple pages serializes just its identity and bypasses local conditions', () => {
  const linked = linkInstance(local, published)
  assert.deepEqual(validateDraft(article(linked), pageSchema), [])
  assert.deepEqual(validateDraft(journal(linked, linked), siteSchema), [])
  assert.equal(widgetFieldStates(pageSchema, widget, linked, ['survey']), undefined)
  const input = { properties: { survey: { instancePublicId: 'first' } } }
  assert.deepEqual(toValueInput(journal(linked, linked)), { properties: { home: input, news: input } })
  assert.deepEqual(getReplacements(article(local), article(linked)), [
    { path: '/survey', value: { instancePublicId: 'first' } },
  ])
  assert.equal(validateDraft(linked, pageSchema)[0].path, '')
})

test('replacing one site widget is atomic, leaves other links alone and preserves unsaved local edits on unlink', () => {
  const first = linkInstance(local, published)
  const second = linkInstance(first, another)
  assert.deepEqual(getReplacements(journal(first, first), journal(first, second)), [
    { path: '/news/survey', value: { instancePublicId: 'another' } },
  ])
  assert.equal(unlinkInstance(second, siteSchema, 2), local)
  const optional: ObjectDraft = { kind: 'object', typeId: 'poll', properties: {} }
  assert.deepEqual(getReplacements(first, optional), [{ path: '', value: { properties: {} } }])
  assert.deepEqual(getReplacements(optional, first), [{ path: '', value: { instancePublicId: 'first' } }])
})

test('published changes resolve from the graph without altering the page or following another item’s values', () => {
  const first = draftFromGraph('1', graph(published), pageSchema)
  const later = draftFromGraph('1', graph({ ...published, name: 'Новый опрос', version: '4', rootValueId: '65' }), pageSchema)
  assert.ok(first.kind === 'object' && later.kind === 'object')
  const node = later.properties.survey
  assert.ok(node.kind === 'object')
  assert.equal(node.instanceRef?.published?.version, '4')
  assert.ok(draftEquals(first, later))
  assert.deepEqual(getReplacements(first, later), [])
  assert.deepEqual(toValueInput(node), { reuseValueId: '2' })
  const changed = linkInstance(node, another)
  assert.deepEqual(toValueInput(changed), { instancePublicId: 'another' })
  assert.deepEqual(toValueInput(linkInstance(changed, published)), { reuseValueId: '2' })
  const detached = unlinkInstance(node, pageSchema, 1)
  assert.ok(draftEquals(detached, createDraft(pageSchema, widget.id)))
  assert.deepEqual(toValueInput(detached), { properties: { question: { value: '' } } })
})

test('unpublished references in saved drafts are located on the correct page and can be replaced', () => {
  const draft = draftFromGraph('1', graph(null), pageSchema)
  assert.ok(draft.kind === 'object')
  assert.deepEqual(validateDraft(draft, pageSchema).map(issue => issue.path), ['/survey'])
  const node = draft.properties.survey
  assert.ok(node.kind === 'object')
  const document = { ...journal(local, node), sourceId: '101' }
  assert.deepEqual(validateDraft(document, siteSchema).map(issue => issue.path), ['/news/survey'])
  const replacement = withDraftChanges(draft, article(linkInstance(node, another)))
  assert.deepEqual(validateDraft(replacement, pageSchema), [])
  assert.deepEqual(getReplacements(draft, replacement), [{ path: '/survey', value: { instancePublicId: 'another' } }])
  assert.throws(() => draftFromGraph('1', graph(another), pageSchema), /Ссылка/)
})

test('usage navigation resolves the exact widget and opens its page even when another page has the same slot', () => {
  const focus = instanceFocusPath(siteSchema, 'news', 'survey')
  assert.deepEqual(focus, ['news', 'survey'])
  assert.deepEqual(instanceFocusPath(pageSchema, null, 'survey'), ['survey'])
  assert.equal(instanceFocusPath(siteSchema, null, 'survey'), undefined)
  assert.equal(instanceFocusPath(siteSchema, 'unknown', 'survey'), undefined)
  assert.equal(instanceFocusPath(siteSchema, 'news', 'missing'), undefined)

  const current: string[] = []
  const markup = renderToStaticMarkup(createElement(SiteFields, {
    site: siteSchema.designer!.site!, initialPage: focus[0], value: journal(local, linkInstance(local, published)),
    disabled: false, issues: [], change: () => assert.fail('Navigation changed the draft'),
    renderPage(node) { current.push(node.code); return node.code },
  }))
  assert.ok(markup.includes('<h3>Страницы</h3>'))
  assert.deepEqual(current, ['news'])
})

test('a site links a published page, restores its nested local links on cancel and keeps other pages intact', () => {
  const pageItem = { ...published, publicId: 'page-instance', name: 'Публикация' }
  const embedded = linkInstance(local, published)
  const original = journal(embedded, local)
  const home = original.properties.home
  assert.ok(home.kind === 'object')
  const shared = linkInstance(home, pageItem)
  const changed = withDraftChanges(original, { ...original, properties: { ...original.properties, home: shared } })
  assert.deepEqual(validateDraft(changed, siteSchema), [])
  assert.deepEqual(getReplacements(original, changed), [{ path: '/home', value: { instancePublicId: 'page-instance' } }])
  assert.deepEqual(toValueInput(changed).properties?.home, { instancePublicId: 'page-instance' })
  assert.equal(unlinkInstance(shared, siteSchema, 1), home)
  assert.deepEqual(instanceFocusPath(siteSchema, 'home', null), ['home'])
  assert.equal(instanceFocusPath(pageSchema, 'home', null), undefined)
  assert.equal(instanceFocusPath(siteSchema, 'unknown', null), undefined)
})

test('an unpublished page reports its own error without validating widgets inside that page', () => {
  const home = linkInstance(article(local), { ...published, isPublished: false })
  const value = journal(local, local)
  const saved = { ...value, sourceId: '10', properties: { ...value.properties, home } }
  assert.deepEqual(validateDraft(saved, siteSchema).map(issue => issue.path), ['/home'])
})

test('instance tabs keep local fields mounted while the list opens only for the static tab', () => {
  function render(active: 'new' | 'static') {
    return renderToStaticMarkup(createElement(InstanceTabs, {
      active, label: 'Опрос', onChange: () => assert.fail('Unexpected tab selection'),
      newPanel: createElement('input', { defaultValue: 'Сохранённый вопрос' }),
    }, createElement('div', null, 'Список экземпляров')))
  }
  const editing = render('new')
  assert.ok(editing.includes('role="tablist" aria-label="Опрос"'))
  assert.match(editing, /aria-selected="true"[^>]*>Новый<\/button>/)
  assert.ok(!editing.includes('Список экземпляров'))
  const browsing = render('static')
  assert.match(browsing, /aria-selected="true"[^>]*>Статические<\/button>/)
  assert.ok(browsing.includes('value="Сохранённый вопрос"'))
  assert.ok(browsing.includes('Список экземпляров'))
  const ids = [...browsing.matchAll(/aria-controls="([^"]+)"/g)]
  assert.equal(ids.length, 2)
  for (const [, id] of ids) assert.ok(browsing.includes('id="' + id + '"'))
})

test('links to consuming objects are independent of the static instance selection button', () => {
  const markup = renderToStaticMarkup(createElement(InstanceList<StaticInstanceDto>, {
    items: [published, { ...another, isPublished: false }], selectedId: published.publicId,
    detail: item => 'Виджет ' + item.name,
    renderUsage: item => createElement('a', { href: '?item=' + item.publicId }, 'Где используется'),
    onSelect: () => assert.fail('Unexpected instance selection'),
  }))
  assert.ok(markup.includes('type="search"'))
  assert.equal(markup.match(/aria-current="true"/g)?.length, 1)
  assert.equal(markup.match(/Черновик/g)?.length, 1)
  assert.equal(markup.match(/<\/button><a href=/g)?.length, 2)
  assert.ok(markup.includes('Виджет Общий опрос'))
})
