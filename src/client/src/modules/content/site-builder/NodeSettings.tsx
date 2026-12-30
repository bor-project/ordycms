import { useState } from 'react'
import { Link } from 'react-router'
import { typeAddress } from '../components/type-directory.ts'
import type { PageSummary } from '../page-builder/contracts.ts'
import type { SiteNode } from './contracts.ts'
import { allowedParents, makeHome, moveNode, nodeCodeIssue, removeNode, renameNode, siblings } from './model.ts'

interface Props {
  nodes: SiteNode[]
  node: SiteNode
  page?: PageSummary
  back: string
  update: (nodes: SiteNode[], selected?: string) => void
}

function CodeEditor({ node, nodes, update }: Pick<Props, 'node' | 'nodes' | 'update'>) {
  const [code, setCode] = useState<string | null>(null)
  const issue = code === null ? '' : nodeCodeIssue(nodes, code, node.code)
  if (code === null) return <div className="field-actions site-code">
    <span>Код страницы</span><code>{node.code}</code>
    <button className="field-link" type="button" onClick={() => setCode(node.code)}>Изменить код</button>
  </div>
  return <div>
    <div className="site-code-edit">
      <label>Код страницы<input value={code} autoFocus spellCheck={false} maxLength={128}
        onChange={event => setCode(event.target.value)} onKeyDown={event => {
          if (event.key === 'Escape') setCode(null)
        }} /></label>
      <button type="button" className="field-button" disabled={!!issue} onClick={() => {
        update(renameNode(nodes, node.code, code), code)
        setCode(null)
      }}>Применить</button>
      <button type="button" className="field-button" onClick={() => setCode(null)}>Отмена</button>
    </div>
    {issue && <p role="alert">{issue}</p>}
  </div>
}

export function NodeSettings({ node, nodes, page, back, update }: Props) {
  const home = node.parent === null
  const group = siblings(nodes, node)
  const index = group.indexOf(node)
  const published = page?.activeVersion
  const hasChildren = nodes.some(item => item.parent === node.code)

  function patch(changes: Partial<SiteNode>) {
    update(nodes.map(item => item === node ? { ...node, ...changes } : item))
  }

  return <section className="site-properties" aria-label="Настройки страницы">
    <div className="field-line">
      <Link className="field-link" to={typeAddress('page', { page: node.publicId, version: node.version, back })}>
        {page?.code ?? 'Страница'} · v{node.version} ↗
      </Link>
      <div className="field-actions site-tools">
        {!home && <>
          <button type="button" className="field-icon" title="Выше" aria-label="Переместить выше"
            disabled={index === 0} onClick={() => update(moveNode(nodes, node, -1))}>↑</button>
          <button type="button" className="field-icon" title="Ниже" aria-label="Переместить ниже"
            disabled={index === group.length - 1} onClick={() => update(moveNode(nodes, node, 1))}>↓</button>
          <button type="button" className="field-link" title="Поменять местами с главной страницей"
            onClick={() => update(makeHome(nodes, node.code))}>Сделать главной</button>
        </>}
        {(!home || nodes.length === 1) && <button className="field-link site-remove" type="button"
          title={hasChildren ? 'Дочерние страницы перейдут на уровень выше' : 'Убрать из дерева сайта'}
          onClick={() => update(removeNode(nodes, node), node.parent ?? '')}>Убрать</button>}
      </div>
    </div>
    <label>Название страницы<input value={node.label} maxLength={160} onChange={event => patch({ label: event.target.value })} /></label>
    {!home && <div className="field-pair">
      <label>Родительская страница
        <select aria-label="Родительская страница" value={node.parent ?? ''} onChange={event => patch({ parent: event.target.value })}>
          {allowedParents(nodes, node).map(({ node: item, path }) =>
            <option key={item.code} value={item.code}>{item.label} ({path})</option>)}
        </select>
      </label>
      <label>Часть адреса<input spellCheck={false} value={node.slug} maxLength={80}
        onChange={event => patch({ slug: event.target.value })} /></label>
    </div>}
    <CodeEditor nodes={nodes} node={node} update={update} />
    {published && published !== node.version && <button type="button" className="field-link"
      onClick={() => patch({ version: published })}>Использовать опубликованную v{published}</button>}
    {!published && <small>Публикация страницы снята</small>}
  </section>
}
