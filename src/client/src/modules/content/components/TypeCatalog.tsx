import { useState } from 'react'
import { Link, useSearchParams } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { matches } from '../fields/model.ts'
import { directory, typeAddress } from './type-directory.ts'
import type { EntryKind, VersionSummary } from './type-directory.ts'

interface CatalogProps {
  kind: EntryKind
  rows: VersionSummary[]
}

export function TypeCatalog({ kind, rows }: CatalogProps) {
  const labels = directory[kind]
  const [params, setParams] = useSearchParams()
  const query = params.get('q') ?? ''
  const [limit, setLimit] = useState(50)
  const entries = rows.filter(row => matches([row.name, row.code, row.activeName].join(' '), query))
  return <section className="fields widgets">
    <div className="field-line">
      <h1>{labels.title}</h1>
      <Link to={typeAddress(kind, { new: '1', q: query })} className="field-button primary">+ {labels.create}</Link>
    </div>
    <input type="search" aria-label={labels.search} placeholder="Название или код API" value={query} onChange={event => {
      const q = event.target.value
      setLimit(50)
      setParams(q ? { q } : {}, { replace: true })
    }} />
    {!entries.length && <p>{query ? 'Ничего не найдено' : labels.empty}</p>}
    {!!entries.length && <div className="field-table">
      <div className="field-row field-type field-columns">
        <span>Название</span><span>Код API</span><span>Публикация</span>
      </div>
      {entries.slice(0, limit).map(row => <Link key={row.publicId} className="field-row field-type"
        to={typeAddress(kind, { [kind]: row.publicId, version: row.latestVersion, q: query })}>
        <strong>{row.name}</strong><code>{row.code}</code>
        <span>{row.activeVersion ? 'v' + row.activeVersion : 'Черновик v' + row.latestVersion}
          {row.activeVersion && row.latestVersion !== row.activeVersion && <small>Черновик v{row.latestVersion}</small>}
        </span>
        <ChevronRightIcon />
      </Link>)}
    </div>}
    {entries.length > limit && <button className="field-button" type="button" onClick={() => setLimit(limit + 50)}>Показать ещё</button>}
  </section>
}
