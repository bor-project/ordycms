import { CloseIcon } from '../../../ui/icons.tsx'
import type { WidgetCondition, WidgetMember } from './contracts.ts'
import { conditionChoices, conditionIssue, conditionLimit } from './conditions.ts'
import './preview.css'

interface Props {
  members: WidgetMember[]
  conditions: WidgetCondition[]
  change: (next: WidgetCondition[]) => void
}

export function WidgetConditions({ members, conditions, change }: Props) {
  const fields = members.map(m => m.definition)
  const sources = fields.filter(f => conditionChoices(f).length)
  const missing = fields.length < 2 ? 'Для условия нужны два поля.' : !sources.length
    ? 'Добавьте логическое поле или перечисление в состав виджета.' : ''
  const issue = conditionIssue(members, conditions)

  function add() {
    const source = sources[0].code
    const value = conditionChoices(sources[0])[0][1]
    for (const effect of ['show', 'require'] as const) {
      for (const { code: field } of fields) {
        if (field === source) continue
        const next = [...conditions, { source, value, field, effect }]
        if (!conditionIssue(members, next)) return change(next)
      }
    }
    change([...conditions, { source, value, field: '', effect: 'show' }])
  }

  return <div className="field-stack widget-conditions">
    {conditions.map((rule, index) => {
      const current = sources.find(f => f.code === rule.source)
      const choices = conditionChoices(current)
      const targets = fields.filter(f => f.code !== rule.source)
      const target = targets.find(f => f.code === rule.field)
      const virtual = target?.kind === 'join' || target?.kind === 'computed'
      function update(patch: Partial<WidgetCondition>) {
        change(conditions.toSpliced(index, 1, { ...rule, ...patch }))
      }
      return <fieldset key={index} className="widget-condition" aria-label={'Условие ' + (index + 1)}>
        <label>Если поле
          <select value={current?.code ?? ''} onChange={event => {
            const source = event.target.value
            const selected = sources.find(f => f.code === source)
            const field = source === rule.field ? fields.find(f => f.code !== source)?.code ?? '' : rule.field
            update({ source, field, value: conditionChoices(selected)[0][1] })
          }}>
            {!current && <option value="" disabled>Выберите поле</option>}
            {sources.map(f => <option key={f.code} value={f.code}>{f.name}</option>)}
          </select>
        </label>
        <label>{current?.many ? 'Содержит' : 'Равно'}
          <select value={choices.some(([, id]) => id === rule.value) ? rule.value : ''}
            disabled={!current} onChange={event => update({ value: event.target.value })}>
            <option value="" disabled>Выберите значение</option>
            {choices.map(([name, id]) => <option key={id} value={id}>{name}</option>)}
          </select>
        </label>
        <label>Действие
          <select value={rule.effect} onChange={event => update({ effect: event.target.value as WidgetCondition['effect'] })}>
            <option value="show">Показать</option>
            <option value="hide">Скрыть</option>
            <option value="require" disabled={virtual}>Сделать обязательным</option>
          </select>
        </label>
        <label>Поле
          <select value={target?.code ?? ''} onChange={event => update({ field: event.target.value })}>
            {!target && <option value="" disabled>Выберите поле</option>}
            {targets.map(f => <option key={f.code} value={f.code}>{f.name}</option>)}
          </select>
        </label>
        <button type="button" className="field-icon" aria-label={'Удалить условие ' + (index + 1)}
          onClick={() => change(conditions.toSpliced(index, 1))}><CloseIcon /></button>
      </fieldset>
    })}
    {issue && <p role="alert">{issue}</p>}
    {missing ? !issue && <p>{missing}</p> : <button type="button" className="field-button" disabled={conditions.length >= conditionLimit}
      onClick={add}>+ Добавить условие</button>}
  </div>
}
