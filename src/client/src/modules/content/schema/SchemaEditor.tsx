import { useEffect, useRef, useState } from 'react'
import { useSearchParams } from 'react-router'
import { ContentEditor } from '../components/ContentEditor.tsx'
import { createDraft, validateDraft } from '../draft.ts'
import type { FormField, FormType } from '../designer-contracts.ts'
import type { SchemaCatalogDto, SchemaDraft, SchemaIssue, SchemaTypeDraft } from './contracts.ts'
import { Errors } from './DesignerControls.tsx'
import { FieldInspector } from './FieldInspector.tsx'
import { FormCanvas, LayoutInspector } from './FormCanvas.tsx'
import type { FormPanel } from './FormCanvas.tsx'
import { GridDesigner } from './GridDesigner.tsx'
import { Relations, TypeInspector } from './TypeInspector.tsx'
import { formParts, getDesigner, getFields, kindLabels, previewSchema, roleLabels, typeUsages, withForm } from './designer.ts'
import './schema-editor.css'

export interface SchemaEditorProps {
  value: SchemaDraft
  catalog: SchemaCatalogDto
  onChange: (next: SchemaDraft) => void
  disabled?: boolean
  issues?: readonly SchemaIssue[]
  sessionKey?: string
  onBusyChange?: (busy: boolean) => void
  onPendingChange?: (editing: boolean) => void
}

type Panel = FormPanel | { kind: 'new' | 'type' | 'compositions' | 'children' }
type View = 'form' | 'structure' | 'usage'
const sections = [
  ['document', 'Документы'], ['element', 'Вложенные элементы'],
  ['composition', 'Композиции'], ['value', 'Типы значений'],
]

