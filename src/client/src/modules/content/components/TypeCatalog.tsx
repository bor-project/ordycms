import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { typeTargets } from '../fields/api.ts'
import { matches } from '../fields/model.ts'
import { directory, typeAddress } from './type-directory.ts'
import type { EntryKind, VersionSummary } from './type-directory.ts'

interface CatalogProps<T> {
  kind: EntryKind
  rows: T[]
  count: (row: T) => number
}

export function TypeCatalog<T extends VersionSummary>({ kind, rows, count }: CatalogProps<T>) {
  const labels = directory[kind]
  const [params, setParams] = useSearchParams()
  const query = params.get('q') ?? ''
  const [limit, setLimit] = useState(50)
  const types = useQuery({ ...typeTargets, enabled: kind !== 'site' })
  const entries = rows.filter(row => matches([row.name, row.code, row.activeName].join(' '), query))
  const ids = new Set(rows.map(row => row.publicId))
  const embedded = types.data?.filter(t => t.level === labels.level && !ids.has(t.id.split('@')[0])
    && matches(t.name + ' ' + t.code, query)) ?? []
  const total = entries.length + embedded.length
  return <section className="fields widgets">
    <div className="field-line">
      <h1>{labels.title} <small>{total}</small></h1>
      <Link to={typeAddress(kind, { new: '1', q: query })} className="field-button primary">+ {labels.create}</Link>
    </div>
    <input type="search" aria-label={labels.search} placeholder="Название или код API" value={query} onChange={event => {
      const q = event.target.value
      setLimit(50)
      setParams(q ? { q } : {}, { replace: true })
    }} />
    {kind !== 'site' && types.isError && <p role="alert">Не удалось загрузить типы из схем. <button type="button" onClick={() => types.refetch()}>Повторить</button></p>}
    {!total && (types.isLoading ? <p role="status">Загрузка…</p>
      : <p>{query ? 'Ничего не найдено' : labels.empty}</p>)}
    {!!total && <div className="field-table">
      <div className="field-row field-columns">
        <span>Название</span><span>Код API</span><span>{labels.column}</span><span>Публикация</span>
      </div>
      {entries.slice(0, limit).map(row => <Link key={row.publicId} className="field-row"
        to={typeAddress(kind, { [kind]: row.publicId, version: row.latestVersion, q: query })}>
        <strong>{row.name}</strong><code>{row.code}</code>
        <span><span className="widget-mobile">{labels.count} </span>{count(row)}</span>
        <span>{row.activeVersion ? 'v' + row.activeVersion : labels.draft}
          {row.latestVersion !== row.activeVersion && <small>Черновик v{row.latestVersion}</small>}
        </span>
        <ChevronRightIcon />
      </Link>)}
      {embedded.slice(0, Math.max(0, limit - entries.length)).map(item => {
        const [schema, version, type] = item.id.split(/[@:]/)
        const address = new URLSearchParams({ schema, version, type, back: typeAddress(kind, { q: query }) })
        return <Link key={item.id} className="field-row" to={'/schemas?' + address}>
          <strong>{item.name}</strong><code>{item.code}</code><span>В составе схемы</span>
          <span>v{version}</span><ChevronRightIcon />
        </Link>
      })}
    </div>}
    {total > limit && <button className="field-button" type="button" onClick={() => setLimit(limit + 50)}>Показать ещё</button>}
  </section>
}
