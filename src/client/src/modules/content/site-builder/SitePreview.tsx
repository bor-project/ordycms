import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { contentErrorMessage } from '../api.ts'
import { pageVersion } from '../page-builder/api.ts'
import { PagePreview } from '../page-builder/PagePreview.tsx'
import type { SiteNode } from './contracts.ts'
import { siteTree } from './model.ts'
import { SiteTree } from './SiteTree.tsx'
import '../page-builder/pages.css'

function Preview({ node, path }: { node: SiteNode; path: string }) {
  const page = useQuery(pageVersion(node.publicId, node.version))
  if (page.isPending) return <p role="status">Загрузка страницы…</p>
  if (page.isError) return <p role="alert">{contentErrorMessage(page.error)} <button type="button" onClick={() => page.refetch()}>Повторить</button></p>
  return <section className="field-stack">
    <div className="field-line">
      <h2>{node.label} <small>v{node.version}</small></h2>
      <code>{path}</code>
    </div>
    <PagePreview slots={page.data.slots} />
  </section>
}

export function SitePreview({ nodes }: { nodes: SiteNode[] }) {
  const tree = siteTree(nodes)
  const [visited, setVisited] = useState(() => tree.length ? [tree[0].node.code] : [])
  if (!tree.length) return <p>Главная страница не выбрана</p>
  const current = visited[visited.length - 1]
  return <div className="site-check">
    <SiteTree nodes={nodes} selected={current}
      select={code => setVisited([...visited.filter(key => key !== code), code])} />
    <div>
      {tree.filter(({ node }) => visited.includes(node.code)).map(({ node, path }) =>
        <div key={node.code} hidden={node.code !== current}><Preview node={node} path={path} /></div>)}
    </div>
  </div>
}
