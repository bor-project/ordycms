import { useCallback, useEffect, useId, useMemo, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { useAppDispatch, useAppSelector } from '../../../app/hooks.ts'
import { setBranchCollapsed } from '../content-ui-slice.ts'
import type { ArrayDraft, DraftIssue, DraftNode, ModelSchemaDto, ObjectDraft, ScalarDraft, TypeSchemaDto } from '../contracts.ts'
import { createDraft, draftEquals, withDraftChanges } from '../draft.ts'
import type { FieldDefinition } from '../fields/contracts.ts'
import { fieldKinds } from '../fields/contracts.ts'
import { ValueInput } from '../fields/ValueCheck.tsx'
import { MediaInput } from './MediaInput.tsx'
import { assignMedia, selectedMedia } from './media-draft.ts'
import { CatalogList } from './CatalogList.tsx'
import { PropertyExtension } from './ExtensionViews.tsx'
import type { FormField } from '../designer-contracts.ts'
import { formTabs } from '../layout/model.ts'
import { StaticInstanceSlot } from './StaticInstanceSlot.tsx'
import { SiteFields } from './SiteFields.tsx'
import { pageSlotAt, pageSlots, sitePageAt, widgetFieldStates } from '../widgets/runtime.ts'
import './content-editor.css'
import './site-fields.css'
import './instance-tabs.css'
import './static-instance-slot.css'

interface FormOptions {
  instanceFocus?: readonly string[]
  tab?: number
  onTabChange?: (index: number) => void
  renderArea?: (field: FormField) => ReactNode
  actionsEnd?: ReactNode
}

export interface ContentFieldsProps extends FormOptions {
  allowInstanceLinks?: boolean
  schema: ModelSchemaDto
  value: DraftNode
  onChange: (next: DraftNode) => void
  disabled?: boolean
  issues?: readonly DraftIssue[]
  sessionKey?: string
  onBusyChange?: (busy: boolean) => void
}

interface FieldProps {
  allowInstanceLinks?: boolean
  field?: FieldDefinition
  form?: FormOptions
  editorKey?: string | null
  node: DraftNode
  label: string
  path: readonly string[]
  schema: ModelSchemaDto
  types: ReadonlyMap<string, TypeSchemaDto>
  onChange: (next: DraftNode) => void
  disabled: boolean
  issues: readonly DraftIssue[]
  sessionKey: string
  required?: boolean
  actions?: ReactNode
  onFileBusy: (id: string, busy: boolean) => void
  onFocusField: (path: readonly string[], target?: FocusTarget) => void
}

type FocusTarget = 'placement' | 'field' | 'add' | 'move-up' | 'move-down'

const kindLabels = {
  text: 'Текст', integer: 'Целое', decimal: 'Число', boolean: 'Логическое',
  timestamp: 'Дата и время', uuid: 'UUID', binary: 'Файл', object: 'Объект', array: 'Массив',
}

export function ContentFields({ schema, value, onChange, allowInstanceLinks, disabled = false, issues = [], sessionKey = 'content', onBusyChange, ...form }: ContentFieldsProps) {
  const types = useMemo(() => new Map(schema.types.map(type => [type.id, type])), [schema])
  const container = useRef<HTMLDivElement>(null)
  const dispatch = useAppDispatch()
  const focusFrame = useRef<number | null>(null)
  const pendingFiles = useRef(new Set<string>())
  const [pendingFile, setPendingFile] = useState(false)
  const busyCallback = useRef(onBusyChange)
  useEffect(() => {
    busyCallback.current = onBusyChange
  }, [onBusyChange])
  const onFileBusy = useCallback((id: string, busy: boolean) => {
    if (busy) {
      pendingFiles.current.add(id)
    } else {
      pendingFiles.current.delete(id)
    }
    const hasPendingFiles = pendingFiles.current.size > 0
    setPendingFile(hasPendingFiles)
    busyCallback.current?.(hasPendingFiles)
  }, [])

  const onFocusField = useCallback((path: readonly string[], target: FocusTarget = 'field') => {
    if (focusFrame.current !== null) {
      window.cancelAnimationFrame(focusFrame.current)
    }
    const pointer = toPointer(path)
    focusFrame.current = window.requestAnimationFrame(() => {
      focusFrame.current = null
      const element = container.current
      if (!element || element.dataset.editorSession !== sessionKey) {
        return
      }
      if (target === 'add') {
        const button = [...element.querySelectorAll<HTMLButtonElement>('[data-content-add-path]')]
          .find(candidate => candidate.dataset.contentAddPath === pointer)
        if (!focusControl(button)) {
          focusNearestBranch(button)
        }
        return
      }
      const fields = [...element.querySelectorAll<HTMLElement>('[data-content-path]')]
      const field = fields.find(candidate => candidate.dataset.contentPath === pointer)
        ?? (target === 'placement' && path.length === 2 ? fields.find(candidate => candidate.dataset.contentPath === toPointer(path.slice(0, 1))) : undefined)
      if (!field) {
        return
      }
      const heading = field.firstElementChild
      if (target === 'placement') {
        if (field.classList.contains('content-site-page')) {
          field.scrollIntoView({ block: 'start', inline: 'nearest' })
          field.focus({ preventScroll: true })
          return
        }
        field.scrollIntoView({ block: 'center', inline: 'nearest' })
      }
      if (target === 'move-up' || target === 'move-down') {
        const direction = target === 'move-up' ? 'up' : 'down'
        const button = heading?.querySelector<HTMLButtonElement>(`button[data-content-move="${direction}"]`)
        if (focusControl(button)) {
          return
        }
        const fallback = heading?.querySelector<HTMLButtonElement>('button:not(:disabled)')
        if (focusControl(fallback)) {
          return
        }
      }
      if (field.classList.contains('content-container-field')
        && focusControl(heading?.querySelector<HTMLButtonElement>('.content-branch-toggle'))) {
        return
      }
      const controls = field.querySelectorAll<HTMLElement>('input:not([type="file"]):not(:disabled), textarea:not(:disabled), select:not(:disabled), button[data-content-control]:not(:disabled)')
      for (const control of controls) {
        if (focusControl(control)) {
          return
        }
      }
      focusNearestBranch(field)
    })
  }, [sessionKey])

  useEffect(() => {
    if (!form.instanceFocus) return
    dispatch(setBranchCollapsed({ key: sessionKey + ':' + toPointer(form.instanceFocus), collapsed: false }))
    onFocusField(form.instanceFocus, 'placement')
  }, [dispatch, form.instanceFocus, onFocusField, sessionKey])

  useEffect(() => () => {
    pendingFiles.current.clear()
    busyCallback.current?.(false)
    if (focusFrame.current !== null) {
      window.cancelAnimationFrame(focusFrame.current)
    }
  }, [])

  return (
    <div ref={container} className="content-editor" data-editor-session={sessionKey}>
      <DraftField node={value} form={form} allowInstanceLinks={allowInstanceLinks} label={types.get(value.typeId)?.code ?? 'Значение'} path={[]} schema={schema}
        types={types} onChange={onChange} disabled={disabled || pendingFile} issues={issues} sessionKey={sessionKey} onFileBusy={onFileBusy} onFocusField={onFocusField} />
    </div>
  )
}

function DraftField(props: FieldProps) {
  const { node, path, issues } = props
  const pointer = toPointer(path)
  const ownIssues = issues.filter(issue => issue.path === pointer)
  if (path.length > 64) {
    return <p role="alert" className="content-field-error">Достигнута максимальная глубина.</p>
  }
  if (node.kind === 'object') {
    return <ObjectField {...props} node={node} ownIssues={ownIssues} />
  }
  if (node.kind === 'array') {
    return <ArrayField {...props} node={node} ownIssues={ownIssues} />
  }
  return <ScalarField {...props} node={node} ownIssues={ownIssues} />
}

interface ContainerProps extends FieldProps {
  ownIssues: readonly DraftIssue[]
}

function ObjectField(props: ContainerProps & { node: ObjectDraft }) {
  const { node, schema, types, onChange, disabled, path } = props
  const [actionError, setActionError] = useState<string | null>(null)
  const type = types.get(node.typeId)
  const definitions = type?.properties ?? []
  const states = widgetFieldStates(schema, type, node, path)
  const tabs = useMemo(() => formTabs(schema, node.typeId), [schema, node.typeId])
  const [localTab, setLocalTab] = useState(0)
  const tab = Math.min(props.form?.tab ?? localTab, tabs.length - 1)
  const selectTab = props.form?.onTabChange ?? setLocalTab

  function addProperty(code: string, typeId: string, field?: FieldDefinition) {
    setActionError(null)
    try {
      const child = createDraft(schema, typeId, path.length + 1, field)
      onChange(withDraftChanges(node, { ...node, properties: { ...node.properties, [code]: child } }))
      props.onFocusField([...path, code])
    } catch (error) {
      setActionError(error instanceof Error ? error.message : 'Не удалось добавить поле.')
    }
  }

  function changeProperty(code: string, child: DraftNode) {
    onChange(withDraftChanges(node, { ...node, properties: { ...node.properties, [code]: child } }))
  }

  function removeProperty(code: string) {
    const properties = { ...node.properties }
    delete properties[code]
    onChange(withDraftChanges(node, { ...node, properties }))
    props.onFocusField([...path, code], 'add')
  }

  function field(entry: FormField) {
    const { code, label } = entry
    if (entry.areaType) {
      const area = schema.designer?.areas.find(type => type.code === entry.areaType)
      return <div key={code} className="layout-field">{props.form?.renderArea?.(entry) ??
        <div className="layout-empty">{label} · {area?.label} · {area?.mode === 'grid' ? `Сетка ${area.columns}` : 'Список'}</div>}</div>
    }
    const property = definitions.find(item => item.code === code)
    if (!property) return null
    const state = states?.get(code)
    const required = state?.required ?? property.isRequired
    const pointer = toPointer([...path, code])
    const editorKey = schema.designer?.editors.find(editor => editor.code === entry.editor)?.key
    if (property.field?.kind === 'media') {
      const field = property.field
      const current = node.properties[code]
      return <div key={code} className="content-scalar-field" data-content-path={pointer}>
        <div className="content-field-heading">
          <span className="content-field-label">{field.name}{required && <span className="content-required"> *</span>}</span>
          <span className="content-kind">{fieldKinds.media}</span>
        </div>
        <MediaInput field={{ ...field, required }} values={selectedMedia(current)} disabled={disabled || field.readOnly}
          change={ids => {
            if (!ids.length && !required) {
              if (current) removeProperty(code)
              return
            }
            const value = current ?? createDraft(schema, property.typeDefinitionId, path.length + 1, field)
            const itemType = types.get(property.typeDefinitionId)?.itemTypeId
            changeProperty(code, assignMedia(value, ids, itemType))
          }} />
        <FieldErrors issues={props.issues.filter(issue => issue.path === pointer || issue.path.startsWith(pointer + '/'))} />
      </div>
    }
    if (!Object.hasOwn(node.properties, code)) return (
      <div className="content-optional-field" key={code}>
        <span>{label}{required && <span className="content-required" aria-hidden="true"> *</span>}</span>
        {state?.required && <FieldErrors issues={props.issues.filter(issue => issue.path === pointer)} />}
        <button type="button" className="content-editor-button" disabled={disabled || path.length >= 64}
          data-content-add-path={pointer}
          aria-label={`Добавить поле ${label}`} onClick={() => addProperty(code, property.typeDefinitionId, property.field)}>Добавить</button>
      </div>
    )
    const binding = state && property.field ? { ...property.field, required } : property.field
    return <DraftField {...props} form={undefined} editorKey={editorKey} field={binding} key={code} node={node.properties[code]} label={label}
      path={[...path, code]} required={required} onChange={next => changeProperty(code, next)}
      actions={!required ? <RemoveButton disabled={disabled} label={`Удалить поле ${label}`} onClick={() => removeProperty(code)} /> : undefined} />
  }

  const error = actionError && <p className="content-field-error" role="alert">{actionError}</p>
  const site = schema.designer?.site
  if (site && !path.length && type?.code === site.code) {
    const focus = props.form?.instanceFocus
    return <>
      <SiteFields key={props.sessionKey + ':' + (focus ? toPointer(focus) : '')} initialPage={focus?.[0]} site={site} value={node} issues={props.issues} disabled={disabled}
        change={changeProperty} renderPage={field} />
      {error}
      <FieldErrors issues={props.ownIssues} />
    </>
  }
  const slots = pageSlots(schema, type, path)
  if (slots) {
    const page = sitePageAt(schema, type, path)
    const inputs = !node.instanceRef && <div className="content-page-grid">
      {slots.map(slot => <div key={slot.code} className="content-page-slot" style={{ gridColumnEnd: 'span ' + slot.width }}>
        {field(slot)}
      </div>)}
    </div>
    return <div className="content-page-instance">
      {page && props.allowInstanceLinks
        ? <StaticInstanceSlot key={props.sessionKey} slot={page} node={node} schema={schema}
            depth={path.length} disabled={disabled} onChange={onChange}>{inputs}</StaticInstanceSlot>
        : inputs}
      {error}
      <FieldErrors issues={props.ownIssues} />
    </div>
  }
  const slot = pageSlotAt(schema, type, path)
  if (slot) {
    const fields = tabs.flatMap(tab => tab.groups.flatMap(group => group.fields))
    const inputs = !node.instanceRef && <div className="content-object-fields">{fields.map(field)}</div>
    return <ContainerField {...props} version={slot.version}>
      {props.allowInstanceLinks
        ? <StaticInstanceSlot key={props.sessionKey} slot={slot} node={node} schema={schema}
            depth={path.length} disabled={disabled} onChange={onChange}>{inputs}</StaticInstanceSlot>
        : inputs}
      {error}
    </ContainerField>
  }
  if (tabs.length) {
    const form = <div className="layout-form">
      <div className="layout-tabs">
        {tabs.map((item, index) => {
          const invalid = item.groups.some(group => group.fields.some(field => {
            const pointer = toPointer([...path, field.code])
            return props.issues.some(issue => issue.path === pointer || issue.path.startsWith(pointer + '/') || issue.path === ':' + field.code)
          }))
          return <button type="button" key={item.label} aria-pressed={tab === index} disabled={disabled} onClick={() => selectTab(index)}>
            {item.label}{invalid && <span className="content-required" aria-label="Ошибка"> •</span>}
          </button>
        })}
        {props.form?.actionsEnd}
      </div>
      {tabs[tab].groups.map(group => <section key={group.label} className="layout-form-group">
        <h3>{group.label}</h3>
        {group.fields.map(field)}
      </section>)}
      {error}
    </div>
    return path.length ? <ContainerField {...props}>{form}</ContainerField> : form
  }
  return <ContainerField {...props}>
    <div className="content-object-fields">
      {definitions.map(property => field({ code: property.code, label: property.code }))}
      {definitions.length === 0 && <span className="content-field-empty">Нет полей</span>}
    </div>
    {error}
  </ContainerField>
}

function ArrayField(props: ContainerProps & { node: ArrayDraft }) {
  const { node, schema, types, path, onChange, disabled } = props
  const [actionError, setActionError] = useState<string | null>(null)
  const itemTypeId = types.get(node.typeId)?.itemTypeId
  if (props.field?.kind === 'list') {
    return <ContainerField {...props}>
      <CatalogList field={props.field} schema={schema} node={node} disabled={disabled} onChange={onChange} />
    </ContainerField>
  }

  function addItem() {
    setActionError(null)
    if (!itemTypeId) {
      setActionError('Тип элемента не найден.')
      return
    }
    try {
      const child = createDraft(schema, itemTypeId, path.length + 1, props.field)
      onChange(withDraftChanges(node, { ...node, items: [...node.items, child] }))
      props.onFocusField([...path, String(node.items.length)])
    } catch (error) {
      setActionError(error instanceof Error ? error.message : 'Не удалось добавить элемент.')
    }
  }

  function changeItem(index: number, child: DraftNode) {
    onChange(withDraftChanges(node, { ...node, items: node.items.map((item, position) => position === index ? child : item) }))
  }

  function removeItem(index: number) {
    const items = node.items.filter((_, position) => position !== index)
    onChange(withDraftChanges(node, { ...node, items }))
    if (items.length > 0) {
      props.onFocusField([...path, String(Math.min(index, items.length - 1))])
    } else {
      props.onFocusField(path, 'add')
    }
  }

  function moveItem(index: number, target: number) {
    const items = [...node.items]
    const [item] = items.splice(index, 1)
    items.splice(target, 0, item)
    onChange(withDraftChanges(node, { ...node, items }))
    props.onFocusField([...path, String(target)], target < index ? 'move-up' : 'move-down')
  }

  return (
    <ContainerField {...props}>
      <div className="content-array-fields">
        {node.items.map((item, index) => (
          <DraftField {...props} key={`${item.sourceId ?? 'new'}:${index}`} node={item} path={[...path, String(index)]}
            label={`Элемент ${index + 1}`} required={false} onChange={next => changeItem(index, next)}
            actions={<>
              <button type="button" className="content-editor-icon" disabled={disabled || (props.field && !props.field.sortable) || index === 0}
                data-content-move="up"
                aria-label={`Переместить элемент ${index + 1} вверх`} title="Переместить вверх" onClick={() => moveItem(index, index - 1)}>↑</button>
              <button type="button" className="content-editor-icon" disabled={disabled || (props.field && !props.field.sortable) || index === node.items.length - 1}
                data-content-move="down"
                aria-label={`Переместить элемент ${index + 1} вниз`} title="Переместить вниз" onClick={() => moveItem(index, index + 1)}>↓</button>
              <RemoveButton disabled={disabled} label={`Удалить элемент ${index + 1}`} onClick={() => removeItem(index)} />
            </>} />
        ))}
        {node.items.length === 0 && <span className="content-field-empty">Нет элементов</span>}
        <div>
          <button type="button" className="content-editor-button" disabled={disabled || !itemTypeId || path.length >= 64 || (!!props.field?.manyMax && node.items.length >= Number(props.field.manyMax))}
            data-content-add-path={toPointer(path)}
            aria-label={`Добавить элемент в ${props.label}`} onClick={addItem}>Добавить</button>
        </div>
      </div>
      {actionError && <p className="content-field-error" role="alert">{actionError}</p>}
    </ContainerField>
  )
}

function ContainerField({ node, label, path, required, ownIssues, issues, sessionKey, actions, version, children }: ContainerProps & { version?: string; children: ReactNode }) {
  const id = useId()
  const pointer = toPointer(path)
  const dispatch = useAppDispatch()
  const collapseKey = `${sessionKey}:${pointer}`
  const storedCollapsed = useAppSelector(state => Object.hasOwn(state.contentUi.collapsedPaths, collapseKey) && state.contentUi.collapsedPaths[collapseKey])
  const hasNestedIssue = issues.some(issue => issue.path === pointer || issue.path.startsWith(`${pointer}/`))
  const collapsed = Boolean(storedCollapsed && !hasNestedIssue)
  return (
    <section className="content-container-field" data-content-path={pointer} aria-labelledby={`${id}-label`}>
      <div className="content-field-heading">
        <button type="button" className="content-branch-toggle" aria-expanded={!collapsed} aria-controls={`${id}-body`}
          onClick={() => dispatch(setBranchCollapsed({ key: collapseKey, collapsed: !collapsed }))}>
          <span className="content-branch-caret" data-expanded={!collapsed} aria-hidden="true">▸</span>
          <span id={`${id}-label`}>{label}{required && <span className="content-required" aria-hidden="true"> *</span>}</span>
          {version ? <span className="content-field-version">v{version}</span>
            : <span className="content-kind">{kindLabels[node.kind]}</span>}
        </button>
        {actions && <div className="content-field-actions">{actions}</div>}
      </div>
      <div id={`${id}-body`} hidden={collapsed} className="content-container-body">
        {children}
        <FieldErrors issues={ownIssues} />
      </div>
    </section>
  )
}

function ScalarField(props: ContainerProps & { node: ScalarDraft }) {
  const { node, label, types, required, ownIssues, disabled, onChange, actions, path } = props
  const id = useId()
  const enumeration = types.get(node.typeId)?.enumeration
  const change = (value: string | boolean) => onChange(withDraftChanges(node, { ...node, value }))
  const attributes = { id, disabled, 'aria-invalid': ownIssues.length > 0 || undefined, 'aria-describedby': ownIssues.length ? `${id}-errors` : undefined, 'aria-required': required || undefined }
  const selectedOption = enumeration?.findIndex(option => draftEquals(node, { ...node, value: option.value })) ?? -1

  const input = props.field && node.kind !== 'binary' ? (
        <ValueInput field={props.field} name={id} attributes={{ ...attributes, className: 'content-editor-input' }}
          value={String(node.value)} change={selected => change(node.kind === 'boolean' ? selected === 'true' : selected)} />
      ) : enumeration ? (
        <select {...attributes} className="content-editor-input" value={selectedOption < 0 ? '' : String(selectedOption)}
          onChange={event => {
            const option = enumeration[Number(event.currentTarget.value)]
            if (option) {
              change(option.value)
            }
          }}>
          {selectedOption < 0 && <option value="" disabled>Выберите значение</option>}
          {enumeration.map((option, index) => <option key={index} value={String(index)}>{typeof option.value === 'boolean' ? option.value ? 'Да' : 'Нет' : option.value}</option>)}
        </select>
      ) : node.kind === 'boolean' ? (
        <div className="content-boolean-control"><input {...attributes} type="checkbox" checked={node.value === true}
          onChange={event => change(event.currentTarget.checked)} /><span aria-hidden="true">{node.value === true ? 'Да' : 'Нет'}</span></div>
      ) : node.kind === 'text' && props.editorKey !== 'text' ? (
        <textarea {...attributes} className="content-editor-input content-editor-textarea" value={String(node.value)} rows={3}
          onChange={event => change(event.currentTarget.value)} />
      ) : node.kind === 'binary' ? (
        <BinaryField id={id} value={String(node.value)} label={label} disabled={disabled} onChange={change} onFileBusy={props.onFileBusy} />
      ) : (
        <input {...attributes} type="text" className="content-editor-input" value={String(node.value)} spellCheck={false} autoComplete="off"
          inputMode={node.kind === 'integer' ? 'numeric' : node.kind === 'decimal' ? 'decimal' : 'text'}
          placeholder={node.kind === 'timestamp' ? '2026-11-28T12:00:00Z' : node.kind === 'uuid' ? '00000000-0000-0000-0000-000000000000' : undefined}
          title={node.kind === 'timestamp' ? 'ISO 8601' : undefined} onChange={event => change(event.currentTarget.value)} />
      )
  const extension = props.editorKey && props.editorKey !== node.kind && props.editorKey !== 'multiline' && !enumeration
  return (
    <div className="content-scalar-field" data-content-path={toPointer(path)}>
      <div className="content-field-heading">
        <label className="content-field-label" htmlFor={id}>{label}{required && <span className="content-required" aria-hidden="true"> *</span>}</label>
        <span className="content-kind">{props.field ? fieldKinds[props.field.kind] ?? props.field.kind : kindLabels[node.kind]}</span>
        {actions && <div className="content-field-actions">{actions}</div>}
      </div>
      {extension ? <PropertyExtension editorKey={props.editorKey} fallback={input} id={id} disabled={disabled} label={label}
        required={!!required} kind={node.kind} value={node.value} onChange={change} errors={ownIssues.map(issue => issue.message)} /> : input}
      <FieldErrors id={`${id}-errors`} issues={ownIssues} />
    </div>
  )
}

function BinaryField({ id, value, label, disabled, onChange, onFileBusy }: { id: string; value: string; label: string; disabled: boolean; onChange: (value: string) => void; onFileBusy: (id: string, busy: boolean) => void }) {
  const input = useRef<HTMLInputElement>(null)
  const generation = useRef(0)
  const [fileError, setFileError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const length = value.length / 4 * 3 - (value.endsWith('==') ? 2 : value.endsWith('=') ? 1 : 0)

  useEffect(() => () => {
    generation.current++
    onFileBusy(id, false)
  }, [id, onFileBusy])

  async function readFile(file: File | undefined) {
    if (!file) {
      return
    }
    setFileError(null)
    if (file.size > 1_048_576) {
      setFileError('Размер файла превышает 1 МБ.')
      return
    }
    const current = ++generation.current
    setBusy(true)
    onFileBusy(id, true)
    try {
      const bytes = new Uint8Array(await file.arrayBuffer())
      let text = ''
      for (let offset = 0; offset < bytes.length; offset += 32_768) {
        text += String.fromCharCode(...bytes.subarray(offset, offset + 32_768))
      }
      if (current === generation.current) {
        onChange(btoa(text))
      }
    } catch {
      if (current === generation.current) {
        setFileError('Не удалось прочитать файл.')
      }
    } finally {
      if (current === generation.current) {
        setBusy(false)
        onFileBusy(id, false)
      }
    }
  }

  function download() {
    setFileError(null)
    try {
      const bytes = Uint8Array.from(atob(value), character => character.charCodeAt(0))
      const url = URL.createObjectURL(new Blob([bytes], { type: 'application/octet-stream' }))
      const link = document.createElement('a')
      link.href = url
      link.download = `${label.replace(/[^a-zA-Z0-9_-]/g, '_') || 'content'}.bin`
      link.click()
      setTimeout(() => URL.revokeObjectURL(url), 0)
    } catch {
      setFileError('Не удалось скачать файл.')
    }
  }

  return (
    <div className="content-binary-field">
      <input ref={input} id={`${id}-file`} type="file" className="content-file-input" disabled={disabled || busy}
        tabIndex={-1} aria-hidden="true"
        onChange={event => {
          const file = event.currentTarget.files?.[0]
          event.currentTarget.value = ''
          void readFile(file)
        }} />
      <span className="content-binary-size">{busy ? 'Загрузка…' : `${length.toLocaleString('ru-RU')} Б`}</span>
      <button id={id} type="button" className="content-editor-button" disabled={disabled || busy}
        data-content-control
        aria-label={`Выбрать файл ${label}`} aria-describedby={fileError ? `${id}-file-error` : undefined}
        onClick={() => input.current?.click()}>Выбрать файл</button>
      <button type="button" className="content-editor-button" disabled={disabled || busy || !value}
        aria-label={`Скачать файл ${label}`} onClick={download}>Скачать</button>
      <button type="button" className="content-editor-button" disabled={disabled || busy || !value}
        aria-label={`Очистить файл ${label}`} onClick={() => onChange('')}>Очистить</button>
      {fileError && <p className="content-field-error" id={`${id}-file-error`} role="alert">{fileError}</p>}
    </div>
  )
}

function RemoveButton({ disabled, label, onClick }: { disabled: boolean; label: string; onClick: () => void }) {
  return <button type="button" className="content-editor-icon content-editor-remove" disabled={disabled} aria-label={label} title={label} onClick={onClick}>×</button>
}

function FieldErrors({ issues, id }: { issues: readonly DraftIssue[]; id?: string }) {
  if (issues.length === 0) {
    return null
  }
  return <ul id={id} className="content-field-errors" role="alert">{issues.map((issue, index) => <li key={`${issue.message}:${index}`}>{issue.message}</li>)}</ul>
}

function toPointer(path: readonly string[]) {
  return path.length === 0 ? '' : '/' + path.map(part => part.replaceAll('~', '~0').replaceAll('/', '~1')).join('/')
}

function focusControl(element: HTMLElement | null | undefined) {
  if (!element || element.hasAttribute('disabled') || element.closest('[hidden]') || element.getClientRects().length === 0) {
    return false
  }
  element.focus()
  return document.activeElement === element
}

function focusNearestBranch(element: HTMLElement | null | undefined) {
  let branch = element?.closest<HTMLElement>('.content-container-field')
  while (branch) {
    if (focusControl(branch.firstElementChild?.querySelector<HTMLButtonElement>('.content-branch-toggle'))) {
      return
    }
    branch = branch.parentElement?.closest<HTMLElement>('.content-container-field')
  }
}
