import { useCallback, useEffect, useId, useRef, useState } from 'react'
import type { ScalarKind, ScalarValue, ValueKind } from '../contracts.ts'
import { ContentEditor } from '../components/ContentEditor.tsx'
import type { SchemaCatalogDto, SchemaDraft, SchemaIssue, SchemaPropertyDraft, SchemaRuleDraft, SchemaTypeDraft } from './contracts.ts'
import { defaultScalar, isScalar, newProperty, newRule, newType, scalarSchema } from './model.ts'
import './schema-editor.css'

export interface SchemaEditorProps {
  value: SchemaDraft
  catalog: SchemaCatalogDto
  onChange: (next: SchemaDraft) => void
  disabled?: boolean
  issues?: readonly SchemaIssue[]
  sessionKey?: string
  onBusyChange?: (busy: boolean) => void
}

const kindLabels: Record<ValueKind, string> = {
  text: 'Текст', integer: 'Целое', decimal: 'Число', boolean: 'Логическое', timestamp: 'Дата и время',
  uuid: 'UUID', binary: 'Файл', object: 'Объект', array: 'Массив',
}
const ruleLabels: Record<string, string> = {
  min_length: 'Минимум символов', max_length: 'Максимум символов', pattern: 'Регулярное выражение',
  minimum: 'Минимальное значение', maximum: 'Максимальное значение', multiple_of: 'Кратность',
  min_items: 'Минимум элементов', max_items: 'Максимум элементов',
}

