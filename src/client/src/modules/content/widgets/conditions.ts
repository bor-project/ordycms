import type { FieldDefinition } from '../fields/contracts.ts'
import type { WidgetCondition, WidgetMember } from './contracts.ts'

export const conditionLimit = 128

export function conditionChoices(field?: FieldDefinition): [string, string][] {
  if (field?.kind === 'flag') return [['Да', 'true'], ['Нет', 'false']]
  if (field?.kind === 'options') return field.pairs ?? []
  return []
}

function dependencies(conditions: WidgetCondition[]) {
  const sources = new Map<string, WidgetCondition[]>()
  for (const rule of conditions) {
    const incoming = sources.get(rule.field) ?? []
    incoming.push(rule)
    sources.set(rule.field, incoming)
  }

  const ordered = new Map<string, WidgetCondition[]>()
  const stack = new Set<string>()
  function visit(code: string): boolean {
    if (ordered.has(code)) return true
    if (stack.has(code)) return false
    stack.add(code)
    const rules = sources.get(code) ?? []
    for (const rule of rules) if (!visit(rule.source)) return false
    stack.delete(code)
    ordered.set(code, rules)
    return true
  }
  for (const code of sources.keys()) if (!visit(code)) return null
  return ordered
}

export function conditionIssue(members: WidgetMember[], conditions: WidgetCondition[]): string {
  if (!conditions.length) return ''
  if (conditions.length > conditionLimit) return 'Оставьте не более ' + conditionLimit + ' условий.'
  const fields = new Map(members.map(item => [item.definition.code, item.definition]))
  const seen = new Map<string, Set<string>>()
  for (const [index, rule] of conditions.entries()) {
    const prefix = 'Условие ' + (index + 1) + '. '
    const source = fields.get(rule.source)
    const target = fields.get(rule.field)
    if (!source || !conditionChoices(source).length) return prefix + 'Выберите логическое поле или перечисление.'
    if (!target || rule.source === rule.field) return prefix + 'Выберите другое зависимое поле.'
    if (!conditionChoices(source).some(([, key]) => key === rule.value)) return prefix + 'Выберите доступное значение.'
    if (!['show', 'hide', 'require'].includes(rule.effect)) return prefix + 'Выберите действие.'
    if (rule.effect === 'require' && (target.kind === 'join' || target.kind === 'computed')) {
      return prefix + 'Выберите поле, которое заполняется вручную.'
    }
    const key = JSON.stringify([rule.source, rule.value, rule.field])
    const effects = seen.get(key) ?? new Set<string>()
    if (effects.has(rule.effect)) return prefix + 'Удалите повторяющееся правило.'
    if (effects.has('hide') || (effects.size && rule.effect === 'hide')) {
      return prefix + 'Действия противоречат друг другу. Измените одно из условий для поля «' + target.name + '».'
    }
    effects.add(rule.effect)
    seen.set(key, effects)
  }
  return dependencies(conditions) ? '' : 'Поля зависят друг от друга по кругу. Измените одно из условий.'
}

export function evaluateConditions(conditions: WidgetCondition[], values: Map<string, string[]>) {
  const states = new Map<string, { visible: boolean; required: boolean }>()
  for (const [code, rules] of dependencies(conditions) ?? []) {
    const matches = (rule: WidgetCondition) => states.get(rule.source)?.visible && values.get(rule.source)?.includes(rule.value)
    const show = rules.filter(rule => rule.effect === 'show')
    const visible = (!show.length || show.some(matches)) && !rules.some(rule => rule.effect === 'hide' && matches(rule))
    const required = visible && rules.some(rule => rule.effect === 'require' && matches(rule))
    states.set(code, { visible, required })
  }
  return states
}
