import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { CloseIcon } from '../../../ui/icons.tsx'
import { typeAddress } from '../components/type-directory.ts'
import { matches } from '../fields/model.ts'
import { acceptsChild } from './model.ts'
import type { Blueprint, BlueprintSummary, ChildRule } from './contracts.ts'

type RuleList = Pick<Blueprint, 'min' | 'max' | 'children'>

interface Props {
  parentId?: string
  pages: boolean
  values: RuleList
  catalog: BlueprintSummary[]
  back: string
  focus: string
  change: (patch: Partial<RuleList>) => void
}

export function RulesEditor({ parentId, pages, values: { children, min, max }, catalog, back, focus, change }: Props) {
  const highlighted = useRef<HTMLFieldSetElement>(null)
  useEffect(() => {
    highlighted.current?.scrollIntoView({ block: 'nearest' })
  }, [focus])
  const [choosing, choose] = useState(false)
  const [query, search] = useState('')
  const [limit, setLimit] = useState(30)
  const kind = pages ? 'page' : 'widget'
  const title = pages ? 'Типы страниц' : 'Типы виджетов'
  const allowed = new Set(children.map(child => child.publicId))
  const options = catalog.filter(row => acceptsChild(row, parentId) && !allowed.has(row.publicId)
    && matches([row.activeName, row.code].join(' '), query))
  function update(index: number, patch: Partial<ChildRule>) {
    change({ children: children.toSpliced(index, 1, { ...children[index], ...patch }) })
  }
  return <section className="field-stack">
    <div className="field-line">
      <h2>{title}</h2>
      <button type="button" className="field-button" aria-expanded={choosing} disabled={children.length >= 64}
        aria-label={choosing ? 'Закрыть выбор типа' : pages ? 'Добавить тип страницы' : 'Добавить тип виджета'}
        onClick={() => { choose(!choosing); search(''); setLimit(30) }}>{choosing ? 'Отмена' : 'Добавить'}</button>
    </div>
    {choosing && <div className="field-pick">
      <input type="search" autoFocus aria-label="Найти тип" placeholder="Название или код API" value={query}
        onChange={event => { search(event.target.value); setLimit(30) }} />
      <div>
        {options.slice(0, limit).map(row => <button key={row.publicId} type="button" className="field-line"
          onClick={() => {
            change({ children: [...children, { publicId: row.publicId, version: row.activeVersion!, required: false, unique: false }] })
            choose(false)
          }}>
          <strong>{row.activeName ?? row.name}</strong><small>v{row.activeVersion}</small>
        </button>)}
        {!options.length && <p>{query ? 'Ничего не найдено' : 'Нет доступных опубликованных типов'}</p>}
        {options.length > limit && <button className="field-link" type="button" onClick={() => setLimit(limit + 30)}>Показать ещё</button>}
      </div>
      {parentId !== '' && !options.length && !query && <Link className="field-link" to={typeAddress(kind, { new: '1', back })}>
        {pages ? 'Создать тип страницы' : 'Создать тип виджета'}
      </Link>}
    </div>}
    {!choosing && !children.length && <p>{pages ? 'Типы страниц не выбраны' : 'Типы виджетов не выбраны'}</p>}
    {!!children.length && <div>
      {children.map((rule, index) => {
        const row = catalog.find(item => item.publicId === rule.publicId)
        const name = rule.target?.name ?? row?.activeName ?? row?.name ?? 'Тип недоступен'
        return <fieldset className="builder-rule" key={rule.publicId} aria-label={name}
          ref={focus === rule.publicId ? highlighted : null} data-highlight={focus === rule.publicId}>
          <div>
            <Link className="field-link" to={typeAddress(kind, { [kind]: rule.publicId, version: rule.version, back })}>
              {name} <small>v{rule.version}</small>
            </Link>
            {row?.activeVersion && row.activeVersion !== rule.version && acceptsChild(row, parentId) && <button type="button" className="field-link"
              onClick={() => update(index, { version: row.activeVersion!, target: undefined, typeCode: undefined })}>
              Использовать v{row.activeVersion}
            </button>}
            {!row?.activeVersion && <small>Публикация снята</small>}
          </div>
          <label className="field-check">
            <input type="checkbox" checked={rule.required} onChange={event => update(index, { required: event.target.checked })} />
            Обязательный
          </label>
          <label className="field-check">
            <input type="checkbox" checked={rule.unique} onChange={event => update(index, { unique: event.target.checked })} />
            Уникальный
          </label>
          <button className="field-icon" type="button" title="Убрать" aria-label={'Убрать «' + name + '»'}
            onClick={() => change({ children: children.toSpliced(index, 1) })}><CloseIcon /></button>
        </fieldset>
      })}
    </div>}
    <div className="field-pair">
      <label>{pages ? 'Минимум страниц' : 'Минимум виджетов'}
        <input type="number" min={pages ? 1 : 0} max={1000} value={Number.isNaN(min) ? '' : min}
          onChange={event => change({ min: event.target.valueAsNumber })} />
      </label>
      <label>{pages ? 'Максимум страниц' : 'Максимум виджетов'}
        <input type="number" min={1} max={1000} value={Number.isNaN(max) ? '' : max}
          onChange={event => change({ max: event.target.valueAsNumber })} />
      </label>
    </div>
  </section>
}
