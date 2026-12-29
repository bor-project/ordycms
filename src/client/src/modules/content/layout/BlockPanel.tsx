import { useState } from 'react'
import { ContentFields } from '../components/ContentFields.tsx'
import type { ModelSchemaDto } from '../contracts.ts'
import { validateDraft } from '../draft.ts'
import type { AreaEntry, BlockDraft, BlockEntry, LayoutIndex } from './model.ts'
import { canInsert, canMove, canRemove, fitPlacement, widths } from './model.ts'

interface Props {
  entry: BlockEntry
  index: LayoutIndex
  schema: ModelSchemaDto
  disabled: boolean
  onChange: (item: BlockDraft, area: AreaEntry, position: number) => void
  onBusyChange: (busy: boolean) => void
  onDuplicate: () => void
  onRemove: () => void
  onClose: (cancel?: boolean) => void
}

export function BlockPanel({ entry, index, schema, disabled, onChange, onBusyChange, onDuplicate, onRemove, onClose }: Props) {
  const { parent, item, definition, index: position } = entry
  const [settings, setSettings] = useState(false)
  const rows = parent.definition.mode === 'list' ? [1] : Array.from({ length: definition.maxRows - definition.minRows + 1 }, (_, idx) => idx + definition.minRows)
  const contentErrors = validateDraft(item.content, schema)
  const settingsErrors = item.settings ? validateDraft(item.settings, schema) : []
  const removeError = canRemove(index, entry)
  const copyError = canInsert(index, parent, definition)
  const update = (patch: Partial<BlockDraft>) => onChange({ ...item, ...patch }, parent, position)

  function move(target: AreaEntry) {
    if (parent === target) return
    onChange(fitPlacement(entry, target), target, target.area.blocks.length)
  }

  return <aside aria-label="Редактор блока" className="layout-inspector" tabIndex={-1}>
    <header>
      <h3>{definition.icon} {definition.label}</h3>
      <button type="button" className="content-editor-icon" disabled={disabled} onClick={() => onClose(true)} aria-label="Отменить правки блока">×</button>
    </header>
    {item.settings && <div className="layout-tabs">
      <button type="button" aria-pressed={!settings} disabled={disabled} onClick={() => setSettings(false)}>Содержание{contentErrors.length > 0 && ' •'}</button>
      <button type="button" aria-pressed={settings} disabled={disabled} onClick={() => setSettings(true)}>Настройки{settingsErrors.length > 0 && ' •'}</button>
    </div>}
    <ContentFields key={settings ? 'settings' : 'content'} schema={schema} value={settings ? item.settings! : item.content}
      sessionKey={item.occurrenceId + (settings ? ':settings' : ':content')}
      onChange={next => update(settings ? { settings: next } : { content: next })}
      onBusyChange={onBusyChange} issues={settings ? settingsErrors : contentErrors} disabled={disabled} />
    <h4>Расположение</h4>
    <div className="layout-placement">
      <label className="content-select-label">Область
        <select className="content-select" disabled={disabled} value={parent.id} onChange={event => move(index.areas.get(event.currentTarget.value)!)}>
          {[...index.areas.values()].map(area => {
            const reason = canMove(index, entry, area)
            return <option key={area.id} value={area.id} title={reason || area.path} disabled={!!reason}>{area.path}</option>
          })}
        </select>
      </label>
      <label className="content-select-label">Позиция
        <select className="content-select" value={position} disabled={disabled} onChange={event => onChange(item, parent, Number(event.currentTarget.value))}>
          {parent.area.blocks.map((block, index) => <option key={block.occurrenceId} value={index}>{index + 1} из {parent.area.blocks.length}</option>)}
        </select>
      </label>
      {parent.definition.mode === 'grid' && <>
        <label className="content-select-label">Ширина
          <select className="content-select" value={item.width} disabled={disabled} onChange={event => update({ width: Number(event.currentTarget.value) })}>
            {widths(definition, parent.definition).map(width => <option key={width} value={width}>{width} / {parent.definition.columns}</option>)}
          </select>
        </label>
        <label className="content-select-label">Высота в строках
          <select className="content-select" value={item.rows} disabled={disabled} onChange={event => update({ rows: Number(event.currentTarget.value) })}>
            {rows.map(height => <option key={height}>{height}</option>)}
          </select>
        </label>
      </>}
    </div>
    <div className="layout-actions">
      <button type="button" className="content-action" title={copyError} disabled={disabled || !!copyError} onClick={onDuplicate}>Повторить блок</button>
      <button type="button" className="content-action danger" title={removeError} disabled={disabled || !!removeError} onClick={onRemove}>Удалить</button>
    </div>
    <div className="layout-actions">
      <button type="button" className="content-action" disabled={disabled} onClick={() => onClose(true)}>Отмена</button>
      <button type="button" className="content-action primary" disabled={disabled || !!contentErrors.length || !!settingsErrors.length} onClick={() => onClose()}>Готово</button>
    </div>
  </aside>
}
