import type { FieldDefinition } from '../fields/contracts.ts'
import { slug } from '../fields/contracts.ts'
import type { FieldCondition, FieldControl, FieldTab, FieldType } from './contracts.ts'
import { fieldEditors } from './contracts.ts'

const tabs: { key: FieldTab; label: string }[] = [
  { key: 'basic', label: 'Основные' },
  { key: 'additional', label: 'Дополнительные' },
]

export function fieldTypeIssue(type?: FieldType): string {
  if (!type) return 'Тип поля недоступен. Обновите страницу.'
  if (!type.controls?.length) return 'Настройки поля не загрузились. Обновите страницу и проверьте версию сервера.'
  const positions = new Set<string>()
  const keys = new Set<string>()
  for (const control of type.controls) {
    if (!fieldEditors.includes(control.editor)) {
      return 'Редактор настройки «' + control.label + '» недоступен. Обновите приложение или обратитесь к администратору.'
    }
    const position = control.tab + '/' + control.order
    if (!tabs.some(tab => tab.key === control.tab) || !Number.isInteger(control.order)
      || positions.has(position) || keys.has(control.key) || !control.label
      || ((control.editor === 'select' || control.editor === 'multiselect') && !control.choices?.length)) {
      return 'Не удалось построить форму. Попросите администратора проверить настройки типа поля.'
    }
    positions.add(position)
    keys.add(control.key)
  }
  if (!keys.has('name') || !keys.has('code') || !type.settings.every(key => keys.has(key))) {
    return 'Настройки типа поля неполные. Попросите администратора проверить описание поля.'
  }
  return ''
}

function matches(field: FieldDefinition, condition?: FieldCondition) {
  return !condition || condition.values.includes(String(field[condition.key] ?? false))
}

export function fieldLayout(type: FieldType, field: FieldDefinition) {
  return tabs.flatMap(tab => {
    const controls = type.controls.filter(control => control.tab === tab.key && matches(field, control.when))
      .sort((a, b) => a.order - b.order)
    const rows: FieldControl[][] = []
    for (const control of controls) {
      const current = control.choices
        ? { ...control, choices: control.choices.filter(choice => matches(field, choice.when)) }
        : control
      const previous = rows.at(-1)
      if (current.group && previous?.length === 1 && previous[0].group === current.group) previous.push(current)
      else rows.push([current])
    }
    return rows.length ? [{ ...tab, rows }] : []
  })
}

export function editSetting(field: FieldDefinition, patch: Partial<FieldDefinition>): FieldDefinition {
  const next = { ...field, ...patch }
  if (patch.name != null && (!field.code || slug(field.name) === field.code)) next.code = slug(patch.name)
  if (patch.many != null) {
    next.manyMin = ''
    next.manyMax = ''
    next.sortable = false
    if (field.appearance != null) next.appearance = 'select'
  }
  if (patch.format != null && field.kind === 'date' && patch.format !== field.format) {
    next.min = ''
    next.max = ''
    next.initial = ''
  }
  return next
}