export function SchemaEditor({ value, catalog, onChange, disabled = false, issues = [], sessionKey = 'schema', onBusyChange }: SchemaEditorProps) {
  const id = useId()
  const [selected, setSelected] = useState<string | null>(null)
  const [fileBusy, setFileBusy] = useState(false)
  const container = useRef<HTMLDivElement>(null)
  const focusFrame = useRef<number | null>(null)
  const pending = useRef(new Set<string>())
  const busyCallback = useRef(onBusyChange)
  const type = value.types.find(candidate => candidate.key === selected) ?? value.types[0]
  const locked = disabled || fileBusy
  useEffect(() => { busyCallback.current = onBusyChange }, [onBusyChange])
  const onFileBusy = useCallback((key: string, busy: boolean) => {
    if (busy) pending.current.add(key)
    else pending.current.delete(key)
    const next = pending.current.size > 0
    setFileBusy(next)
    busyCallback.current?.(next)
  }, [])
  useEffect(() => () => {
    pending.current.clear()
    busyCallback.current?.(false)
    if (focusFrame.current !== null) window.cancelAnimationFrame(focusFrame.current)
  }, [])

  function focus(key: string) {
    if (focusFrame.current !== null) window.cancelAnimationFrame(focusFrame.current)
    focusFrame.current = window.requestAnimationFrame(() => {
      focusFrame.current = null
      const root = container.current
      if (root?.dataset.schemaSession !== sessionKey) return
      const target = [...root.querySelectorAll<HTMLElement>('[data-schema-focus]')].find(element => element.dataset.schemaFocus === key)
      if (!target || target.hasAttribute('disabled')) return
      const control = target.matches('input,select,button,textarea') ? target
        : target.querySelector<HTMLElement>('input:not([type="file"]),textarea,select,button[data-content-control]') ?? target.querySelector<HTMLElement>('button')
      control?.focus()
    })
  }
  function changeType(next: SchemaTypeDraft) {
    onChange({ ...value, types: value.types.map(candidate => candidate.key === next.key ? next : candidate) })
  }
  function addType() {
    const next = newType()
    onChange({ ...value, types: [...value.types, next] })
    setSelected(next.key)
    focus(`type:${next.key}`)
  }
  function removeType() {
    if (!type) return
    const index = value.types.findIndex(candidate => candidate.key === type.key)
    const types = value.types.filter(candidate => candidate.key !== type.key)
    const next = types[Math.min(index, types.length - 1)]
    onChange({ ...value, types })
    setSelected(next?.key ?? null)
    focus(next ? `type:${next.key}` : 'add-type')
  }
  function updateProperty(property: SchemaPropertyDraft) {
    if (type) changeType({ ...type, properties: type.properties.map(candidate => candidate.key === property.key ? property : candidate) })
  }

  const typePath = type ? `/types/${type.key}` : ''
  const globalIssues = issues.filter(issue => issue.path === '/types')
  const hiddenIssues = issues.filter(issue => issue.path.startsWith('/types/') && !issue.path.startsWith(`${typePath}/`))
  return (
    <div className="schema-editor" ref={container} data-schema-session={sessionKey}>
      <div className="schema-types-heading"><h3>Типы <span>{value.types.length}</span></h3>
        <button type="button" className="schema-button" disabled={locked || value.types.length >= catalog.limits.maxTypes}
          data-schema-focus="add-type" onClick={addType}>Добавить тип</button>
      </div>
      <Errors issues={globalIssues} />
      {hiddenIssues.length > 0 && <div className="schema-other-errors" role="alert">
        {value.types.filter(candidate => candidate.key !== type?.key && issues.some(issue => issue.path.startsWith(`/types/${candidate.key}/`)))
          .map((candidate, index) => <button type="button" className="schema-error-link" disabled={locked} key={candidate.key}
            onClick={() => { setSelected(candidate.key); focus(`type:${candidate.key}`) }}>{candidate.code || `Тип ${index + 1}`}: есть ошибки</button>)}
      </div>}
      {type ? <>
        <div className="schema-type-picker">
          <label className="schema-field" htmlFor={`${id}-selected`}>Тип
            <select id={`${id}-selected`} className="schema-input" value={type.key} disabled={locked}
              onChange={event => { setSelected(event.currentTarget.value); focus(`type:${event.currentTarget.value}`) }}>
              {value.types.map((candidate, index) => <option key={candidate.key} value={candidate.key}>{candidate.code || `Тип ${index + 1}`} · {kindLabels[candidate.kind]}</option>)}
            </select>
          </label>
          <button type="button" className="schema-button schema-remove-type" disabled={locked} onClick={removeType}>Удалить тип</button>
        </div>
        <section className="schema-type-card" aria-label={`Тип ${type.code || 'без кода'}`} key={type.key}>
          <div className="schema-type-fields">
            <Field label="Код типа" path={`${typePath}/code`} issues={issues}>
              {attributes => <input {...attributes} className="schema-input" data-schema-focus={`type:${type.key}`} disabled={locked}
                value={type.code} maxLength={catalog.limits.maxCodeLength} spellCheck={false} autoComplete="off"
                onChange={event => changeType({ ...type, code: event.currentTarget.value })} />}
            </Field>
            <Field label="Вид типа" path={`${typePath}/kind`} issues={issues}>
              {attributes => <select {...attributes} className="schema-input" disabled={locked} value={type.kind}
                onChange={event => changeType({ ...type, kind: event.currentTarget.value as ValueKind })}>
                {catalog.kinds.map(kind => <option value={kind.code} key={kind.code}>{kindLabels[kind.code]}</option>)}
              </select>}
            </Field>
          </div>
          {type.kind === 'array' && <Field label="Тип элемента" path={`${typePath}/itemTypeKey`} issues={issues}>
            {attributes => <TypeSelect {...attributes} value={type.itemTypeKey ?? ''} types={value.types} disabled={locked}
              onChange={key => changeType({ ...type, itemTypeKey: key || null })} />}
          </Field>}
          <Rules value={type.constraints} kind={type.kind} path={`${typePath}/constraints`} catalog={catalog} disabled={locked} issues={issues}
            onChange={constraints => changeType({ ...type, constraints })} onFocus={focus} />
          {type.kind === 'object' && <section className="schema-section" aria-label="Свойства">
            <div className="schema-section-heading"><h4>Свойства <span>{type.properties.length}</span></h4>
              <button type="button" className="schema-button" disabled={locked || type.properties.length >= catalog.limits.maxPropertiesPerType}
                data-schema-focus={`add-property:${type.key}`} onClick={() => {
                  const property = newProperty(value.types.find(candidate => candidate.key !== type.key)?.key ?? type.key)
                  changeType({ ...type, properties: [...type.properties, property] })
                  focus(`property:${property.key}`)
                }}>Добавить свойство</button>
            </div>
            <Errors issues={issues.filter(issue => issue.path === `${typePath}/properties`)} />
            {type.properties.map((property, index) => {
              const path = `${typePath}/properties/${property.key}`
              const target = value.types.find(candidate => candidate.key === property.typeKey)
              return <div className="schema-property" key={property.key}>
                <div className="schema-property-heading"><h5>Свойство {index + 1}</h5>
                  <Remove label={`Удалить свойство ${property.code || index + 1}`} disabled={locked} onClick={() => {
                    const properties = type.properties.filter(candidate => candidate.key !== property.key)
                    changeType({ ...type, properties })
                    const next = properties[Math.min(index, properties.length - 1)]
                    focus(next ? `property:${next.key}` : `add-property:${type.key}`)
                  }} />
                </div>
                <div className="schema-property-fields">
                  <Field label="Код свойства" path={`${path}/code`} issues={issues}>
                    {attributes => <input {...attributes} className="schema-input" data-schema-focus={`property:${property.key}`} value={property.code}
                      disabled={locked} maxLength={catalog.limits.maxCodeLength} spellCheck={false} autoComplete="off"
                      onChange={event => updateProperty({ ...property, code: event.currentTarget.value })} />}
                  </Field>
                  <Field label="Тип свойства" path={`${path}/typeKey`} issues={issues}>
                    {attributes => <TypeSelect {...attributes} value={property.typeKey} types={value.types} disabled={locked}
                      onChange={typeKey => updateProperty({ ...property, typeKey })} />}
                  </Field>
                </div>
                <label className="schema-checkbox"><input type="checkbox" checked={property.isRequired} disabled={locked}
                  onChange={event => updateProperty({ ...property, isRequired: event.currentTarget.checked })} />Обязательное</label>
                <Rules value={property.constraints} kind={target?.kind} path={`${path}/constraints`} catalog={catalog} disabled={locked} issues={issues}
                  onChange={constraints => updateProperty({ ...property, constraints })} onFocus={focus} />
              </div>
            })}
          </section>}
          {isScalar(type.kind) && <section className="schema-section" aria-label="Перечисление">
            <div className="schema-section-heading">
              <label className="schema-checkbox"><input type="checkbox" checked={type.enumeration !== null} disabled={locked}
                onChange={event => changeType({ ...type, enumeration: event.currentTarget.checked ? [defaultScalar(type.kind as ScalarKind)] : null })} />Перечисление</label>
              {type.enumeration !== null && <button type="button" className="schema-button" disabled={locked || type.enumeration.length >= catalog.limits.maxEnumerationItems}
                data-schema-focus={`add-enum:${type.key}`} onClick={() => {
                  changeType({ ...type, enumeration: [...type.enumeration!, defaultScalar(type.kind as ScalarKind)] })
                  focus(`enum:${type.key}:${type.enumeration!.length}`)
                }}>Добавить значение</button>}
            </div>
            <Errors issues={issues.filter(issue => issue.path === `${typePath}/enumeration`)} />
            {type.enumeration?.map((literal, index) => <div className="schema-enum-item" key={index} data-schema-focus={`enum:${type.key}:${index}`}>
              <div className="schema-property-heading"><h5>Значение {index + 1}</h5>
                <Remove label={`Удалить значение ${index + 1}`} disabled={locked} onClick={() => {
                  const enumeration = type.enumeration!.filter((_, position) => position !== index)
                  changeType({ ...type, enumeration })
                  focus(enumeration.length ? `enum:${type.key}:${Math.min(index, enumeration.length - 1)}` : `add-enum:${type.key}`)
                }} />
              </div>
              <EnumLiteral value={literal} kind={type.kind as ScalarKind} disabled={locked} sessionKey={`${sessionKey}:${type.key}:${index}`}
                issues={issues.filter(issue => issue.path === `${typePath}/enumeration/${index}`)} onBusyChange={onFileBusy}
                onChange={next => changeType({ ...type, enumeration: type.enumeration!.map((old, position) => position === index ? next : old) })} />
            </div>)}
          </section>}
        </section>
      </> : <div className="schema-empty">Нет типов</div>}
    </div>
  )
}

