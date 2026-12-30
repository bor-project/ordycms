import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { CloseIcon } from '../../../ui/icons.tsx'
import { slug } from '../fields/contracts.ts'
import type { Blueprint, BlueprintSummary, FieldType } from './contracts.ts'
import { Parents } from './Parents.tsx'
import { Fields, FieldPicker, FieldSettings, type FieldSelection } from './Fields.tsx'
import { changeField, newField } from './model.ts'
import { appendRegion, editableRegions, initialRegion } from './region-editor.ts'
import { Regions, RegionSettings } from './Regions.tsx'

interface Props {
  id: string
  draft: Blueprint
  change: (draft: Blueprint) => void
  creating: boolean
  types: FieldType[]
  widgets: BlueprintSummary[]
  pages: BlueprintSummary[]
  back: string
  focus: string
  actions: ReactNode
}

type Selection = FieldSelection | { kind: 'picker' | 'parents' } | null

function initialSelection(draft: Blueprint, focus: string): Selection {
  const index = initialRegion(draft, focus)
  if (index >= 0) return { kind: 'region', index }
  return draft.fields.length ? { kind: 'field', index: 0 } : null
}

interface InspectorProps {
  label: string
  title: string
  subtitle: string
  dialog: boolean
  close: () => void
  children: ReactNode
}

function Inspector({ label, title, subtitle, dialog, close, children }: InspectorProps) {
  const ref = useRef<HTMLDialogElement>(null)
  useLayoutEffect(() => {
    const modal = ref.current
    if (!modal) return
    modal.showModal()
    return () => modal.close()
  }, [dialog])

  const header = <header>
    <div><h2>{title}</h2>{subtitle && <small>{subtitle}</small>}</div>
    <button className="field-icon" type="button" onClick={close} title="Закрыть настройки" aria-label="Закрыть настройки">
      <CloseIcon />
    </button>
  </header>
  if (dialog) return <dialog ref={ref} id="type-inspector" className="builder-inspector" aria-label={label}
    onCancel={event => { event.preventDefault(); close() }}>
    {header}
    {children}
  </dialog>
  return <aside id="type-inspector" className="builder-inspector" aria-label={label} tabIndex={-1}>
    {header}
    {children}
  </aside>
}

export function Composition({ id, draft, change, creating, types, widgets, pages, back, focus, actions }: Props) {
  const container = useRef<HTMLDivElement>(null)
  const [compact, setCompact] = useState(false)
  const [selection, setSelected] = useState<Selection>()
  const selected = selection !== undefined ? selection : compact && !focus ? null : initialSelection(draft, focus)

  useLayoutEffect(() => {
    const editor = container.current!
    const measure = () => setCompact(editor.clientWidth <= 700)
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(editor)
    return () => observer.disconnect()
  }, [])

  const field = selected?.kind === 'field' ? draft.fields[selected.index] : undefined
  const type = field && types.find(item => item.kind === field.kind)
  const region = selected?.kind === 'region' ? editableRegions(draft)[selected.index] : undefined
  const widget = draft.kind === 'widget'
  const parents = selected?.kind === 'parents'
  const title = parents ? 'Разрешённые родители' : field ? field.name || 'Новое поле'
    : region ? region.name || (widget ? 'Новый список' : 'Область') : 'Выберите тип'
  const subtitle = field ? type?.name ?? field.kind : region ? widget ? 'Список виджетов' : 'Область' : ''
  const open = !!selected
  const label = parents || selected?.kind === 'picker' ? title : region && !widget ? 'Настройки области' : 'Настройки поля'

  function close() {
    const trigger = container.current?.querySelector<HTMLButtonElement>('.builder-work [aria-pressed=true]')
      ?? container.current?.querySelector<HTMLButtonElement>('[aria-label="Добавить поле"]')
    setSelected(null)
    requestAnimationFrame(() => trigger?.focus())
  }

  useEffect(() => {
    if (!open || compact) return
    function escape(event: KeyboardEvent) {
      if (event.key === 'Escape' && !event.defaultPrevented) close()
    }
    document.addEventListener('keydown', escape)
    return () => document.removeEventListener('keydown', escape)
  }, [open, compact])

  function select(next: Selection) {
    setSelected(next)
    if (!next) return
    requestAnimationFrame(() => {
      const aside = container.current?.querySelector('aside')
      if (!aside) return
      if (!aside.contains(document.activeElement)) aside.focus({ preventScroll: true })
      aside.querySelector('header')?.scrollIntoView({ block: 'nearest' })
    })
  }

  function add(type: FieldType) {
    change({ ...draft, fields: [...draft.fields, newField(type)] })
    select({ kind: 'field', index: draft.fields.length })
  }

  const selectRegion = (index: number) => select({ kind: 'region', index })
  function addList() {
    change(appendRegion(draft))
    selectRegion(draft.regions?.length ?? 0)
  }
  return <div ref={container} className="builder-composition">
    <div className="builder-work field-stack">
      <div className="field-pair">
        <label>Название<input autoFocus={creating && !draft.name} maxLength={160} value={draft.name}
          onChange={event => {
            const name = event.target.value
            const auto = creating && (!draft.code || draft.code === slug(draft.name).slice(0, 111))
            change({ ...draft, name, code: auto ? slug(name).slice(0, 111) : draft.code })
          }} /></label>
        <label>Код API<input maxLength={111} spellCheck={false} readOnly={!creating} value={draft.code}
          onChange={event => change({ ...draft, code: event.target.value })} /></label>
      </div>
      {widget && <div className="builder-privacy">
        <label className="field-check">
          <input type="checkbox" checked={!!draft.isPrivate} onChange={event => {
            const isPrivate = event.target.checked
            change({ ...draft, isPrivate })
            if (isPrivate) select({ kind: 'parents' })
            else if (parents) select(null)
          }} />
          Приватный
        </label>
        {draft.isPrivate && <button type="button" className="field-link" aria-label="Разрешённые родители" aria-controls="type-inspector"
          aria-pressed={parents} onClick={() => select({ kind: 'parents' })}>
          Разрешённые родители
          {!!draft.allowedParents?.length && <small>{widgets.filter(row => draft.allowedParents?.includes(row.publicId))
            .map(row => row.name).join(', ')}</small>}
        </button>}
      </div>}
      <Fields draft={draft} types={types} change={change}
        selected={selected?.kind === 'field' || selected?.kind === 'region' ? selected : null}
        select={select} choose={() => select({ kind: 'picker' })} />
      {draft.kind !== 'widget' && <Regions draft={draft} change={change}
        selected={selected?.kind === 'region' ? selected.index : null} select={selectRegion} />}
      {actions}
    </div>
    {selected && <Inspector dialog={compact} label={label} title={title} subtitle={subtitle} close={close}>
      {parents && <Parents id={id} draft={draft} change={change} widgets={widgets} />}
      {selected.kind === 'picker' && <FieldPicker types={types} onPick={add}
        onList={widget && (draft.regions?.length ?? 0) < 64 ? addList : undefined} />}
      {selected.kind === 'field' && field && <FieldSettings key={selected.index} field={field} type={type}
        change={next => change(changeField(draft, selected.index, next))} />}
      {selected.kind === 'region' && region && <RegionSettings key={selected.index} id={id} draft={draft} index={selected.index}
        widgets={widgets} pages={pages} back={back} focus={focus} change={change} select={selectRegion} />}
    </Inspector>}
  </div>
}
