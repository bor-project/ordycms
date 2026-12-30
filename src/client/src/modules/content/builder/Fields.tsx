import { useState } from 'react'
import { CloseIcon, PluginsIcon } from '../../../ui/icons.tsx'
import type { FieldDefinition } from '../fields/contracts.ts'
import { FieldPairs } from '../fields/FieldSettings.tsx'
import { ValueInput } from '../fields/ValueCheck.tsx'
import { reorder } from '../schema/designer.ts'
import { dragProps } from '../schema/interactions.ts'
import type { Blueprint, FieldControl, FieldTab, FieldType } from './contracts.ts'
import { editSetting, fieldLayout, fieldTypeIssue } from './field-controls.ts'
import { changeField } from './model.ts'
import './field-controls.css'

interface EditorProps {
  field: FieldDefinition
  control: FieldControl
  change: (patch: Partial<FieldDefinition>) => void
}

function SettingEditor({ field, control, change }: EditorProps) {
  const { key, label, editor, min, max } = control
  const value = field[key]
  const set = (next: string | boolean) => change({ [key]: next })
  const input = {
    name: key, value: typeof value === 'string' ? value : '',
    autoFocus: key === 'name' && !value,
    onChange: (event: React.ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) => set(event.target.value),
  }
  switch (editor) {
    case 'checkbox':
      return <label className="field-check">
        <input type="checkbox" name={key} checked={value === true} onChange={event => set(event.target.checked)} />
        {label}
      </label>
    case 'select':
      return <label>{label}<select {...input}>
        {!control.choices?.some(choice => choice.value === input.value) && <option value="">Выберите значение</option>}
        {control.choices?.map(choice => <option key={choice.value} value={choice.value}>{choice.label}</option>)}
      </select></label>
    case 'multiselect': {
      const selected = Array.isArray(value) && value.length ? new Set<string>(value as string[])
        : new Set(control.choices?.map(choice => choice.value))
      return <fieldset className="field-checks"><legend>{label}</legend>
        {control.choices?.map(choice => <label key={choice.value} className="field-check">
          <input type="checkbox" name={key} value={choice.value} checked={selected.has(choice.value)}
            disabled={selected.size === 1 && selected.has(choice.value)}
            onChange={event => {
              const next = new Set(selected)
              if (event.target.checked) next.add(choice.value)
              else next.delete(choice.value)
              change({ [key]: [...next] })
            }} />{choice.label}
        </label>)}
      </fieldset>
    }
    case 'pairs':
      return <fieldset><legend>{label}</legend><FieldPairs field={field} change={change} /></fieldset>
    case 'value':
      return <label>{label}<ValueInput field={field} name={key} value={input.value} change={set} /></label>
    case 'textarea':
      return <label>{label}<textarea {...input} rows={5} maxLength={max} spellCheck={false} /></label>
    case 'date': {
      const format = field.format
      const type = format === 'month' || format === 'datetime-local' || format === 'time' ? format : 'date'
      return <label>{label}<input {...input} type={type} /></label>
    }
    case 'number':
      return <label>{label}<input {...input} type="number" min={min} max={max}
        step={field.format === 'decimal' ? 'any' : 1} /></label>
    case 'text':
    case 'email':
      return <label>{label}<input {...input} type={editor} minLength={min} maxLength={max}
        spellCheck={key === 'code' || key === 'pattern' ? false : undefined} /></label>
  }
}

interface FieldSettingsProps {
  type?: FieldType
  field: FieldDefinition
  change: (field: FieldDefinition) => void
}

export function FieldSettings({ type, field, change }: FieldSettingsProps) {
  const [selected, select] = useState<FieldTab>()
  const issue = fieldTypeIssue(type)
  if (issue || !type) return <p role="alert" className="builder-form">{issue}</p>
  const tabs = fieldLayout(type, field)
  const active = tabs.find(tab => tab.key === selected) ?? tabs[0]
  if (!active) return <p role="alert" className="builder-form">Нет доступных настроек поля. Проверьте описание типа.</p>
  const showTabs = tabs.length > 1 || active.key === 'additional'
  const edit = (patch: Partial<FieldDefinition>) => change(editSetting(field, patch))
  return <div className="builder-field-settings">
    {showTabs && <div className="field-tabs" role="tablist" aria-label="Настройки поля"
      onKeyDown={event => {
        if (!['ArrowRight', 'ArrowLeft', 'Home', 'End'].includes(event.key)) return
        event.preventDefault()
        const step = event.key === 'ArrowLeft' ? -1 : 1
        const adjacent = (tabs.indexOf(active) + step + tabs.length) % tabs.length
        const next = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 : adjacent
        select(tabs[next].key)
        event.currentTarget.querySelectorAll('button')[next].focus()
      }}>
      {tabs.map(tab => <button key={tab.key} type="button" role="tab" id={'field-' + tab.key}
        aria-selected={tab === active} tabIndex={tab === active ? 0 : -1}
        aria-controls="field-settings" onClick={() => select(tab.key)}>{tab.label}</button>)}
    </div>}
    <div key={active.key} className="field-stack builder-form" id="field-settings" role={showTabs ? 'tabpanel' : undefined}
      aria-labelledby={showTabs ? 'field-' + active.key : undefined}>
      {active.rows.map(row => row.length === 1
        ? <SettingEditor key={row[0].key} field={field} control={row[0]} change={edit} />
        : <div key={row[0].key} className="field-pair">
          {row.map(control => <SettingEditor key={control.key} field={field} control={control} change={edit} />)}
        </div>)}
    </div>
  </div>
}

