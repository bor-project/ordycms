import { useState } from 'react'
import { Link } from 'react-router'
import { slug } from '../fields/contracts.ts'
import { matches } from '../fields/model.ts'
import { dragProps } from '../schema/interactions.ts'
import { widgetAddress } from '../widgets/address.ts'
import type { WidgetSummary } from '../widgets/contracts.ts'
import type { PageDefinition, PageSlot } from './contracts.ts'
import { columns, moveSlot, newSlot, pageCodeLength, slotLimit } from './model.ts'

interface Props {
  draft: PageDefinition
  widgets: WidgetSummary[]
  creating: boolean
  focus: string
  back: string
  change: (draft: PageDefinition) => void
}

interface SlotProps {
  slot: PageSlot
  widget?: WidgetSummary
  index: number
  length: number
  back: string
  patch: (values: Partial<PageSlot>) => void
  move: (from: number, to: number) => void
  remove: () => void
}

function SlotSettings({ slot, widget, index, length, back, patch, move, remove }: SlotProps) {
  const published = widget?.activeVersion
  const widths = Array.from({ length: columns }, (_, i) => i + 1)
  return <section className="page-slot-settings" aria-label="Настройки места">
    <div className="field-line">
      <Link className="field-link" to={widgetAddress({ widget: slot.publicId, version: slot.version, back })}>
        {widget?.code ?? 'Виджет'} · v{slot.version} ↗
      </Link>
      <div className="field-actions">
        <button type="button" className="field-icon" title="Переместить раньше" aria-label="Переместить раньше"
          disabled={!index} onClick={() => move(index, index - 1)}>←</button>
        <button type="button" className="field-icon" title="Переместить дальше" aria-label="Переместить дальше"
          disabled={index === length - 1} onClick={() => move(index, index + 1)}>→</button>
        <button type="button" className="field-link page-remove" onClick={remove}>Убрать</button>
      </div>
    </div>
    <div className="page-settings-grid">
      <label>Название места<input maxLength={160} value={slot.label}
        onChange={event => patch({ label: event.target.value })} /></label>
      <label>Код места<input maxLength={128} value={slot.code} spellCheck={false}
        onChange={event => patch({ code: event.target.value })} /></label>
      <label>Ширина<select aria-label="Ширина" value={slot.width} onChange={event => patch({ width: Number(event.target.value) })}>
        {widths.map(width => <option key={width} value={width}>{width} из {columns}</option>)}
      </select></label>
    </div>
    {published && published !== slot.version && <button className="field-link" type="button"
      onClick={() => patch({ version: published })}>Использовать опубликованную v{published}</button>}
    {!published && <small>Публикация виджета снята</small>}
  </section>
}

export function PageComposition({ draft, widgets, change, creating, focus, back }: Props) {
  const { slots } = draft
  const [picked, setPicked] = useState(() => Math.max(0, slots.findIndex(slot => slot.code === focus)))
  const selected = Math.min(picked, slots.length - 1)
  const slot = slots[selected]
  const [query, setQuery] = useState('')
  const [limit, setLimit] = useState(30)
  const byId = new Map(widgets.map(widget => [widget.publicId, widget]))
  const published = widgets.filter(item => item.activeVersion)
  const available = published.filter(item => matches([item.activeName, item.code].join(' '), query))

  function move(from: number, to: number) {
    change(moveSlot(draft, from, to))
    setPicked(to)
  }

  function add(widget: WidgetSummary) {
    change({ ...draft, slots: [...slots, newSlot(draft, widget)] })
    setPicked(slots.length)
    setQuery('')
  }

  return <>
    <div className="field-pair">
      <label>Название<input autoFocus={creating && !draft.name} maxLength={160} value={draft.name}
        onChange={event => {
          const name = event.target.value
          const auto = creating && (!draft.code || draft.code === slug(draft.name).slice(0, pageCodeLength))
          change({ ...draft, name, code: auto ? slug(name).slice(0, pageCodeLength) : draft.code })
        }} /></label>
      <label>Код API<input maxLength={pageCodeLength} spellCheck={false} readOnly={!creating} value={draft.code}
        onChange={event => change({ ...draft, code: event.target.value })} /></label>
    </div>
    <div className="widget-composition page-composition">
      <section className="widget-members">
        <h2>Макет страницы <small>{slots.length}</small></h2>
        {!slots.length && <div className="widget-empty">
          <span>На странице пока нет виджетов</span>
          {!!published.length && <button className="field-link" type="button"
            onClick={() => document.getElementById('page-widget-search')?.focus()}>Выбрать из каталога</button>}
        </div>}
        <ol className="page-grid">
          {slots.map((item, index) => <li key={index} style={{ gridColumn: 'span ' + item.width }}
            {...dragProps('page-slot', String(index), source => move(Number(source), index))}>
            <button type="button" aria-pressed={index === selected} onClick={() => setPicked(index)}
              title={item.label + ' · ' + item.code + ' · v' + item.version}>
              <span className="widget-grip" aria-hidden="true" />
              <span className="page-slot-title"><strong>{item.label || 'Место ' + (index + 1)}</strong>
                <span className="widget-meta"><code>{item.code}</code><span>v{item.version}</span></span>
              </span>
              <small>{item.width}/{columns}</small>
            </button>
          </li>)}
        </ol>
        {slot && <SlotSettings slot={slot} widget={byId.get(slot.publicId)} index={selected}
          length={slots.length} back={back} move={move}
          patch={values => change({ ...draft, slots: slots.toSpliced(selected, 1, { ...slot, ...values }) })}
          remove={() => {
            change({ ...draft, slots: slots.toSpliced(selected, 1) })
            setPicked(Math.max(0, Math.min(selected, slots.length - 2)))
          }} />}
      </section>
      <section className="widget-library">
        <div className="field-line">
          <h2>Каталог виджетов</h2>
          <Link className="field-link" to={widgetAddress({ new: '1', back })}>+ Создать виджет</Link>
        </div>
        {!!published.length && <input type="search" id="page-widget-search" aria-label="Найти виджет"
          placeholder="Название или код API" value={query} onChange={event => { setQuery(event.target.value); setLimit(30) }} />}
        {slots.length >= slotLimit && <p role="status">Добавлено максимум виджетов ({slotLimit})</p>}
        <div className="widget-choices">
          {available.slice(0, limit).map(item =>
            <button type="button" key={item.publicId} disabled={slots.length >= slotLimit}
              aria-label={'Добавить «' + item.activeName + '»'} onClick={() => add(item)}>
              <span><strong>{item.activeName}</strong>
                <span className="widget-meta"><code>{item.code}</code><span>v{item.activeVersion}</span></span>
              </span>
              <span className="widget-plus" aria-hidden="true">+</span>
            </button>)}
          {available.length > limit && <button className="field-link" type="button" onClick={() => setLimit(limit + 30)}>Показать ещё</button>}
          {!available.length && <p>{!published.length ? 'Нет опубликованных виджетов' : 'Таких виджетов в каталоге нет'}</p>}
        </div>
      </section>
    </div>
  </>
}
