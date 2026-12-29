import { useMemo, useRef, useState } from 'react'
import type { DragEvent } from 'react'
import { ContentFields } from '../components/ContentFields.tsx'
import type { ContentFieldsProps } from '../components/ContentFields.tsx'
import { BlockExtension } from '../components/ExtensionViews.tsx'
import type { Designer, FormField } from '../designer-contracts.ts'
import { BlockChooser, Dialog, SourceChooser } from './Choosers.tsx'
import { BlockPanel } from './BlockPanel.tsx'
import { LayoutPreview, LinkedArea } from './Preview.tsx'
import {
  blockTitle, canInsert, canMove, changePlacement, createBlock, duplicateBlock, fitPlacement, formTabs, layoutIndex, setSource,
} from './model.ts'
import type { AreaEntry, BlockDraft, BlockEntry, LayoutDraft } from './model.ts'

interface Props extends ContentFieldsProps {
  designer: Designer
  layout: LayoutDraft
  onLayoutChange: (next: LayoutDraft) => void
  publicId?: string
  preview?: boolean
}

type Modal = { kind: 'add'; area: AreaEntry; position: number } | { kind: 'shared'; area: AreaEntry } | { kind: 'preview' }

export function LayoutEditor({
  schema, designer, layout, onLayoutChange, value, publicId, onBusyChange, preview, issues = [], disabled = false, ...fields
}: Props) {
  const container = useRef<HTMLDivElement>(null)
  const [modal, setModal] = useState<Modal>()
  const [tab, setTab] = useState(0)
  const [selection, select] = useState<{ id: string; before: LayoutDraft }>()
  const [error, setError] = useState('')
  const [drag, setDrag] = useState<string>()
  const [target, setTarget] = useState<string>()
  const [busy, setBusy] = useState(false)
  const locked = disabled || busy
  const tabs = useMemo(() => formTabs(schema, value.typeId), [schema, value.typeId])
  const roots = useMemo(() => tabs.flatMap(tab => tab.groups.flatMap(group => group.fields)), [tabs])
  const index = useMemo(() => layoutIndex(layout, designer, roots), [layout, designer, roots])
  const active = selection && index.blocks.get(selection.id)
  const moving = drag && index.blocks.get(drag)
  const close = () => setModal(undefined)
  const reportBusy = (value: boolean) => { setBusy(value); onBusyChange?.(value) }
  const action = (apply: () => void) => {
    try {
      apply()
      setError('')
    } catch (error) {
      setError(error instanceof Error ? error.message : 'Не удалось изменить блок. Выберите другое расположение.')
    }
    close()
  }

  function showArea(entry: AreaEntry) {
    const code = entry.ancestors.length ? index.blocks.get(entry.ancestors[0])!.parent.area.code : entry.area.code
    const next = tabs.findIndex(tab => tab.groups.some(group => group.fields.some(field => field.code === code)))
    if (next >= 0) setTab(next)
  }

  function focusBlock(id: string, panel = false) {
    requestAnimationFrame(() => {
      const element = container.current?.querySelector<HTMLElement>(panel ? '.layout-inspector' : `[data-placement="${CSS.escape(id)}"] .layout-open`)
      element?.focus({ preventScroll: true })
      element?.scrollIntoView({ block: 'nearest' })
    })
  }

  function edit(entry: BlockEntry, fromTree = false) {
    if (locked) return
    showArea(entry.parent)
    if (selection?.id !== entry.item.occurrenceId) select({ id: entry.item.occurrenceId, before: layout })
    if (fromTree) focusBlock(entry.item.occurrenceId)
    else focusBlock(entry.item.occurrenceId, true)
    setError('')
  }

  function insert(item: BlockDraft, area: AreaEntry, position: number) {
    const next = changePlacement(layout, index, null, area, position, item)
    onLayoutChange(next)
    select({ id: item.occurrenceId, before: layout })
    focusBlock(item.occurrenceId, true)
  }

  function tree(area: AreaEntry) {
    return <li key={area.id}>
      <button type="button" className="layout-tree-area" disabled={locked} onClick={() => {
        showArea(area)
        requestAnimationFrame(() => container.current?.querySelector<HTMLElement>(`[data-slot="${CSS.escape(area.id)}"]`)?.focus())
      }}>{area.label}{area.area.source && ' ↗'}</button>
      <ul>{area.area.blocks.map(item => {
        const entry = index.blocks.get(item.occurrenceId)!
        return <li key={item.occurrenceId}>
          <button type="button" disabled={locked} aria-current={selection?.id === item.occurrenceId || undefined}
            onClick={() => edit(entry, true)}>
            <span aria-hidden="true">{entry.definition.icon}</span>
            <span>{blockTitle(item, entry.definition.label)}</span>
          </button>
          {item.areas.length > 0 && <ul>{item.areas.map(child => tree(index.areas.get(item.occurrenceId + ':' + child.code)!))}</ul>}
        </li>
      })}</ul>
    </li>
  }

  function dragTarget(entry: AreaEntry, position: number) {
    const key = entry.id + ':' + position
    return {
      'data-over': target === key || undefined,
      onDragOver(event: DragEvent) {
        if (!moving) return
        event.preventDefault()
        event.stopPropagation()
        event.dataTransfer.dropEffect = 'move'
        setTarget(key)
      },
      onDrop(event: DragEvent) {
        if (!moving) return
        event.preventDefault()
        event.stopPropagation()
        setDrag(undefined)
        setTarget(undefined)
        const offset = moving.parent === entry && moving.index < position ? 1 : 0
        action(() => {
          const next = changePlacement(layout, index, moving, entry, position - offset, fitPlacement(moving, entry))
          onLayoutChange(next)
          select({ id: moving.item.occurrenceId, before: layout })
          focusBlock(moving.item.occurrenceId)
        })
      },
    }
  }

  function canvas(entry: AreaEntry) {
    const { id, area, definition, label } = entry
    const shared = area.source
    const entries = designer.blocks.filter(block => !canInsert(index, entry, block))
    const invalid = moving && canMove(index, moving, entry)
    const placement = (position: number, before = false) => <button type="button" className={before ? 'layout-insert' : 'layout-add'}
      aria-label={before ? `Вставить перед блоком ${position + 1} · ${label}` : `Добавить блок · ${label}`}
      disabled={locked || (!moving && !entries.length)} title={entries.length ? 'Добавить блок' : 'Нет доступных блоков'}
      onClick={() => setModal({ kind: 'add', area: entry, position })} {...dragTarget(entry, position)}>
      {before ? '+' : '+ Добавить блок'}
    </button>
    return <section className="layout-area" aria-label={label} tabIndex={-1} data-slot={id} data-invalid={!!invalid}
      {...dragTarget(entry, area.blocks.length)}>
      <header>
        <h4>{label}</h4>
        {!shared && <span className="layout-count" title={`${definition.mode === 'grid' ? 'Сетка · ' + definition.columns : 'Список'} · от ${definition.min} до ${definition.max} блоков`}>
          {area.blocks.length} / {definition.max}
        </span>}
        {!preview && !(layout.sharedType && !entry.ancestors.length) &&
          <button type="button" className="layout-link" disabled={locked} aria-label={`Источник · ${label}`}
            onClick={() => setModal({ kind: 'shared', area: entry })}>{shared ? 'Сменить источник' : 'Общая область'}</button>}
      </header>
      {shared ? <LinkedArea schema={schema} areaType={area.areaType} source={shared} compact depth={entry.ancestors.length + 1} /> : <>
        {area.blocks.length > 0 && <div className="layout-grid" style={{ gridTemplateColumns: `repeat(${definition.mode === 'list' ? 1 : definition.columns}, minmax(0, 1fr))` }}>
          {area.blocks.map((item, position) => {
            const occurrence = item.occurrenceId
            const block = index.blocks.get(occurrence)!
            const type = block.definition
            const title = blockTitle(item, type.label)
            return <article key={occurrence} className="layout-block" data-placement={occurrence} data-selected={selection?.id === occurrence}
              style={{ gridColumn: 'span ' + item.width, gridRow: 'span ' + item.rows, minHeight: 28 * item.rows }}>
              {placement(position, true)}
              <div className="layout-block-head" {...dragTarget(entry, position)}>
                <button type="button" className="layout-drag" draggable={!locked} disabled={locked}
                  title="Перетащить или изменить расположение" aria-label={`Переместить · ${title}`}
                  onClick={() => edit(block)}
                  onDragStart={event => {
                    event.dataTransfer.setData('text/plain', occurrence)
                    event.dataTransfer.effectAllowed = 'move'
                    setDrag(occurrence)
                  }}
                  onDragEnd={() => { setDrag(undefined); setTarget(undefined) }}>⠿</button>
                <button type="button" disabled={locked} className="layout-open" onClick={() => edit(block)} aria-pressed={selection?.id === occurrence}>
                  <span>{type.icon} {type.label}</span>
                  <BlockExtension viewKey={type.view} mode="editor" label={type.label} content={item.content} settings={item.settings}
                    columns={item.width} rows={item.rows} fallback={title !== type.label && <strong>{title}</strong>} />
                </button>
                {definition.mode === 'grid' && <button type="button" className="layout-dimensions" title={`Высота · ${item.rows}`}
                  disabled={locked} aria-label={`Размер · ${title}`} onClick={() => edit(block)}>{item.width}/{definition.columns}</button>}
              </div>
              {item.areas.length > 0 && <div className="layout-grid layout-slots" style={{ gridTemplateColumns: `repeat(${type.columns ?? 12}, minmax(0, 1fr))` }}>
                {item.areas.map(child => {
                  const slot = type.areas.find(slot => slot.code === child.code)!
                  return <div key={child.code} style={{ gridColumn: 'span ' + slot.width, gridRow: 'span ' + slot.rows }}>
                    {canvas(index.areas.get(occurrence + ':' + child.code)!)}
                  </div>
                })}
              </div>}
              {issues.filter(issue => issue.path === occurrence).map((issue, idx) =>
                <p className="content-field-error" key={idx}>{issue.message}</p>)}
            </article>
          })}
        </div>}
        {placement(area.blocks.length)}
        {issues.filter(issue => issue.path === id).map((issue, idx) => <p className="content-field-error" key={idx}>{issue.message}</p>)}
      </>}
    </section>
  }
  const previewButton = <button type="button" className="layout-preview-action" disabled={locked}
    onClick={() => setModal({ kind: 'preview' })}>Предпросмотр</button>
  const renderArea = (field: FormField) => canvas(index.areas.get(':' + field.code)!)
  return <div className="layout-workbench" data-panel={!!active} ref={container}>
    <nav className="layout-tree" aria-label="Структура материала">
      <h3>Структура материала</h3>
      <ul>{layout.areas.map(area => tree(index.areas.get(':' + area.code)!))}</ul>
    </nav>
    <div className="layout-body">
      {error && <div role="alert" className="content-alert">{error}</div>}
      {layout.sharedType ? <div className="layout-form">
        <div className="layout-tabs"><span>{index.areas.get(':root')!.label}</span>{previewButton}</div>
        <div className="layout-form-group">
          <label className="content-select-label">Название общей области
            <input className="content-editor-input" type="text" disabled={locked} value={layout.name ?? ''}
              onChange={event => onLayoutChange({ ...layout, name: event.currentTarget.value })} />
          </label>
          {issues.filter(issue => issue.path === 'name').map(issue => <p key={issue.path} className="content-field-error">{issue.message}</p>)}
          {canvas(index.areas.get(':root')!)}
        </div>
      </div> : <ContentFields {...fields} schema={schema} value={value} issues={issues} disabled={locked}
        renderArea={renderArea} tab={tab} onTabChange={setTab} actionsEnd={previewButton} onBusyChange={reportBusy} />}
    </div>
    {active && selection && <BlockPanel entry={active} key={selection.id} index={index} schema={schema} disabled={locked}
      onBusyChange={reportBusy}
      onChange={(item, area, position) => action(() => {
        onLayoutChange(changePlacement(layout, index, active, area, position, item))
        showArea(area)
      })}
      onRemove={() => action(() => {
        onLayoutChange(changePlacement(layout, index, active, null, 0, active.item))
        select(undefined)
      })}
      onDuplicate={() => action(() => insert(duplicateBlock(active.item), active.parent, active.index + 1))}
      onClose={cancel => {
        if (cancel) onLayoutChange({ ...selection.before, name: layout.name })
        select(undefined)
        setError('')
        focusBlock(selection.id)
      }} />}
    {modal?.kind === 'add' && <Dialog title={`Добавить блок · ${modal.area.label}`} close={close}>
      <BlockChooser entries={designer.blocks.filter(block => !canInsert(index, modal.area, block))}
        onChoose={block => action(() => insert(createBlock(schema, block, modal.area.definition), modal.area, modal.position))} />
    </Dialog>}
    {modal?.kind === 'shared' && <Dialog title={`Источник · ${modal.area.label}`} close={close}>
      <SourceChooser entry={modal.area} modelVersionId={schema.id} publicId={publicId} close={close}
        onChoose={source => action(() => { onLayoutChange(setSource(layout, modal.area, source)); select(undefined) })} />
    </Dialog>}
    {modal?.kind === 'preview' && <Dialog title="Предпросмотр" wide close={close}>
      <LayoutPreview layout={layout} value={value} schema={schema} />
    </Dialog>}
  </div>
}
