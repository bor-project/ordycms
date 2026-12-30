import { dragProps } from './interactions.ts'
import { useState } from 'react'
import type { Designer, FormType, FormField } from '../designer-contracts.ts'
import type { Location } from './designer.ts'
import { formParts, moveField, moveGroup, reorder, replace } from './designer.ts'
import { Inspector, Position, Select, TextField } from './DesignerControls.tsx'
import { validLabel } from './validate-designer.ts'

export type FormPanel =
  | { kind: 'field'; location: Location }
  | { kind: 'tab' | 'group'; tab: number; group?: number }

interface CanvasProps {
  form: FormType
  designer: Designer
  active: number
  setActive: (tab: number) => void
  onChange: (form: FormType, tab: number) => void
  open: (panel: FormPanel) => void
  openType: (code: string) => void
  openGrid: (code: string) => void
  preview: () => void
  canPreview: boolean
  editorLabel: (type: string, field: FormField) => string
  required: (type: string, field: FormField) => boolean
  selected?: string
  locked: boolean
}

export function FormCanvas({ form, designer, active, setActive, onChange, open, openType, openGrid, preview,
  canPreview, editorLabel, required, selected, locked }: CanvasProps) {
  const [sort, setSort] = useState(false)
  const tabs = formParts(designer, form).flatMap(source => source.tabs.map(tab => ({ source, tab })))
  const index = tabs[active] ? active : 0
  const current = tabs[index]
  const inherited = current && current.source !== form
  function move(code: string, group: number, field: number) {
    if (locked || inherited) return
    const [tab, sourceGroup, sourceField] = code.split('/').map(Number)
    const result = moveField(form, { tab, group: sourceGroup, field: sourceField }, { tab: index, group, field })
    onChange(result, index)
  }
  return <>
    <div className="designer-tabs">
      {tabs.map(({ tab, source }, tabIndex) => <button key={tabIndex} type="button" aria-pressed={tabIndex === index}
        {...(source === form && !locked ? dragProps('tab', String(tabIndex), key =>
          onChange({ ...form, tabs: reorder(form.tabs, Number(key), tabIndex) }, tabIndex)) : {})}
        onClick={() => {
          if (source === form && (sort || tabIndex === index)) open({ kind: 'tab', tab: tabIndex })
          else setActive(tabIndex)
        }}>{sort && source === form && <span className="designer-grip" />}{tab.label}</button>)}
      <button type="button" className="designer-link" aria-label="Добавить вкладку" onClick={() => open({ kind: 'tab', tab: form.tabs.length })}>Добавить</button>
      <button type="button" className="designer-link" aria-pressed={sort} onClick={() => setSort(!sort)}>{sort ? 'Завершить' : 'Изменить порядок'}</button>
    </div>
    {inherited && <button className="designer-link" type="button" onClick={() => openType(current.source.code)}>Композиция · {current.source.label} ›</button>}
    {current?.tab.groups.map((group, groupIndex) => <section key={groupIndex} className="designer-group"
      {...(!inherited && !locked ? dragProps('group', String(groupIndex), key =>
        onChange(moveGroup(form, index, Number(key), index, groupIndex), index)) : {})}>
      <div className="designer-bar">
        {inherited ? <h4>{group.label}</h4> : <button className="designer-group-title" type="button"
          onClick={() => open({ kind: 'group', tab: index, group: groupIndex })}>
          <span className="designer-grip" />{sort && groupIndex + 1 + '. '}{group.label}
        </button>}
      </div>
      {group.fields.map((field, fieldIndex) => <div key={field.code}
        className={'designer-field-row' + (selected === field.code ? ' selected' : '')}
        {...(!inherited && !locked ? dragProps('field', [index, groupIndex, fieldIndex].join('/'), key => move(key, groupIndex, fieldIndex)) : {})}>
        <button type="button" onClick={() => inherited ? openType(current.source.code)
          : open({ kind: 'field', location: { tab: index, group: groupIndex, field: fieldIndex } })}>
          {!inherited && <span className="designer-grip" />}
          <span className="designer-caption"><strong>{sort && fieldIndex + 1 + '. '}{field.label}{required(current.source.code, field) && <span className="content-required" title="Обязательное поле"> *</span>}</strong><small>{field.code}</small></span>
          <span className="designer-pill">{editorLabel(current.source.code, field)}</span>
          <span className="designer-chevron">›</span>
        </button>
        {field.areaType && <button type="button" className="designer-link" onClick={() => openGrid(field.code)}>Настроить ›</button>}
      </div>)}
      {!inherited && <button type="button" className="designer-link" aria-label={'Добавить поле в ' + group.label}
        {...(!locked ? dragProps('field', '', key => move(key, groupIndex, group.fields.length)) : {})} draggable={false}
        onClick={() => open({ kind: 'field', location: { tab: index, group: groupIndex, field: group.fields.length } })}>Добавить</button>}
    </section>)}
    <div className="designer-bar">
      {!inherited && current && <button type="button" className="schema-button" aria-label="Добавить группу" onClick={() =>
        open({ kind: 'group', tab: index, group: current.tab.groups.length })}>Добавить</button>}
      <button className="schema-button" type="button" disabled={!canPreview} onClick={preview}>Предпросмотр</button>
    </div>
  </>
}

