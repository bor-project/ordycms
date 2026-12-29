import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { CloseIcon } from '../../../ui/icons.tsx'
import type { FieldSummary } from '../fields/contracts.ts'
import { fieldKinds, slug } from '../fields/contracts.ts'
import { fieldAddress, matches } from '../fields/model.ts'
import { dragProps } from '../schema/interactions.ts'
import type { WidgetDraft, WidgetMember } from './contracts.ts'
import { widgetCodeLength } from './address.ts'
import { moveMember, publishedMember, removeMember } from './model.ts'

interface Props {
  draft: WidgetDraft
  fields: FieldSummary[]
  creating: boolean
  focus: string
  back: string
  change: (draft: WidgetDraft) => void
}

export function WidgetComposition({ draft, fields, creating, focus, back, change }: Props) {
  const members = draft.members
  const [query, setQuery] = useState('')
  const [limit, setLimit] = useState(30)
  const [last, setLast] = useState(focus)
  const list = useRef<HTMLOListElement>(null)
  const added = new Set(members.map(member => member.publicId))
  const published = new Map<string, WidgetMember>()
  for (const row of fields) {
    const member = publishedMember(row)
    if (member) published.set(row.publicId, member)
  }
  const available = [...published.values()].filter(item => !added.has(item.publicId)
    && matches(item.definition.name + ' ' + item.definition.code + ' ' + fieldKinds[item.definition.kind], query))

  useEffect(() => {
    list.current?.querySelector('[data-highlight="true"]')?.scrollIntoView({ block: 'nearest' })
  }, [last, members])

  function move(code: string, index: number) {
    setLast(code)
    change(moveMember(draft, code, index))
  }

  return <>
    <div className="field-pair widget-names">
      <label>Название<input autoFocus={creating && !draft.name} maxLength={160} value={draft.name}
        onChange={event => {
          const name = event.target.value
          const auto = creating && (!draft.code || draft.code === slug(draft.name).slice(0, widgetCodeLength))
          change({ ...draft, name, code: auto ? slug(name).slice(0, widgetCodeLength) : draft.code })
        }} /></label>
      <label>Код API<input maxLength={widgetCodeLength} spellCheck={false} readOnly={!creating} value={draft.code}
        onChange={event => change({ ...draft, code: event.target.value })} /></label>
    </div>
    <div className="widget-composition">
      <section className="widget-members">
        <h2>Поля виджета <small>{members.length}</small></h2>
        {!members.length && <div className="widget-empty">
          <span>В виджете пока нет полей</span>
          {!!available.length && <button className="field-link" type="button"
            onClick={() => document.getElementById('widget-field-search')?.focus()}>Выбрать из каталога</button>}
        </div>}
        <ol ref={list} className="widget-order">
          {members.map(({ publicId, version, definition }, index) => {
            const { code, name, kind, required } = definition
            const current = published.get(publicId)
            return <li key={publicId} data-highlight={last === code}
              {...dragProps('widget-field', code, source => move(source, index))}>
              <span className="widget-grip" aria-hidden="true" />
              <div className="widget-member">
                <Link to={fieldAddress({ field: publicId, version, back })} title="Открыть настройки поля">
                  {name}{required && <span className="content-required" title="Обязательное поле"> *</span>}
                </Link>
                <div className="widget-meta"><code>{code}</code><span>{fieldKinds[kind]}</span><span>v{version}</span></div>
                {!current && <small>Публикация снята</small>}
                {current && current.version !== version && <button type="button" className="field-link"
                  onClick={() => change({ ...draft, members: members.toSpliced(index, 1, current) })}>
                  Использовать v{current.version}
                </button>}
              </div>
              <div className="widget-tools">
                <button type="button" className="field-icon" disabled={index === 0} title="Выше"
                  aria-label={'Переместить выше «' + name + '»'} onClick={() => move(code, index - 1)}>↑</button>
                <button type="button" className="field-icon" disabled={index === members.length - 1} title="Ниже"
                  aria-label={'Переместить ниже «' + name + '»'} onClick={() => move(code, index + 1)}>↓</button>
                <button type="button" className="field-icon" title="Убрать из виджета"
                  aria-label={'Убрать «' + name + '»'} onClick={() => change(removeMember(draft, code))}><CloseIcon /></button>
              </div>
            </li>
          })}
        </ol>
      </section>
      <section className="widget-library">
        <div className="field-line">
          <h2>Каталог полей</h2>
          <Link className="field-link" to={fieldAddress({ new: 'choose', back })}>+ Создать поле</Link>
        </div>
        {!!published.size && <input type="search" id="widget-field-search" placeholder="Название, код API или тип"
          aria-label="Найти поле" value={query} onChange={event => { setQuery(event.target.value); setLimit(30) }} />}
        <div className="widget-choices">
          {available.slice(0, limit).map(item => {
            const { name, code, kind } = item.definition
            return <button type="button" key={item.publicId} aria-label={'Добавить «' + name + '»'} onClick={() => {
              setLast(code)
              change({ ...draft, members: [...members, item] })
              setQuery('')
            }}>
              <span><strong>{name}</strong><span className="widget-meta">
                <code>{code}</code><span>{fieldKinds[kind]}</span><span>v{item.version}</span>
              </span></span>
              <span className="widget-plus" aria-hidden="true">+</span>
            </button>
          })}
          {available.length > limit && <button className="field-link" type="button" onClick={() => setLimit(limit + 30)}>Показать ещё</button>}
          {!available.length && <p>{!published.size ? 'Нет опубликованных полей'
            : query ? 'Таких полей в каталоге нет' : 'Все поля добавлены'}</p>}
        </div>
      </section>
    </div>
  </>
}
