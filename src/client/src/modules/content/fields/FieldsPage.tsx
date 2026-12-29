import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { ChevronRightIcon } from '../../../ui/icons.tsx'
import { contentErrorMessage } from '../api.ts'
import { fieldCatalog, fieldHistory } from './api.ts'
import { fieldKinds } from './contracts.ts'
import type { FieldDefinition, FieldKind, FieldSummary } from './contracts.ts'
import { FieldEditor } from './FieldEditor.tsx'
import { fieldAddress } from './model.ts'
import { matches } from './model.ts'
import './fields.css'

const choices: [string, FieldKind[]][] = [
  ['Выберите тип', ['text', 'number', 'flag', 'date', 'options', 'email']],
  ['Состав и связи', ['list', 'relationship', 'join', 'computed']],
  ['Содержимое', ['rich', 'media', 'slug', 'point', 'code', 'json']],
]

function Picker({ query, back }: { query: string; back: string }) {
  return <section className="fields">
    <Link className="field-link" to={fieldAddress({ q: query })}>‹ Поля</Link>
    {back.startsWith('/widgets?') && <Link className="field-link" to={back}>‹ К виджету</Link>}
    <h1>Новое поле</h1>
    {choices.map(([title, kinds]) => <section key={title} className="field-stack">
      <h2>{title}</h2>
      <div className="field-choices">
        {kinds.map(kind => <Link key={kind} to={fieldAddress({ q: query, new: kind, back })}>
          <span>{fieldKinds[kind]}</span><ChevronRightIcon />
        </Link>)}
      </div>
    </section>)}
  </section>
}

function limits(field: FieldDefinition) {
  const hints = []
  if (field.required) hints.push('Обязательное')
  if (field.unique) hints.push('Уникальное')
  if (field.min && field.max) hints.push('от ' + field.min + ' до ' + field.max)
  else if (field.min) hints.push('от ' + field.min)
  else if (field.max) hints.push('до ' + field.max)
  if (field.kind === 'list') hints.push('типов ' + field.rules?.length)
  if (field.kind === 'options') hints.push('Вариантов ' + field.pairs?.length)
  if (field.many) hints.push('Несколько значений')
  return hints.join(', ') || 'Нет'
}

function Catalog({ catalog, query }: { catalog: FieldSummary[]; query: string }) {
  const [, setParams] = useSearchParams()
  const [limit, setLimit] = useState(50)
  const rows = catalog.filter(row => matches([row.latest.name, row.active?.name, row.code].join(' '), query))
  return <section className="fields">
    <div className="field-line">
      <h1>Поля <small>{rows.length}</small></h1>
      <Link to={fieldAddress({ q: query, new: 'choose' })} className="field-button primary">+ Создать поле</Link>
    </div>
    <input type="search" className="field-search" aria-label="Найти поле" placeholder="Название или код API"
      value={query} onChange={event => {
        setLimit(50)
        setParams(event.target.value ? { q: event.target.value } : {}, { replace: true })
      }} />
    {!rows.length ? <p>{query ? 'По вашему запросу полей нет' : 'Поля ещё не созданы'}</p> :
      <div className="field-table">
        <div className="field-row field-columns">
          <span>Название</span><span>Код API</span><span>Ограничения</span><span>Опубликованная версия</span>
        </div>
        {rows.slice(0, limit).map(row => <Link key={row.publicId} className="field-row"
          to={fieldAddress({ q: query, field: row.publicId, version: row.latestVersion })}>
          <span><strong>{row.latest.name}</strong><small>{fieldKinds[row.latest.kind]}</small></span>
          <code>{row.code}</code>
          <span>{limits(row.latest)}</span>
          <span>{row.activeVersion ? 'v' + row.activeVersion : 'Не выбрана'}
            {row.activeVersion !== row.latestVersion && <small>Последняя v{row.latestVersion}</small>}
          </span>
          <ChevronRightIcon />
        </Link>)}
      </div>}
    {rows.length > limit && <button className="field-button" type="button" onClick={() => setLimit(limit + 50)}>Показать ещё</button>}
  </section>
}

export default function FieldsPage() {
  const [params] = useSearchParams()
  const query = params.get('q') ?? ''
  const id = params.get('field') ?? ''
  const creating = params.get('new') ?? ''
  const catalog = useQuery(fieldCatalog)
  const history = useQuery(fieldHistory(id))
  const row = catalog.data?.find(item => item.publicId === id)
  const version = params.get('version') ?? row?.latestVersion
  const basis = history.data?.find(item => item.version === version)
  if (catalog.isError || history.isError) return <div className="fields">
    <Link className="field-link" to="/fields">‹ Поля</Link>
    <p role="alert">{contentErrorMessage(catalog.error ?? history.error)}</p>
    <button className="field-button" type="button" onClick={() => catalog.isError ? catalog.refetch() : history.refetch()}>Повторить</button>
  </div>
  if (catalog.isPending || (id && history.isPending)) return <div role="status">Загрузка полей…</div>
  if (!id && !creating) return <Catalog catalog={catalog.data} query={query} />
  if (!id && !Object.hasOwn(fieldKinds, creating)) return <Picker query={query} back={params.get('back') ?? ''} />
  if (id && (!row || !basis)) return <div className="fields">
    <Link className="field-link" to="/fields">‹ Поля</Link><p role="alert">Версия не найдена. Выберите поле из каталога.</p>
  </div>
  return <FieldEditor key={id ? id + ':' + version : creating} row={row} basis={basis} versions={history.data ?? []}
    catalog={catalog.data} kind={basis?.definition.kind ?? creating as FieldKind} />
}
