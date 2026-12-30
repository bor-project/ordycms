import { useId, useRef, useState } from 'react'
import type { KeyboardEvent, ReactNode } from 'react'

const tabs = [
  { id: 'new', text: 'Новый' },
  { id: 'static', text: 'Статические' },
] as const

export type InstanceTab = typeof tabs[number]['id']

interface TabsProps {
  label: string
  active: InstanceTab
  onChange: (tab: InstanceTab) => void
  disabled?: boolean
  newPanel?: ReactNode
  children?: ReactNode
}

export function InstanceTabs({ label, active, onChange, disabled, newPanel, children }: TabsProps) {
  const prefix = useId()
  const buttons = useRef<Record<InstanceTab, HTMLButtonElement | null>>({ new: null, static: null })

  function move(event: KeyboardEvent<HTMLButtonElement>) {
    if (disabled || event.altKey || event.ctrlKey || event.metaKey) return
    let next: InstanceTab
    switch (event.key) {
      case 'Home': next = 'new'; break
      case 'End': next = 'static'; break
      case 'ArrowLeft': case 'ArrowRight': case 'ArrowUp': case 'ArrowDown':
        next = active === 'new' ? 'static' : 'new'
        break
      default: return
    }
    event.preventDefault()
    buttons.current[next]?.focus()
    if (next !== active) onChange(next)
  }

  return <div className="instance-tabs">
    <div role="tablist" aria-label={label} className="instance-tab-list">
      {tabs.map(({ id, text }) => <button key={id} type="button" role="tab" disabled={disabled}
        ref={button => { buttons.current[id] = button }}
        id={prefix + '-tab-' + id} aria-controls={prefix + '-panel-' + id}
        aria-selected={active === id} tabIndex={active === id ? 0 : -1}
        onKeyDown={move} onClick={() => { if (active !== id) onChange(id) }}>{text}</button>)}
    </div>
    {tabs.map(({ id }) => <div key={id} role="tabpanel" className="instance-panel" tabIndex={0} hidden={active !== id}
      id={prefix + '-panel-' + id} aria-labelledby={prefix + '-tab-' + id}>
      {id === 'new' && newPanel !== undefined ? newPanel : active === id && children}
    </div>)}
  </div>
}

interface Instance {
  publicId: string
  name: string
  version: string
  isPublished?: boolean
}

interface ListProps<T extends Instance> {
  items: readonly T[]
  onSelect: (row: T) => void
  selectedId?: string
  disabled?: boolean
  empty?: string
  detail?: (row: T) => string
  renderUsage?: (row: T) => ReactNode
}

export function InstanceList<T extends Instance>({ items, onSelect, selectedId, disabled, empty, detail, renderUsage }: ListProps<T>) {
  const [filter, setFilter] = useState('')
  if (!items.length) return <p role="status">{empty ?? 'Нет опубликованных статических экземпляров'}</p>
  const term = filter.trim().toLowerCase()
  const names = new Map<string, number>()
  const rows = items.map(item => {
    names.set(item.name, (names.get(item.name) ?? 0) + 1)
    return { item, info: detail?.(item) }
  }).filter(({ item, info }) => !term || item.name.toLowerCase().includes(term)
    || info?.toLowerCase().includes(term) || item.publicId.toLowerCase().includes(term))

  return <div className="instance-list">
    <input type="search" aria-label="Поиск статического экземпляра" placeholder="Найти экземпляр"
      value={filter} disabled={disabled} onChange={event => setFilter(event.target.value)}
      onKeyDown={event => { if (event.key === 'Enter') event.preventDefault() }} />
    {!rows.length && <p role="status">Экземпляры не найдены</p>}
    <ul>
      {rows.map(({ item, info }) => <li key={item.publicId}>
        <button type="button" className="instance-choice" disabled={disabled} aria-current={item.publicId === selectedId || undefined}
          onClick={() => onSelect(item)}>
          <span>
            {item.name}{(names.get(item.name) ?? 0) > 1 && <small> · {item.publicId.slice(-8)}</small>}
            {info && <small className="instance-detail">{info}</small>}
            {item.isPublished === false && <small className="instance-detail">Черновик</small>}
          </span>
          <small>{item.publicId === selectedId && <span aria-hidden="true">✓ </span>}v{item.version}</small>
        </button>
        {renderUsage?.(item)}
      </li>)}
    </ul>
  </div>
}
