import type { PageSummary } from '../page-builder/contracts.ts'
import { validCode, validLabel } from '../schema/validate-designer.ts'
import type { SiteDefinition, SiteNode, SiteSummary } from './contracts.ts'

export const siteCodeLength = 128 - 'ordy_site_'.length
export const nodeLimit = 64
export const maxLevels = 12

export function siteInput(site: SiteDefinition): SiteDefinition {
  const nodes = site.nodes.map(({ code, label, publicId, version, parent, slug }) =>
    ({ code, label: label.trim(), publicId, version, parent, slug }))
  return { code: site.code, name: site.name.trim(), nodes }
}

export function siteTree(nodes: SiteNode[]) {
  const children = new Map<string | null, SiteNode[]>()
  for (const node of nodes) {
    const group = children.get(node.parent) ?? []
    group.push(node)
    children.set(node.parent, group)
  }

  const rows: { node: SiteNode; path: string; depth: number }[] = []
  const seen = new Set<string>()
  function visit(parent: string | null, prefix: string, depth: number) {
    for (const node of children.get(parent) ?? []) {
      if (seen.has(node.code)) continue
      seen.add(node.code)
      const path = parent === null ? '/' : prefix + '/' + node.slug
      rows.push({ node, path, depth })
      visit(node.code, parent === null ? '' : path, depth + 1)
    }
  }
  visit(null, '', 0)
  return rows
}

export function nodeCodeIssue(nodes: SiteNode[], code: string, current?: string) {
  if (!validCode(code, 128)) return 'Начните код со строчной латинской буквы. Используйте строчные латинские буквы, цифры и подчёркивание.'
  if (code === 'site_name' || code === 'domain') return 'Этот код зарезервирован для свойств сайта.'
  if (nodes.some(node => node.code === code && node.code !== current)) return 'Такой код уже есть в дереве сайта.'
  return ''
}

export function siteIssue(site: SiteDefinition, catalog: SiteSummary[], owner: string) {
  if (!validLabel(site.name.trim())) return 'Укажите название типа сайта до 160 символов.'
  if (!validCode(site.code, siteCodeLength)) return 'Начните код API со строчной латинской буквы. Используйте строчные латинские буквы, цифры и подчёркивание.'
  if (catalog.some(item => item.code === site.code && item.publicId !== owner)) return 'Код типа сайта уже занят. Укажите другой код.'
  const nodes = site.nodes
  if (!nodes.length) return 'Добавьте главную страницу из каталога.'
  if (nodes.length > nodeLimit) return 'Добавьте не более ' + nodeLimit + ' страниц.'
  if (nodes.filter(n => n.parent === null).length !== 1) return 'Выберите одну главную страницу.'
  const codes = new Set<string>()
  const paths = new Set<string>()
  for (const [index, node] of nodes.entries()) {
    if (!validLabel(node.label.trim())) return 'Укажите название страницы №' + (index + 1) + ' до 160 символов.'
    const prefix = '«' + node.label + '». '
    if (!node.publicId || !node.version) return prefix + 'Выберите опубликованную страницу.'
    const codeError = nodeCodeIssue([], node.code)
    if (codeError) return prefix + codeError
    if (codes.has(node.code)) return prefix + 'Укажите уникальный код страницы.'
    codes.add(node.code)
    if (node.parent === null && node.slug) return 'У главной страницы должен быть адрес /.'
    if (node.parent !== null && (node.slug.length > 80 || !/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(node.slug))) {
      return prefix + 'Укажите часть адреса до 80 символов. Используйте строчные латинские буквы, цифры и дефис между словами.'
    }
    const key = node.parent + '/' + node.slug
    if (paths.has(key)) return prefix + 'Адрес занят. Укажите другую часть адреса.'
    paths.add(key)
  }
  const tree = siteTree(nodes)
  if (tree.length !== nodes.length) return 'Проверьте родителей страниц. Все страницы должны быть связаны с главной без циклов.'
  if (tree.some(row => row.depth >= maxLevels)) return 'В дереве сайта может быть до ' + maxLevels + ' уровней.'
  return ''
}