function Rules({ value, kind, path, catalog, disabled, issues, onChange, onFocus }: {
  value: SchemaRuleDraft[]; kind?: ValueKind; path: string; catalog: SchemaCatalogDto; disabled: boolean;
  issues: readonly SchemaIssue[]; onChange: (next: SchemaRuleDraft[]) => void; onFocus: (key: string) => void;
}) {
  const available = catalog.constraints.filter(rule => kind && rule.applicableKinds.includes(kind))
  const unused = available.filter(rule => !value.some(item => item.code === rule.code))
  return <section className="schema-rules" aria-label="Ограничения">
    <div className="schema-section-heading"><h4>Ограничения <span>{value.length}</span></h4>
      <button type="button" className="schema-button" disabled={disabled || !unused.length} data-schema-focus={`add-rule:${path}`}
        onClick={() => {
          const definition = unused[0]
          const rule = newRule(definition.code, definition.argumentKind)
          if (rule.code === 'multiple_of') rule.value = '1'
          onChange([...value, rule])
          onFocus(`rule:${rule.key}`)
        }}>Добавить ограничение</button>
    </div>
    <Errors issues={issues.filter(issue => issue.path === path)} />
    {value.map((rule, index) => {
      const definition = catalog.constraints.find(candidate => candidate.code === rule.code)
      const selectedAvailable = available.some(candidate => candidate.code === rule.code)
      return <div className="schema-rule" key={rule.key}>
        <div className="schema-rule-controls">
          <label className="schema-field">Ограничение
            <select className="schema-input" value={rule.code} disabled={disabled} data-schema-focus={`rule:${rule.key}`}
              onChange={event => {
                const code = event.currentTarget.value
                const next = catalog.constraints.find(candidate => candidate.code === code)!
                onChange(value.map(candidate => candidate.key === rule.key ? { ...rule, code, value: code === 'multiple_of' ? '1' : defaultScalar(next.argumentKind) } : candidate))
              }}>
              {!selectedAvailable && <option value={rule.code}>{ruleLabels[rule.code] ?? rule.code}</option>}
              {available.filter(candidate => candidate.code === rule.code || !value.some(item => item.code === candidate.code))
                .map(candidate => <option key={candidate.code} value={candidate.code}>{ruleLabels[candidate.code] ?? candidate.code}</option>)}
            </select>
          </label>
          <label className="schema-field">Аргумент
            <input className="schema-input" type="text" value={String(rule.value)} disabled={disabled} spellCheck={false} autoComplete="off"
              inputMode={definition?.argumentKind === 'integer' ? 'numeric' : definition?.argumentKind === 'decimal' ? 'decimal' : 'text'}
              aria-invalid={issues.some(issue => issue.path === `${path}/${rule.key}`) || undefined}
              onChange={event => onChange(value.map(candidate => candidate.key === rule.key ? { ...rule, value: event.currentTarget.value } : candidate))} />
          </label>
          <Remove label={`Удалить ограничение ${ruleLabels[rule.code] ?? rule.code}`} disabled={disabled} onClick={() => {
            const next = value.filter(candidate => candidate.key !== rule.key)
            onChange(next)
            onFocus(next.length ? `rule:${next[Math.min(index, next.length - 1)].key}` : `add-rule:${path}`)
          }} />
        </div>
        <Errors issues={issues.filter(issue => issue.path === `${path}/${rule.key}`)} />
      </div>
    })}
  </section>
}

