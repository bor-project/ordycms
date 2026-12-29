import type { SchemaDraft, SchemaIssue } from './contracts.ts'
import type { Designer, FormType } from '../designer-contracts.ts'
import { getFields } from './designer.ts'

export function validCode(code: string, limit: number) {
  return /^[a-z][a-z0-9_]*$/.test(code) && code.length <= limit
}

export function validLabel(label: string) {
  return label === label.trim() && label.length > 0 && label.length <= 160
}

export function validateDesigner(draft: SchemaDraft, limit: number): SchemaIssue[] {
  const designer = draft.designer
  if (!designer) return []
  const issues: SchemaIssue[] = []
  function add(path: string, message: string) {
    issues.push({ path, message })
  }
  function valid(value: number, min: number, max: number) {
    return Number.isInteger(value) && value >= min && value <= max
  }
  function checkGroup(name: string, items: { code: string; label: string }[], label: string) {
    const seen = new Set<string>()
    for (const item of items) {
      const path = '/designer/' + name + '/' + item.code
      if (!validCode(item.code, limit)) add(path, label + ' · укажите код строчными латинскими буквами, цифрами и знаком _. Начните с буквы.')
      else if (seen.has(item.code)) add(path, label + ' · код ' + item.code + ' уже занят.')
      if (!validLabel(item.label)) add(path, label + ' · укажите название до 160 символов без пробелов по краям.')
      seen.add(item.code)
    }
  }
  const role = (code: string) => designer.types.find(item => item.code === code)?.role
  checkGroup('types', designer.types, 'Тип')
  checkGroup('areas', designer.areas, 'Тип области')
  checkGroup('blocks', designer.blocks, 'Вид блока')
  checkGroup('editors', designer.editors, 'Редактор')
  for (const form of designer.types) {
    const path = '/designer/types/' + form.code
    const type = draft.types.find(item => item.code === form.code)
    if (!type || type.kind !== 'object') {
      add(path, 'Выберите объект для формы «' + form.label + '».')
      continue
    }
    const conflict = compositionConflict(designer, form)
    if (conflict) add(path, form.label + ' · ' + conflict)
    if (form.children.some(code => form.role !== 'document' || role(code) !== 'document'))
      add(path, 'Проверьте дочерние документы в типе «' + form.label + '».')
    if (form.tabs.some(tab => !validLabel(tab.label) || tab.groups.some(group => !validLabel(group.label))))
      add(path, 'Укажите названия вкладок и групп в типе «' + form.label + '».')
    const fields = getFields(form)
    for (const field of fields) {
      if (!validLabel(field.label) || !validCode(field.code, limit)) add(path, 'Проверьте код и название поля «' + field.label + '».')
      if (field.areaType) {
        if (form.role !== 'document' || !designer.areas.some(area => area.code === field.areaType))
          add(path, 'Для поля «' + field.label + '» выберите область документа.')
      } else {
        const property = type.properties.find(item => item.code === field.code)
        const target = draft.types.find(item => item.key === property?.typeKey)
        if (!target || role(target.code) === 'composition') add(path, 'Выберите тип значения для поля «' + field.label + '».')
        if (field.editor && !designer.editors.some(item => item.code === field.editor && item.kind === target?.kind))
          add(path, 'Выберите подходящий редактор для поля «' + field.label + '».')
      }
    }
    if (type.properties.some(item => !fields.some(field => field.code === item.code && !field.areaType)))
      add(path, 'Разместите все поля в форме «' + form.label + '».')
  }
  for (const block of designer.blocks) {
    const path = '/designer/blocks/' + block.code
    const issue = (message: string) => add(path, block.label + ' · ' + message)
    if (!validLabel(block.group) || !validLabel(block.icon)) issue('Укажите группу и значок блока.')
    if (role(block.contentType) !== 'element' || (block.settingsType && role(block.settingsType) !== 'element'))
      issue('Выберите вложенные элементы для содержимого и настроек.')
    if (!block.widths.length || block.widths.some(width => !valid(width, 1, 48)) || new Set(block.widths).size !== block.widths.length)
      issue('Задайте разные варианты ширины от 1 до 48 колонок.')
    if (!valid(block.minRows, 1, 100) || !valid(block.maxRows, block.minRows, 100)) issue('Проверьте диапазон высоты от 1 до 100 рядов.')
    if (!valid(block.columns ?? 12, 1, 48)) issue('Укажите число колонок от 1 до 48.')
    checkGroup('blocks/' + block.code + '/slots', block.areas, 'Область')
    for (const slot of block.areas) {
      if (!designer.areas.some(area => area.code === slot.areaType)) issue('Выберите тип области «' + slot.label + '».')
      if (!valid(slot.width, 1, block.columns ?? 12) || !valid(slot.rows, 1, 100)) issue('Проверьте размер области «' + slot.label + '».')
    }
  }
  for (const area of designer.areas) {
    const path = '/designer/areas/' + area.code
    const issue = (message: string) => add(path, area.label + ' · ' + message)
    if (!valid(area.columns, 1, 48)) issue('Проверьте число колонок.')
    if (!valid(area.min, 0, 1000) || !valid(area.max, area.min, 1000)) issue('Проверьте пределы количества блоков от 0 до 1000.')
    if (!area.rules.length) issue('Разрешите хотя бы один вид блока или группу.')
    const seen = new Set<string>()
    for (const rule of area.rules) {
      const key = rule.block ? 'block:' + rule.block : 'group:' + rule.group
      if (seen.has(key)) issue('Уберите повторяющееся правило.')
      seen.add(key)
      if (!valid(rule.min, 0, 1000) || !valid(rule.max, rule.min, 1000) || rule.min > area.max) issue('Проверьте пределы количества по видам блоков.')
      const matches = designer.blocks.some(block => (rule.block === block.code || rule.group === block.group)
        && (area.mode === 'list' || block.widths.some(width => width <= area.columns)))
      if (!matches) issue('Выберите вид блока или группу с подходящей шириной.')
    }
  }
  return issues
}

export function compositionConflict(designer: Designer, root: FormType): string | undefined {
  const branch = new Set<string>()
  const visited = new Set<string>()
  const fields = new Set<string>()
  function visit(form: FormType): string | undefined {
    if (branch.has(form.code)) return 'Композиция ссылается на себя. Уберите циклическую связь.'
    if (visited.has(form.code)) return 'Композиция «' + form.label + '» подключена дважды.'
    branch.add(form.code)
    visited.add(form.code)
    for (const field of getFields(form)) {
      if (fields.has(field.code)) return 'Код поля «' + field.code + '» уже используется. Выберите другой код.'
      fields.add(field.code)
    }
    for (const code of form.compositions) {
      const next = designer.types.find(item => item.code === code)
      if (next?.role !== 'composition') return 'Проверьте список композиций.'
      const conflict = visit(next)
      if (conflict) return conflict
    }
    branch.delete(form.code)
  }
  return visit(root)
}