export function newNode(nodes: SiteNode[], page: PageSummary, parent: string | null): SiteNode {
  if (!page.activeVersion) throw new Error('Сначала опубликуйте страницу.')
  if (!validCode(page.code, 118)) throw new Error('Проверьте код типа страницы.')
  let code = page.code
  let number = 1
  while (nodeCodeIssue(nodes, code)) code = page.code.slice(0, 120) + '_' + ++number
  const label = page.activeName ?? page.name
  const base = code.replace(/_+/g, '-').slice(0, 76).replace(/-+$/, '')
  let slug = base
  let suffix = 1
  while (nodes.some(item => item.parent === parent && item.slug === slug)) slug = base + '-' + ++suffix
  return { code, label: number === 1 ? label : label.slice(0, 156).trimEnd() + ' ' + number,
    publicId: page.publicId, version: page.activeVersion, parent, slug: parent === null ? '' : slug }
}

export function renameNode(nodes: SiteNode[], from: string, to: string) {
  if (nodeCodeIssue(nodes, to, from) || !nodes.some(node => node.code === from)) return nodes
  return nodes.map(node => node.code === from ? { ...node, code: to }
    : node.parent === from ? { ...node, parent: to } : node)
}

export function makeHome(nodes: SiteNode[], code: string) {
  const old = nodes.find(node => node.parent === null)
  const next = nodes.find(node => node.code === code)
  if (!old || !next || old === next) return nodes
  const oldCode = old.code
  const nextCode = next.code
  function swap(key: string | null) {
    if (key === oldCode) return nextCode
    if (key === nextCode) return oldCode
    return key
  }
  return nodes.map(node => {
    const content = node === old ? next : node === next ? old : node
    const parent = swap(node.parent)
    return content === node && node.parent === parent ? node : { ...content, parent, slug: node.slug }
  })
}

export function siblings(nodes: SiteNode[], current: SiteNode) {
  return nodes.filter(item => item.parent === current.parent)
}

export function moveNode(nodes: SiteNode[], current: SiteNode, direction: -1 | 1) {
  const group = siblings(nodes, current)
  const other = group[group.indexOf(current) + direction]
  if (!other || !nodes.includes(current)) return nodes
  return nodes.map(item => item === current ? other : item === other ? current : item)
}

export function allowedParents(nodes: SiteNode[], current: SiteNode) {
  if (current.parent === null) return []
  const tree = siteTree(nodes)
  const start = tree.findIndex(row => row.node.code === current.code)
  if (start < 0) return []
  const level = tree[start].depth
  let end = start + 1
  let height = 1
  while (end < tree.length && tree[end].depth > level) {
    height = Math.max(height, tree[end].depth - level + 1)
    end++
  }
  return tree.filter(({ depth }, index) => (index < start || index >= end) && depth + height < maxLevels)
}

export function removeNode(nodes: SiteNode[], current: SiteNode) {
  if (!nodes.includes(current) || (current.parent === null && nodes.length > 1)) return nodes
  const children = nodes.filter(node => node.parent === current.code).map(node => ({ ...node, parent: current.parent }))
  return nodes.flatMap(node => node === current ? children : node.parent === current.code ? [] : [node])
}

export function sitePlacements(rows: SiteSummary[], pageId: string) {
  return rows.flatMap(site => {
    const versions = [{ name: site.name, version: site.latestVersion, nodes: site.nodes }]
    if (site.activeNodes && site.activeVersion && site.activeVersion !== site.latestVersion) {
      versions.push({ name: site.activeName ?? site.name, version: site.activeVersion, nodes: site.activeNodes })
    }
    return versions.flatMap(({ name, version, nodes }) => siteTree(nodes)
      .filter(({ node }) => node.publicId === pageId)
      .map(({ node, path }) => ({ site: site.publicId, name, version, node, path })))
  })
}
