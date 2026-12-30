import { useState } from 'react'
import { Link } from 'react-router'
import { typeAddress } from '../components/type-directory.ts'
import { slug } from '../fields/contracts.ts'
import { matches } from '../fields/model.ts'
import type { PageSummary } from '../page-builder/contracts.ts'
import type { SiteDefinition, SiteNode } from './contracts.ts'
import { maxLevels, newNode, nodeLimit, siteCodeLength, siteTree } from './model.ts'
import { NodeSettings } from './NodeSettings.tsx'
import { SiteTree } from './SiteTree.tsx'

interface Props {
  draft: SiteDefinition
  pages: PageSummary[]
  creating: boolean
  focus: string
  back: string
  change: (draft: SiteDefinition) => void
}

export function SiteComposition({ draft, pages, creating, focus, back, change }: Props) {
  const { nodes } = draft
  const [picked, setPicked] = useState(focus)
  const [parent, setParent] = useState('')
  const [query, setQuery] = useState('')
  const [limit, setLimit] = useState(30)
  const tree = siteTree(nodes)
  const home = tree[0]?.node
  const current = nodes.find(node => node.code === picked) ?? home
  const candidates = tree.filter(item => item.depth + 1 < maxLevels)
  const target = candidates.find(item => item.node.code === parent)?.node ?? home
  const published = pages.filter(item => item.activeVersion)
  const available = published.filter(item => matches([item.activeName, item.code].join(' '), query))
  const [path, search] = back.split('?')
  const params = new URLSearchParams(search)
  if (current) params.set('focus', current.code)
  const returnTo = path + '?' + params

  function update(next: SiteNode[], selected = current?.code ?? '') {
    change({ ...draft, nodes: next })
    setPicked(selected)
    if (parent && !next.some(node => node.code === parent)) setParent(selected)
  }

  function add(page: PageSummary) {
    const node = newNode(nodes, page, target?.code ?? null)
    update([...nodes, node], node.code)
    setQuery('')
  }

  return <>
    <div className="field-pair">
      <label>Название типа сайта<input autoFocus={creating && !draft.name} maxLength={160} value={draft.name}
        onChange={event => {
          const name = event.target.value
          const auto = creating && (!draft.code || draft.code === slug(draft.name).slice(0, siteCodeLength))
          change({ ...draft, name, code: auto ? slug(name).slice(0, siteCodeLength) : draft.code })
        }} /></label>
      <label>Код API<input maxLength={siteCodeLength} spellCheck={false} readOnly={!creating} value={draft.code}
        onChange={event => change({ ...draft, code: event.target.value })} /></label>
    </div>
    <div className="widget-composition site-composition">
      <section className="widget-members">
        <h2>Дерево сайта <small>{nodes.length}</small></h2>
        {current ? <>
          <SiteTree nodes={nodes} selected={current.code} select={setPicked} />
          <NodeSettings key={current.code} nodes={nodes} node={current}
            page={pages.find(page => page.publicId === current.publicId)} back={returnTo} update={update} />
        </> : <div className="widget-empty">
          <span>Главная страница не выбрана</span>
          {!!published.length && <button className="field-link" type="button"
            onClick={() => document.getElementById('site-page-search')?.focus()}>Выбрать из каталога</button>}
        </div>}
      </section>
      <section className="widget-library">
        <div className="field-line">
          <h2>Каталог страниц</h2>
          <Link className="field-link" to={typeAddress('page', { new: '1', back: returnTo })}>+ Создать страницу</Link>
        </div>
        {target && <label>Добавить в
          <select aria-label="Добавить в" value={target.code} onChange={event => setParent(event.target.value)}>
            {candidates.map(({ node, path }) => <option key={node.code} value={node.code}>{node.label} ({path})</option>)}
          </select>
        </label>}
        {!!published.length && <input type="search" id="site-page-search" aria-label="Найти страницу"
          placeholder="Название или код API" value={query} onChange={event => { setQuery(event.target.value); setLimit(30) }} />}
        {nodes.length >= nodeLimit && <p role="status">На сайте уже {nodeLimit} страницы</p>}
        <div className="widget-choices">
          {available.slice(0, limit).map(item =>
            <button type="button" key={item.publicId} disabled={nodes.length >= nodeLimit}
              aria-label={'Добавить «' + item.activeName + '»'} onClick={() => add(item)}>
              <span><strong>{item.activeName}</strong>
                <span className="widget-meta"><code>{item.code}</code><span>v{item.activeVersion}</span></span>
              </span>
              <span className="widget-plus" aria-hidden="true">+</span>
            </button>)}
          {available.length > limit && <button className="field-link" type="button" onClick={() => setLimit(limit + 30)}>Показать ещё</button>}
          {!available.length && <p>{!published.length ? 'Нет опубликованных страниц' : 'Таких страниц в каталоге нет'}</p>}
        </div>
      </section>
    </div>
  </>
}