const typeIcons: Partial<Record<FieldType['kind'], string>> = {
  text: 'M4 8V4h16v4M12 4v16M8 20h8',
  number: 'M10 3 6 21M18 3l-4 18M4 9h17M3 15h17',
  flag: 'M8 6h8a6 6 0 0 1 0 12H8A6 6 0 0 1 8 6ZM8 10a2 2 0 1 0 0 4 2 2 0 0 0 0-4Z',
  date: 'M5 5h14q2 0 2 2v12q0 2-2 2H5q-2 0-2-2V7q0-2 2-2ZM7 3v4M17 3v4M3 10h18',
  options: 'M4 6h.1M4 12h.1M4 18h.1M9 6h11M9 12h11M9 18h11',
  email: 'M4 5h16q2 0 2 2v10q0 2-2 2H4q-2 0-2-2V7q0-2 2-2ZM2 7l10 7L22 7',
  media: 'M3 4h18v16H3zM3 16l5-5 5 5 3-3 5 5M14 8a1 1 0 1 0 2 0 1 1 0 1 0-2 0',
  rich: 'M4 5h16M4 10h10M4 15h16M4 20h8',
  point: 'M12 21S5 14 5 10a7 7 0 0 1 14 0c0 4-7 11-7 11ZM12 7a3 3 0 1 0 0 6 3 3 0 0 0 0-6Z',
  code: 'm7 7-5 5 5 5M17 7l5 5-5 5M14 4l-4 16',
  json: 'M9 3H7q-2 0-2 2v4q0 3-3 3 3 0 3 3v4q0 2 2 2h2M15 3h2q2 0 2 2v4q0 3 3 3-3 0-3 3v4q0 2-2 2h-2',
}

interface FieldPickerProps {
  types: FieldType[]
  onPick: (type: FieldType) => void
}

export function FieldPicker({ types, onPick }: FieldPickerProps) {
  return <div className="builder-field-picker builder-form">
    {types.map(type => <button key={type.kind} type="button" onClick={() => onPick(type)}>
      {Object.hasOwn(typeIcons, type.kind)
        ? <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round"
          strokeLinejoin="round" aria-hidden="true"><path d={typeIcons[type.kind]} /></svg>
        : <PluginsIcon />}
      {type.name}
    </button>)}
  </div>
}

interface FieldsProps {
  draft: Blueprint
  types: FieldType[]
  change: (draft: Blueprint) => void
  selected: number | null
  select: (index: number | null) => void
  choose: () => void
}

export function Fields({ draft, types, change, selected, select, choose }: FieldsProps) {
  const { fields } = draft

  function update(next: Blueprint) {
    change(next)
    if (selected === null) return
    const index = next.fields.indexOf(fields[selected])
    const remaining = index < 0 ? Math.min(selected, next.fields.length - 1) : index
    if (remaining !== selected) select(remaining < 0 ? null : remaining)
  }

  function move(from: number, to: number) {
    if (from < 0 || from >= fields.length || to < 0 || to >= fields.length) return
    update({ ...draft, fields: reorder(fields, from, to) })
  }

  return <section className="field-stack builder-fields">
    <div className="field-line">
      <h2>Поля</h2>
      <button type="button" className="field-button" aria-label="Добавить поле"
        aria-controls="type-inspector" onClick={choose}>Добавить</button>
    </div>
    {!fields.length ? <p>Нет полей</p> : <ol>
      {fields.map((field, index) => {
        const type = types.find(item => item.kind === field.kind)
        const title = field.name || 'Новое поле'
        return <li key={index} className="builder-field-row"
          {...dragProps('field', String(index), from => move(Number(from), index))}>
          <button type="button" className="builder-field-select" aria-controls="type-inspector"
            aria-pressed={selected === index} onClick={() => select(index)}>
            <strong>{title}{field.required && ' *'}</strong>
            <code>{field.code}</code><small>{type?.name ?? field.kind}</small>
          </button>
          <div className="builder-field-tools">
            <button type="button" className="field-icon" disabled={index === 0} title="Выше"
              aria-label={'Переместить выше «' + title + '»'} onClick={() => move(index, index - 1)}>↑</button>
            <button type="button" className="field-icon" disabled={index === fields.length - 1} title="Ниже"
              aria-label={'Переместить ниже «' + title + '»'} onClick={() => move(index, index + 1)}>↓</button>
            <button type="button" className="field-icon" title="Убрать" aria-label={'Убрать «' + title + '»'}
              onClick={() => update(changeField(draft, index))}><CloseIcon /></button>
          </div>
        </li>
      })}
    </ol>}
  </section>
}
