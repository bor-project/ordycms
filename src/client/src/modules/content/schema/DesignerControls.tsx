import { useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import type { SchemaIssue } from './contracts.ts'

interface Option { value: string; label: string; disabled?: boolean }

export function Select({ label, value, options, onChange, empty, disabled, missing }: {
  label: string
  value: string
  options: readonly Option[]
  onChange: (value: string) => void
  empty?: string
  disabled?: boolean
  missing?: string
}) {
  const unknown = value && !options.some(item => item.value === value)
  return <label className="schema-field">{label}
    <select className="schema-input" value={value} disabled={disabled} onChange={event => onChange(event.target.value)}>
      {(empty !== undefined || !value) && <option value="">{empty ?? 'Выберите…'}</option>}
      {unknown && <option value={value}>{missing ?? value}</option>}
      {options.map(item => <option key={item.value} value={item.value} disabled={item.disabled}>{item.label}</option>)}
    </select>
  </label>
}

export function TextField({ label, value, onChange, maxLength, placeholder }: {
  label: string
  value: string
  onChange: (value: string) => void
  maxLength?: number
  placeholder?: string
}) {
  return <label className="schema-field">{label}
    <input className="schema-input" value={value} spellCheck={false} autoComplete="off" maxLength={maxLength}
      placeholder={placeholder} onChange={event => onChange(event.target.value)} />
  </label>
}

export function Toggle({ label, checked, onChange, disabled }: {
  label: string
  checked: boolean
  onChange: (checked: boolean) => void
  disabled?: boolean
}) {
  return <label className="schema-checkbox">
    <input type="checkbox" checked={checked} disabled={disabled} onChange={event => onChange(event.target.checked)} />
    {label}
  </label>
}

export function Position({ value, count, onChange }: { value: number; count: number; onChange: (index: number) => void }) {
  const options = Array.from({ length: count }, (_, index) => ({ value: String(index), label: String(index + 1) }))
  return <Select label="Позиция" value={String(value)} options={options} onChange={next => onChange(Number(next))} />
}

export function Errors({ issues }: { issues: readonly SchemaIssue[] }) {
  return issues.length ? <ul className="schema-errors" role="alert">
    {[...new Set(issues.map(issue => issue.message))].map(message => <li key={message}>{message}</li>)}
  </ul> : null
}

export function Inspector({ title, children, onCancel, onApply, onRemove, disabled, issues = [] }: {
  title: string
  children: ReactNode
  onCancel: () => void
  onApply: () => void
  onRemove?: () => void
  disabled?: boolean
  issues?: readonly SchemaIssue[]
}) {
  const inspector = useRef<HTMLElement>(null)
  const [submitted, setSubmitted] = useState(false)
  function apply() {
    if (!issues.length) return onApply()
    setSubmitted(true)
    window.requestAnimationFrame(() => inspector.current?.querySelector('.schema-errors')?.scrollIntoView({ block: 'center' }))
  }
  useEffect(() => {
    const previous = document.activeElement
    const panel = inspector.current!
    const input = panel.querySelector<HTMLElement>('input:not(:disabled), select:not(:disabled)')
    input?.focus({ preventScroll: true })
    panel.scrollIntoView({ block: 'nearest' })
    return () => { if (previous instanceof HTMLElement) previous.focus({ preventScroll: true }) }
  }, [])
  return <aside ref={inspector} className="designer-card designer-inspector" aria-label={title} onKeyDown={event => {
    if (event.key === 'Escape' && !disabled && !event.defaultPrevented) onCancel()
  }}>
    <div className="designer-bar"><h3>{title}</h3>
      <button className="designer-close" type="button" aria-label="Закрыть без изменений" disabled={disabled} onClick={onCancel}>×</button>
    </div>
    {children}
    {submitted && <Errors issues={issues} />}
    {onRemove && <button className="schema-button schema-remove-type" type="button" disabled={disabled} onClick={onRemove}>Удалить</button>}
    <div className="designer-actions">
      <button className="content-action" type="button" disabled={disabled} onClick={onCancel}>Отмена</button>
      <button className="content-action primary" type="button" disabled={disabled} onClick={apply}>Готово</button>
    </div>
  </aside>
}