export function LayoutInspector({ panel, form, onChange, onCancel }: {
  panel: Exclude<FormPanel, { kind: 'field' }>
  form: FormType
  onChange: (value: FormType, active: number) => void
  onCancel: () => void
}) {
  const tab = form.tabs[panel.tab]
  const isTab = panel.kind === 'tab'
  const source = panel.group ?? panel.tab
  const initial = isTab ? tab : tab.groups[source]
  const [label, setLabel] = useState(initial?.label ?? '')
  const [destination, setDestination] = useState(panel.tab)
  const [position, setPosition] = useState(source)
  const count = isTab ? form.tabs.length : form.tabs[destination].groups.length
  const size = count + (!initial || destination !== panel.tab ? 1 : 0)
  const title = isTab ? 'Вкладка' : 'Группа'
  const items = isTab ? form.tabs : form.tabs[destination].groups
  const issues = []
  if (!validLabel(label)) issues.push({ path: '', message: 'Укажите название без пробелов по краям.' })
  if (items.some(item => item !== initial && item.label === label)) issues.push({ path: '', message: 'Название уже используется. Выберите другое.' })
  function apply() {
    if (isTab) {
      const updated = { label, groups: tab?.groups ?? [] }
      const tabs = reorder(replace(form.tabs, source, updated), source, position)
      onChange({ ...form, tabs }, position)
    } else {
      const group = { label, fields: tab.groups[source]?.fields ?? [] }
      const groups = replace(tab.groups, source, group)
      const tabs = replace(form.tabs, panel.tab, { ...tab, groups })
      onChange(moveGroup({ ...form, tabs }, panel.tab, source, destination, position), destination)
    }
  }
  function remove() {
    const tabs = isTab ? form.tabs.toSpliced(source, 1)
      : replace(form.tabs, panel.tab, { ...tab, groups: tab.groups.toSpliced(source, 1) })
    onChange({ ...form, tabs }, Math.max(0, Math.min(tabs.length - 1, panel.tab)))
  }
  const removable = initial && (isTab ? !tab.groups.some(item => item.fields.length) : !tab.groups[source].fields.length)
  return <Inspector title={title} issues={issues} onCancel={onCancel} onApply={apply} onRemove={removable ? remove : undefined}>
    <TextField label="Название" maxLength={160} value={label} onChange={setLabel} />
    {!isTab && <Select label="Вкладка" options={form.tabs.map((item, index) => ({ label: item.label, value: String(index) }))}
      value={String(destination)} onChange={value => {
        setDestination(Number(value))
        setPosition(Number(value) === panel.tab ? source : form.tabs[Number(value)].groups.length)
      }} />}
    <Position value={position} count={size} onChange={setPosition} />
  </Inspector>
}
