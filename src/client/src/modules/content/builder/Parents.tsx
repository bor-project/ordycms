import { useState } from 'react'
import { matches } from '../fields/model.ts'
import type { Blueprint, BlueprintSummary } from './contracts.ts'

interface ParentProps {
  draft: Blueprint
  id: string
  widgets: BlueprintSummary[]
  change: (draft: Blueprint) => void
}

export function Parents({ draft, id, widgets, change }: ParentProps) {
  const [query, search] = useState('')
  const [limit, setLimit] = useState(30)
  const parents = draft.allowedParents ?? []
  const selected = new Set(parents)
  const rows = widgets.filter(item => item.publicId !== id && matches([item.name, item.code].join(' '), query))
  return <div className="builder-form field-stack builder-parents">
    <input type="search" value={query} aria-label="Найти родительский виджет" placeholder="Название или код API"
      onChange={event => { search(event.target.value); setLimit(30) }} />
    {!rows.length && <p>{query ? 'Ничего не найдено' : 'Нет других виджетов'}</p>}
    <div>
      {rows.slice(0, limit).map(row => {
        const checked = selected.has(row.publicId)
        return <label className="field-check" key={row.publicId}>
          <input type="checkbox" checked={checked} disabled={!checked && selected.size >= 128}
            onChange={() => change({ ...draft, allowedParents: checked
              ? parents.filter(parent => parent !== row.publicId) : [...parents, row.publicId] })} />
          <span>{row.name}<small>{row.code}</small></span>
        </label>
      })}
    </div>
    {rows.length > limit && <button className="field-link" type="button" onClick={() => setLimit(limit + 30)}>Показать ещё</button>}
  </div>
}
