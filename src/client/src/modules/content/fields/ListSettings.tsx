import { useState } from 'react'
import { CloseIcon } from '../../../ui/icons.tsx'
import type { FieldDefinition, FieldTarget, ListRule } from './contracts.ts'
import { listIssue, matches, versionedName } from './model.ts'

interface Props {
  field: FieldDefinition
  change: (patch: Partial<FieldDefinition>) => void
  targets: FieldTarget[]
  owner: string
  highlight?: string
}

export function ListSettings({ field, change, targets, owner, highlight }: Props) {
  const { rules = [], level = 3 } = field
  const [stored, setStored] = useState<Record<number, ListRule[]>>({})
  const [query, setQuery] = useState<string>()
  const issue = listIssue(field, targets, owner)
  const choices = targets.filter(t => t.level === level && !t.inactive
    && !rules.some(rule => rule.id.replace(/@\d+/, '') === t.id.replace(/@\d+/, ''))
    && matches(t.name + ' ' + t.code, query ?? ''))
  function changeLevel(next: number) {
    setStored({ ...stored, [level]: rules })
    change({ level: next, rules: stored[next] ?? [] })
    setQuery(undefined)
  }
  function bound(key: 'min' | 'max', rule?: ListRule, label?: string) {
    const title = key === 'min' ? 'Минимум' : 'Максимум'
    return <input type="number" min={key === 'min' ? 0 : 1} step={1} max={2147483647}
      value={(rule ?? field)[key] ?? ''} aria-label={label ? title + ' для «' + label + '»' : title + ' всего'}
      placeholder={key === 'max' ? '∞' : ''} title={key === 'max' ? 'Пустое значение снимает ограничение' : undefined}
      onChange={event => {
        const value = event.target.value
        change(rule ? { rules: rules.map(r => r === rule ? { ...r, [key]: value } : r) } : { [key]: value })
      }} />
  }
  function check(key: 'sortable' | 'staticItems' | 'repeats' | 'nested', title: string) {
    return <label className="field-check">
      <input type="checkbox" checked={!!field[key]} onChange={event => change({ [key]: event.target.checked })} />{title}
    </label>
  }
  return <div className="field-stack">
    <div className="field-bounds">
      <label>Схемы<select value={level} onChange={e => changeLevel(Number(e.target.value))}>
        <option value="3">Поля</option><option value="2">Виджеты</option><option value="1">Страницы</option>
      </select></label>
      <div className="field-mode">Режим<strong>{rules.length > 1 ? 'Разнородный' : rules.length ? 'Однородный' : 'Не задан'}</strong></div>
      <label>Мин. всего{bound('min')}</label><label>Макс. всего{bound('max')}</label>
    </div>
    <div>
      <div className="field-line">
        <h2>Разрешённые типы</h2>
        <button type="button" className="field-button" aria-expanded={query !== undefined}
          aria-label={query === undefined ? 'Добавить тип' : undefined}
          disabled={rules.length >= 128} onClick={() => setQuery(query === undefined ? '' : undefined)}>
          {query === undefined ? 'Добавить' : 'Закрыть выбор'}
        </button>
      </div>
      {query !== undefined && <div className="field-pick">
        <input type="search" autoFocus aria-label="Найти тип" placeholder="Название или код API" value={query}
          onKeyDown={e => { if (e.key === 'Escape') setQuery(undefined) }} onChange={e => setQuery(e.target.value)} />
        <div>{choices.map(t => <button key={t.id} type="button" className="field-line" onClick={() => {
          change({ rules: [...rules, { id: t.id, min: '0', max: '' }] })
          setQuery(undefined)
        }}><span>{versionedName(t)}</span><code>{t.code}</code></button>)}
        {!choices.length && <p>Нет подходящих типов</p>}</div>
      </div>}
      {!!rules.length && <div className="field-rule field-columns"><span>Название</span><span>Минимум</span><span>Максимум</span></div>}
      {rules.map(rule => {
        const t = targets.find(t => t.id === rule.id)
        const name = t?.name ?? rule.id
        return <div className="field-rule" key={rule.id} data-highlight={rule.id === highlight}>
          <span>{t ? versionedName(t) : name}</span>
          <label><span>Минимум</span>{bound('min', rule, name)}</label>
          <label><span>Максимум</span>{bound('max', rule, name)}</label>
          <button type="button" className="field-icon" aria-label={'Убрать «' + name + '»'}
            onClick={() => change({ rules: rules.filter(r => r !== rule) })}><CloseIcon /></button>
        </div>
      })}
    </div>
    <div className="field-pair">
      {check('sortable', 'Изменять порядок')}{check('staticItems', 'Статические элементы')}
      {check('repeats', 'Повторять один экземпляр')}{check('nested', 'Вложенные списки')}
      {field.nested && <label>Глубина<input type="number" min={2} max={12} value={field.depth ?? ''}
        onChange={e => change({ depth: e.target.value })} /></label>}
    </div>
    {issue && <p role="alert">{issue}</p>}
  </div>
}
