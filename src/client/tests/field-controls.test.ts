import assert from 'node:assert/strict'
import test from 'node:test'
import type { FieldDefinition } from '../src/modules/content/fields/contracts.ts'
import type { FieldControl, FieldType } from '../src/modules/content/builder/contracts.ts'
import { editSetting, fieldLayout, fieldTypeIssue } from '../src/modules/content/builder/field-controls.ts'
import { blueprintIssue, newBlueprint, newField, toBlueprint } from '../src/modules/content/builder/model.ts'
import { fieldType } from './field-type.fixture.ts'

const caption: FieldType = {
  kind: 'caption', name: 'Подпись', settings: ['placeholder', 'required'],
  controls: [
    { key: 'code', label: 'Код поля', tab: 'basic', order: 30, editor: 'text' },
    { key: 'placeholder', label: 'Подсказка', tab: 'additional', order: 5, editor: 'textarea' },
    { key: 'name', label: 'Название поля', tab: 'basic', order: 20, editor: 'text' },
    { key: 'required', label: 'Обязательное поле', tab: 'basic', order: 10, editor: 'checkbox' },
  ],
}

test('the extension chooses the tab, order and editor for each control independently', () => {
  const field = newField(caption)
  assert.equal(fieldTypeIssue(caption), '')
  const tabs = fieldLayout(caption, field)
  assert.deepEqual(tabs.map(tab => tab.label), ['Основные', 'Дополнительные'])
  assert.deepEqual(tabs[0].rows.flat().map(control => control.key), ['required', 'name', 'code'])
  assert.equal(tabs[1].rows[0][0].editor, 'textarea')
  const controls = caption.controls.slice()
  controls[1] = { ...controls[1], tab: 'basic', order: 25, editor: 'email' }
  const changed = fieldLayout({ ...caption, controls }, field)
  assert.equal(changed.length, 1)
  assert.deepEqual(changed[0].rows.flat().map(control => control.editor), ['checkbox', 'text', 'email', 'text'])
  assert.equal(caption.controls[0].key, 'code')
})

test('the layout and editor metadata do not enter a saved version', () => {
  const field = editSetting(newField(caption), { name: 'Caption', placeholder: 'a\nb', required: true })
  const draft = { ...newBlueprint('widget'), code: 'caption_test', name: 'Заголовок', fields: [field] }
  assert.equal(blueprintIssue(draft, [], '', [caption]), '')
  assert.deepEqual(toBlueprint(draft, [caption]).fields, [
    { kind: 'caption', name: 'Caption', code: 'caption', placeholder: 'a\nb', required: true },
  ])
})

test('a condition can hide settings and filter select choices across tabs without losing the draft', () => {
  const many = { key: 'many' as const, values: ['true'] }
  const type = fieldType('options', [
    { key: 'many', label: 'Несколько', tab: 'basic', order: 30, editor: 'checkbox' },
    { key: 'appearance', label: 'Вид', tab: 'basic', order: 40, editor: 'select', choices: [
      { value: 'select', label: 'Список' },
      { value: 'checks', label: 'Флажки', when: many },
      { value: 'radio', label: 'Радиокнопки', when: { key: 'many', values: ['false'] } },
    ] },
    ...(['manyMin', 'manyMax'] as const).map((key, order): FieldControl => ({
      key, label: key, order, group: 'limits', editor: 'number', tab: 'additional', when: many,
    })),
  ])
  const options = (field: FieldDefinition) => fieldLayout(type, field)[0].rows.at(-1)?.[0].choices?.map(choice => choice.value)
  const field = newField(type)
  assert.deepEqual(options(field), ['select', 'radio'])
  assert.equal(fieldLayout(type, field).length, 1)
  const multiple = editSetting(field, { many: true })
  assert.deepEqual(options(multiple), ['select', 'checks'])
  assert.deepEqual(fieldLayout(type, multiple)[1].rows.map(row => row.map(c => c.key)), [['manyMin', 'manyMax']])
  const single = editSetting({ ...multiple, appearance: 'checks', manyMin: '2', sortable: true }, { many: false })
  assert.equal(single.manyMin, '')
  assert.equal(single.appearance, 'select')
  assert.equal(single.sortable, false)
  assert.equal(field.many, undefined)
})

test('date format changes drop only incompatible bounds and reveal time controls', () => {
  const type = fieldType('date', [
    { key: 'format', label: 'Формат', editor: 'text', tab: 'basic', order: 30 },
    { key: 'timezone', label: 'Пояс', editor: 'text', tab: 'basic', order: 40,
      when: { key: 'format', values: ['time', 'datetime-local'] } },
  ])
  const date = { ...newField(type), min: '2024-06-01', initial: '2024-06-02' }
  const time = editSetting(date, { format: 'time' })
  assert.equal(time.min, '')
  assert.equal(time.initial, '')
  assert.equal(fieldLayout(type, date)[0].rows.length, 3)
  assert.equal(fieldLayout(type, time)[0].rows.length, 4)
})

test('an unavailable editor, duplicate position or incomplete descriptor blocks saving', () => {
  const type = (changes: Partial<FieldControl>) => ({
    ...caption, controls: [{ ...caption.controls[0], ...changes }, ...caption.controls.slice(1)],
  })
  const unknown = type({ editor: 'custom' as FieldControl['editor'] })
  const field = editSetting(newField(caption), { name: 'Title' })
  const draft = { ...newBlueprint('widget'), code: 'banner', name: 'Баннер', fields: [field] }
  assert.match(blueprintIssue(draft, [], '', [unknown]), /Редактор/)
  assert.ok(fieldTypeIssue(type({ order: 20 })))
  assert.ok(fieldTypeIssue(type({ editor: 'select' })))
  assert.ok(fieldTypeIssue({ ...caption, controls: [] }))
})
