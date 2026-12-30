import { focus } from './interactions.ts'
import { useCallback } from 'react'
import type { ScalarKind, ScalarValue, ValueKind } from '../contracts.ts'
import { ContentEditor } from '../components/ContentEditor.tsx'
import type { SchemaCatalogDto, SchemaIssue, SchemaRuleDraft, SchemaTypeDraft } from './contracts.ts'
import { defaultScalar, newRule, scalarSchema } from './model.ts'

const ruleLabels: Record<string, string> = {
  min_length: 'Минимум символов', max_length: 'Максимум символов', pattern: 'Регулярное выражение',
  minimum: 'Минимальное значение', maximum: 'Максимальное значение', multiple_of: 'Кратность',
  min_items: 'Минимум элементов', max_items: 'Максимум элементов',
}

export function Enumeration({ type, catalog, issues, changeType, disabled: locked, onBusyChange }: {
  type: SchemaTypeDraft
  catalog: SchemaCatalogDto
  issues: readonly SchemaIssue[]
  changeType: (next: SchemaTypeDraft) => void
  disabled: boolean
  onBusyChange: (busy: boolean) => void
}) {
  const typePath = '/types/' + type.key
  const onFileBusy = useCallback((_key: string, busy: boolean) => onBusyChange(busy), [onBusyChange])
  const sessionKey = type.key
  return <section className="schema-section" aria-label="Перечисление">
  <div className="schema-section-heading">
    <label className="schema-checkbox"><input type="checkbox" checked={type.enumeration !== null} disabled={locked}
      onChange={event => changeType({ ...type, enumeration: event.currentTarget.checked ? [defaultScalar(type.kind as ScalarKind)] : null })} />Перечисление</label>
    {type.enumeration !== null && <button type="button" className="schema-button" aria-label="Добавить значение" disabled={locked || type.enumeration.length >= catalog.limits.maxEnumerationItems}
      data-schema-focus={`add-enum:${type.key}`} onClick={() => {
        changeType({ ...type, enumeration: [...type.enumeration!, defaultScalar(type.kind as ScalarKind)] })
        focus(`enum:${type.key}:${type.enumeration!.length}`)
      }}>Добавить</button>}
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
</section>
}

export function Rules({ value, kind, path, catalog, disabled, issues, onChange, onFocus }: {
  value: SchemaRuleDraft[]; kind?: ValueKind; path: string; catalog: SchemaCatalogDto; disabled: boolean;
  issues: readonly SchemaIssue[]; onChange: (next: SchemaRuleDraft[]) => void; onFocus: (key: string) => void;
}) {
  const available = catalog.constraints.filter(rule => kind && rule.applicableKinds.includes(kind))
  const unused = available.filter(rule => !value.some(item => item.code === rule.code))
  return <section className="schema-rules" aria-label="Ограничения">
    <div className="schema-section-heading"><h4>Ограничения</h4>
      <button type="button" className="schema-button" aria-label="Добавить ограничение" disabled={disabled || !unused.length} data-schema-focus={`add-rule:${path}`}
        onClick={() => {
          const definition = unused[0]
          const rule = newRule(definition.code, definition.argumentKind)
          if (rule.code === 'multiple_of') rule.value = '1'
          onChange([...value, rule])
          onFocus(`rule:${rule.key}`)
        }}>Добавить</button>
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

function Remove({ label, disabled, onClick }: { label: string; disabled: boolean; onClick: () => void }) {
  return <button type="button" className="schema-remove" aria-label={label} title={label} disabled={disabled} onClick={onClick}>×</button>
}

function Errors({ issues, id }: { issues: readonly SchemaIssue[]; id?: string }) {
  return issues.length ? <ul className="schema-errors" role="alert" id={id}>{issues.map((issue, index) => <li key={index}>{issue.message}</li>)}</ul> : null
}