export function SchemaEditor({ value, catalog, onChange, disabled = false, issues = [], sessionKey = 'schema',
  onBusyChange, onPendingChange }: SchemaEditorProps) {
  const designer = getDesigner(value)
  const [params] = useSearchParams()
  const initial = designer.types.find(item => item.code === params.get('type'))
  const highlight = params.get('focus')
  const focused = !!initial && !!highlight && !!params.get('back')?.startsWith('/fields?')
  const container = useRef<HTMLDivElement>(null)
  const [selected, setSelected] = useState(() => value.types.find(t => t.code === initial?.code)?.key ?? '')
  useEffect(() => {
    if (!highlight) return
    window.scrollTo(0, 0)
    container.current?.querySelector('.designer-field-row.selected')?.scrollIntoView({ block: 'nearest' })
  }, [highlight])
  const [view, setView] = useState<View>('form')
  const [tab, setTab] = useState(() => Math.max(0, initial ? formParts(designer, initial)
    .flatMap(part => part.tabs.map(tab => ({ tab, code: part.code })))
    .findIndex(({ tab, code }) => code === (params.get('owner') ?? initial.code)
      && tab.groups.some(group => group.fields.some(f => f.code === highlight))) : 0))
  const [gridField, setGridField] = useState('')
  const [panel, setPanel] = useState<Panel>()
  const [preview, setPreview] = useState(false)
  const [busy, setBusy] = useState(false)
  const findForm = (code: string) => designer.types.find(item => item.code === code)
  const type = value.types.find(item => item.key === selected)
    ?? value.types.find(item => findForm(item.code)?.role === 'document') ?? value.types[0]
  const form = type && findForm(type.code)
  const blockField = form && getFields(form).find(field => field.code === gridField && field.areaType)
  const usages = type ? typeUsages(value, type.key) : []
  const locked = !!panel || disabled || busy
  const relevant = issues.filter(issue => issue.path !== '/code' && (value.types.length > 0 || issue.path !== '/types'))
  const selectedField = form && panel?.kind === 'field'
    ? form.tabs[panel.location.tab].groups[panel.location.group].fields[panel.location.field]?.code : undefined

  function select(code: string) {
    setSelected(value.types.find(item => item.code === code)?.key ?? '')
    setTab(0)
    setView('form')
    setGridField('')
    setPreview(false)
  }
  function open(next?: Panel) {
    setPanel(next)
    onPendingChange?.(!!next)
  }
  function apply(next: SchemaDraft) {
    open()
    onChange(next)
  }
  function changeForm(next: FormType, index: number) {
    setTab(index)
    apply({ ...value, designer: withForm(designer, next) })
  }
  function changeType(next: SchemaDraft) {
    if (panel?.kind === 'new') {
      setSelected(next.types.at(-1)!.key)
      setTab(0)
      setView('form')
    } else if (!next.types.some(item => item.key === selected)) {
      setSelected('')
      setTab(0)
    }
    apply(next)
  }
  function required(code: string, field: FormField) {
    const source = value.types.find(item => item.code === code)
    return source?.properties.some(item => item.code === field.code && item.isRequired) ?? false
  }
  function editorLabel(code: string, field: FormField) {
    const source = value.types.find(item => item.code === code)
    const property = source?.properties.find(item => item.code === field.code)
    const target = value.types.find(item => item.key === property?.typeKey)
    const area = designer.areas.find(item => item.code === field.areaType)
    if (field.fieldRef) return 'Поле v' + field.fieldRef.version
    if (area) return area.mode === 'grid' ? 'Сетка блоков' : 'Список блоков'
    return designer.editors.find(item => item.code === field.editor)?.label
      ?? (target ? findForm(target.code)?.label ?? kindLabels[target.kind] : 'Нет типа')
  }
  const editing = { draft: value, catalog, onChange: apply, onCancel: () => open() }

  if (blockField && form) return <GridDesigner draft={value} catalog={catalog} field={blockField} form={form}
    onChange={onChange} onPendingChange={onPendingChange} onClose={() => setGridField('')} disabled={disabled} />

  return <div className="schema-editor" ref={container} data-schema-session={sessionKey}>
    <Errors issues={relevant} />
    <div className={'designer-layout' + (panel ? ' inspecting' : '') + (focused ? ' focused' : '')}>
      {!focused && <fieldset className="designer-card designer-tree" disabled={locked}>
        <h3>Типы схемы</h3>
        {sections.map(([key, title]) => {
          const items = value.types.filter(item => (findForm(item.code)?.role ?? 'value') === key)
          return !!items.length && <div className="designer-branch" key={key}>
            <h5>{title}</h5>
            {items.map(item => <button key={item.key} type="button" aria-pressed={type?.key === item.key}
              onClick={() => select(item.code)}>{findForm(item.code)?.label ?? item.code}</button>)}
          </div>
        })}
        <button type="button" className="schema-button" disabled={value.types.length >= catalog.limits.maxTypes}
          onClick={() => { setPreview(false); open({ kind: 'new' }) }}>+ Добавить тип</button>
      </fieldset>}
      <fieldset className="designer-card designer-canvas" disabled={locked}>
        {type ? <>
          <div className="designer-bar">
            <div className="designer-caption"><h3>{form?.label ?? type.code}</h3>
              <small>{form ? roleLabels[form.role] + ' · ' + type.code : kindLabels[type.kind]}</small></div>
            <button type="button" className="schema-button" onClick={() => open({ kind: 'type' })}>Настройки типа</button>
          </div>
          <div className="designer-nav">
            <button type="button" aria-pressed={view === 'form'} onClick={() => { setView('form'); setPreview(false) }}>{form ? 'Форма' : 'Значение'}</button>
            {form && <button type="button" aria-pressed={view === 'structure'} onClick={() => setView('structure')}>Структура</button>}
            <button type="button" aria-pressed={view === 'usage'} onClick={() => setView('usage')}>Использование</button>
            {form && <button type="button" className="schema-button" onClick={() => open({ kind: 'compositions' })}>Композиции · {form.compositions.length}</button>}
          </div>
          {view === 'usage' ? <>
            {!usages.length && <div className="designer-empty">Нет связей</div>}
            {usages.map((usage, index) => <button key={index} type="button" className="designer-link" disabled={!usage.code}
              onClick={() => select(usage.code)}>{usage.label}</button>)}
          </> : view === 'structure' && form ? <>
            {form.role === 'document' && <>
              <div className="designer-bar"><h4>Дочерние документы</h4>
                <button className="schema-button" type="button" onClick={() => open({ kind: 'children' })}>Выбрать документы</button></div>
              <div className="designer-chips">{form.children.map(code => <span key={code}>{findForm(code)?.label}</span>)}</div>
            </>}
            <h4>Композиции</h4>
            {form.compositions.map(code => <button type="button" key={code} className="designer-link" onClick={() => select(code)}>{findForm(code)?.label} ›</button>)}
            <h4>Блочные свойства</h4>
            {getFields(form).filter(item => item.areaType).map(item => <button key={item.code} type="button" className="designer-link"
              onClick={() => setGridField(item.code)}>{item.label} · {editorLabel(type.code, item)} ›</button>)}
          </> : preview && !relevant.length ? <Preview type={type} draft={value} catalog={catalog} close={() => setPreview(false)} />
            : form ? <FormCanvas form={form} designer={designer} active={tab} setActive={setTab} selected={selectedField ?? (form.code === initial?.code ? highlight ?? undefined : undefined)}
              onChange={changeForm} open={open} openType={select} openGrid={setGridField}
              preview={() => setPreview(true)} canPreview={!relevant.length} editorLabel={editorLabel} required={required} locked={locked} />
            : <ValueSummary type={type} draft={value} />}
        </> : <div className="designer-empty">
          <h3>Новая схема</h3>
          <button type="button" className="content-action primary" onClick={() => open({ kind: 'new' })}>Создать первый тип</button>
        </div>}
      </fieldset>
      {(panel?.kind === 'new' || panel?.kind === 'type') && <TypeInspector {...editing} onChange={changeType}
        initial={panel.kind === 'type' ? type : undefined} disabled={disabled || busy}
        onBusyChange={next => { setBusy(next); onBusyChange?.(next) }} />}
      {form && (panel?.kind === 'compositions' || panel?.kind === 'children') && <Relations {...editing} form={form} compositions={panel.kind === 'compositions'} />}
      {form && panel?.kind === 'field' && <FieldInspector {...editing} form={form} type={type} location={panel.location}
        onApply={(next, index, grid) => { setTab(index); apply(next); setGridField(grid ?? '') }} />}
      {form && (panel?.kind === 'tab' || panel?.kind === 'group') && <LayoutInspector form={form} panel={panel} onChange={changeForm} onCancel={editing.onCancel} />}
    </div>
  </div>
}