function EnumLiteral({ value, kind, disabled, sessionKey, issues, onBusyChange, onChange }: {
  value: ScalarValue; kind: ScalarKind; disabled: boolean; sessionKey: string; issues: readonly SchemaIssue[];
  onBusyChange: (key: string, busy: boolean) => void; onChange: (next: ScalarValue) => void;
}) {
  const busy = useCallback((next: boolean) => onBusyChange(sessionKey, next), [onBusyChange, sessionKey])
  return <ContentEditor schema={scalarSchema(kind)} value={{ typeId: 'scalar', kind, value }} disabled={disabled}
    sessionKey={sessionKey} onBusyChange={busy} issues={issues.map(issue => ({ path: '', message: issue.message }))}
    onChange={next => { if (next.kind !== 'array' && next.kind !== 'object') onChange(next.value) }} />
}

function TypeSelect({ value, types, onChange, ...attributes }: {
  value: string; types: SchemaTypeDraft[]; onChange: (key: string) => void; id?: string; disabled: boolean;
  'aria-invalid'?: boolean; 'aria-describedby'?: string;
}) {
  const found = types.some(type => type.key === value)
  return <select {...attributes} className="schema-input" value={found ? value : ''} onChange={event => onChange(event.currentTarget.value)}>
    <option value="">{value && !found ? 'Тип удалён' : 'Выберите тип'}</option>
    {types.map((type, index) => <option key={type.key} value={type.key}>{type.code || `Тип ${index + 1}`} · {kindLabels[type.kind]}</option>)}
  </select>
}

function Field({ label, path, issues, children }: {
  label: string; path: string; issues: readonly SchemaIssue[];
  children: (attributes: { id: string; 'aria-invalid'?: boolean; 'aria-describedby'?: string }) => React.ReactNode;
}) {
  const id = useId()
  const ownIssues = issues.filter(issue => issue.path === path)
  return <div className="schema-field"><label htmlFor={id}>{label}</label>
    {children({ id, 'aria-invalid': ownIssues.length > 0 || undefined, 'aria-describedby': ownIssues.length ? `${id}-errors` : undefined })}
    <Errors id={`${id}-errors`} issues={ownIssues} />
  </div>
}

function Remove({ label, disabled, onClick }: { label: string; disabled: boolean; onClick: () => void }) {
  return <button type="button" className="schema-remove" aria-label={label} title={label} disabled={disabled} onClick={onClick}>×</button>
}

function Errors({ issues, id }: { issues: readonly SchemaIssue[]; id?: string }) {
  return issues.length ? <ul className="schema-errors" role="alert" id={id}>{issues.map((issue, index) => <li key={index}>{issue.message}</li>)}</ul> : null
}
