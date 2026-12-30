import assert from 'node:assert/strict'
import test from 'node:test'
import { typeAddress } from '../src/modules/content/components/type-directory.ts'
import type { PageSummary } from '../src/modules/content/page-builder/contracts.ts'
import type { SiteDefinition, SiteNode, SiteSummary } from '../src/modules/content/site-builder/contracts.ts'
import {
  allowedParents, makeHome, maxLevels, moveNode, newNode, nodeCodeIssue, nodeLimit, removeNode, renameNode,
  siteInput, siteIssue, sitePlacements, siteTree,
} from '../src/modules/content/site-builder/model.ts'

const article: PageSummary = {
  code: 'story_page', name: 'Черновик', publicId: 'p', slots: [], activeSlots: [],
  activeName: 'Статья', latestVersion: '4', activeVersion: '2', activeSequence: '3',
}

function node(code: string, parent: string | null, slug = code): SiteNode {
  return { code, label: code, publicId: 'p', version: '2', parent, slug: parent === null ? '' : slug }
}

const home = node('home', null)
const news = node('news', 'home')
const weather = node('weather', 'news')
const contact = node('contact', 'home')
const nodes = [home, news, weather, contact]
const draft: SiteDefinition = { name: 'Журнал', code: 'journal', nodes }
const summary: SiteSummary = {
  ...draft, publicId: 's', latestVersion: '2', activeVersion: '1', activeName: 'Журнал v1', activeSequence: '1',
  activeNodes: [{ ...home, version: '1' }],
}
const routes = (items: SiteNode[]) => siteTree(items).map(row => row.path)
const issue = (items: SiteNode[]) => siteIssue({ ...draft, nodes: items }, [], '')

test('placements pin the published version and derive distinct codes and addresses for repeated pages', () => {
  const first = newNode([], article, null)
  const second = newNode([first], article, first.code)
  assert.deepEqual(first, { code: 'story_page', label: 'Статья', publicId: 'p', version: '2', parent: null, slug: '' })
  assert.equal(second.code, 'story_page_2')
  assert.equal(second.slug, 'story-page-2')
  assert.equal(newNode([], { ...article, code: 'domain' }, null).code, 'domain_2')
  assert.throws(() => newNode([], { ...article, activeVersion: null }, null), /опубликуйте/)
  assert.equal(issue([first, second]), '')
  assert.match(siteIssue(draft, [summary], ''), /уже занят/)
  assert.equal(siteIssue(draft, [summary], 's'), '')
})

test('children stay with their parent when reordering branches, levels are independent of array order', () => {
  assert.deepEqual(routes(moveNode(nodes, news, 1)), ['/', '/contact', '/news', '/news/weather'])
  assert.deepEqual(routes([weather, news, home]), ['/', '/news', '/news/weather'])
  assert.deepEqual(routes(nodes), ['/', '/news', '/news/weather', '/contact'])
  assert.deepEqual(allowedParents(nodes, news).map(row => row.node.code), ['home', 'contact'])
  assert.deepEqual(allowedParents(nodes, home), [])
  assert.equal(moveNode(nodes, home, 1), nodes)
})

test('setting a descendant as home exchanges placements, preserves routes and never creates a cycle', () => {
  const exchanged = makeHome(nodes, 'weather')
  assert.equal(siteTree(exchanged)[0].node.code, 'weather')
  assert.equal(exchanged.find(item => item.code === 'home')?.parent, 'news')
  assert.deepEqual(routes(exchanged), routes(nodes))
  assert.equal(issue(exchanged), '')
  assert.deepEqual(makeHome(exchanged, 'home'), nodes)
  assert.equal(removeNode(nodes, home), nodes)
  assert.deepEqual(removeNode([home], home), [])
})

test('renaming updates child links and removal promotes children without deleting pages', () => {
  const changed = renameNode(nodes, 'news', 'articles')
  assert.equal(changed[2].parent, 'articles')
  assert.equal(changed[3], contact)
  assert.deepEqual(routes(changed), routes(nodes))
  assert.equal(renameNode(nodes, 'news', 'contact'), nodes)
  assert.deepEqual(routes(removeNode(nodes, news)), ['/', '/weather', '/contact'])
  assert.ok(nodeCodeIssue(nodes, 'site_name'))
})

test('tree validation rejects orphans, cycles, duplicate and invalid paths, reserved names and excessive depth', () => {
  assert.match(issue([]), /главную/)
  assert.match(issue([home, node('two', null)]), /одну главную/)
  assert.match(issue([home, weather]), /родителей/)
  assert.match(issue([home, weather, { ...news, parent: 'weather' }]), /циклов/)
  assert.match(issue([home, news, node('other', 'home', 'news')]), /Адрес занят/)
  assert.equal(issue([...nodes, node('other', 'contact', 'weather')]), '')
  assert.match(issue([home, news, news]), /уникальный код/)
  assert.match(issue([home, node('domain', 'home')]), /зарезервирован/)
  for (const address of ['', '/test', '../story', 'about-', 'foo--bar', 'a'.repeat(81)]) {
    assert.match(issue([home, { ...news, slug: address }]), /часть адреса/)
  }
  const chain = Array.from({ length: maxLevels }, (_, i) => node('p' + i, i ? 'p' + (i - 1) : null))
  assert.equal(issue(chain), '')
  assert.match(issue([...chain, node('leaf', chain[maxLevels - 1].code)]), /уровней/)
  assert.match(issue(Array(nodeLimit + 1).fill(home)), /не более/)
})

test('write payload omits projections and usages address the exact node in both visible revisions', () => {
  assert.deepEqual(siteInput({ ...summary, nodes: nodes.map(n => ({ ...n, slots: [], typeCode: 'page_1' })) }), draft)
  const links = sitePlacements([summary], 'p')
  assert.deepEqual(links.map(link => link.path), ['/', '/news', '/news/weather', '/contact', '/'])
  assert.equal(links[4].node.version, '1')
  assert.equal(sitePlacements([{ ...summary, activeVersion: '2' }], 'p').length, 4)
  assert.deepEqual(sitePlacements([summary], 'other'), [])
  const back = typeAddress('page', { page: 'p', tab: 'usage' })
  const address = typeAddress('site', { site: 's', focus: links[2].node.code, back })
  const url = new URL(address, 'http://localhost')
  assert.equal(url.pathname, '/site-types')
  assert.equal(url.searchParams.get('focus'), 'weather')
  assert.equal(url.searchParams.get('back'), back)
})