function ValueSummary({ type, draft }: { type: SchemaTypeDraft; draft: SchemaDraft }) {
  const itemType = draft.types.find(item => item.key === type.itemTypeKey)
  return <>
    {itemType && <h4>Тип элемента · {itemType.code}</h4>}
    <h4>Ограничения · {type.constraints.length}</h4>
    <div className="designer-chips">
      {type.constraints.map(item => <span key={item.key}>{item.code} · {String(item.value)}</span>)}
    </div>
    {type.enumeration && <>
      <h4>Перечисление</h4>
      <div className="designer-chips">{type.enumeration.map((item, index) => <span key={index}>{String(item).slice(0, 60)}</span>)}</div>
    </>}
  </>
}

function Preview({ type, draft, catalog, close }: {
  type: SchemaTypeDraft; draft: SchemaDraft; catalog: SchemaCatalogDto; close: () => void
}) {
  const [narrow, setNarrow] = useState(false)
  const [schema] = useState(() => previewSchema(draft, catalog))
  const [value, setValue] = useState(() => {
    try { return createDraft(schema, type.key) }
    catch { return null }
  })
  return <>
    <div className="designer-bar">
      <button type="button" className="schema-button" onClick={() => setNarrow(!narrow)}>{narrow ? 'Широкий экран' : 'Узкий экран'}</button>
      <button type="button" className="schema-button" onClick={close}>Закрыть предпросмотр</button>
    </div>
    <div className={narrow ? 'designer-preview narrow' : 'designer-preview'}>
      {value ? <ContentEditor schema={schema} value={value} onChange={setValue} issues={validateDraft(value, schema)} sessionKey="preview" preview />
        : <div role="alert">Форма слишком сложная. Проверьте вложенность обязательных полей.</div>}
    </div>
  </>
}
