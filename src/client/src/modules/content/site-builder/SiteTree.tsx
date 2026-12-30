import { useEffect, useRef } from 'react'
import { HomeIcon, ContentIcon } from '../../../ui/icons.tsx'
import type { SiteNode } from './contracts.ts'
import { siteTree } from './model.ts'

interface Props {
  nodes: SiteNode[]
  selected: string
  select: (code: string) => void
}

export function SiteTree({ nodes, selected, select }: Props) {
  const tree = useRef<HTMLOListElement>(null)
  useEffect(() => {
    tree.current?.querySelector('[aria-pressed=true]')?.scrollIntoView({ block: 'nearest' })
  }, [selected])

  return <ol className="site-tree" ref={tree} aria-label="Дерево сайта">
    {siteTree(nodes).map(({ node, path, depth }) => {
      const Icon = node.parent === null ? HomeIcon : ContentIcon
      return <li key={node.code}>
        <button type="button" aria-pressed={selected === node.code} onClick={() => select(node.code)}
          style={{ paddingInlineStart: 'calc(12px + ' + depth + ' * min(1.25rem, 3cqi))' }}>
          <Icon />
          <span>
            <strong>{node.label || node.code}</strong>
            <code>{path}</code>
          </span>
          {node.parent === null && <small className="site-home">Главная</small>}
          <small>v{node.version}</small>
        </button>
      </li>
    })}
  </ol>
}
