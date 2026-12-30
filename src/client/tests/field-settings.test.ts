import assert from 'node:assert/strict'
import test from 'node:test'
import type { FieldDefinition, FieldKind } from '../src/modules/content/fields/contracts.ts'
import { acceptsSource, defaultSettings, settingsIssue, validateValue } from '../src/modules/content/fields/settings.ts'

function field(kind: FieldKind, settings: Partial<FieldDefinition> = {}): FieldDefinition {
  return { kind, name: 'Название', code: 'sample', ...defaultSettings(kind), ...settings }
}

test('defaults are independent and require an explicit source or options', () => {
  const values = field('options')
  values.pairs![0][0] = 'Подпись'
  assert.deepEqual(field('options').pairs, [['', '']])
  for (const kind of ['options', 'slug', 'computed', 'relationship', 'join'] as const) {
    assert.ok(settingsIssue(field(kind)), kind)
  }
  for (const kind of ['text', 'number', 'flag', 'date', 'email', 'rich', 'media', 'point', 'code', 'json'] as const) {
    assert.equal(settingsIssue(field(kind)), '', kind)
  }
})

test('required samples do not force a default, text lengths count Unicode code points', () => {
  const text = field('text', { required: true, min: '1', max: '1' })
  assert.equal(settingsIssue(text), '')
  assert.ok(validateValue(text, ''))
  assert.equal(validateValue(text, '𠮷'), '')
  assert.ok(validateValue(text, '𠮷а'))
  assert.ok(settingsIssue({ ...text, initial: 'два' }))
  assert.ok(settingsIssue({ ...text, min: '2' }))
  assert.ok(settingsIssue({ ...text, max: '-3' }))
  assert.ok(settingsIssue({ ...text, pattern: 'a'.repeat(4097) }))
  assert.ok(settingsIssue(field('email', { initial: 'user@domain' })))
  assert.equal(settingsIssue(field('email', { initial: 'user@example.org' })), '')
})

test('number bounds and steps retain precision beyond JavaScript safe integers', () => {
  const number = field('number', { min: '9007199254740993', max: '9223372036854775807' })
  assert.equal(settingsIssue(number), '')
  assert.ok(validateValue(number, '9007199254740992'))
  assert.equal(validateValue(number, '9007199254740993'), '')
  assert.ok(validateValue(number, '9223372036854775808'))
  assert.ok(settingsIssue({ ...number, step: '0.5' }))
  const decimal = field('number', { format: 'decimal', step: '0.001', min: '-0.01', max: '0.02' })
  assert.equal(settingsIssue(decimal), '')
  assert.ok(validateValue(decimal, '0.0200000000000000001'))
  assert.ok(settingsIssue({ ...decimal, step: '0' }))
})

test('date bounds use actual dates and allow equivalent time formats', () => {
  assert.ok(settingsIssue(field('date', { initial: '2025-02-29' })))
  assert.equal(settingsIssue(field('date', { initial: '2024-02-29' })), '')
  assert.ok(settingsIssue(field('date', { format: 'month', initial: '2027-13' })))
  assert.equal(settingsIssue(field('date', { format: 'time', min: '09:35:00', initial: '09:35' })), '')
  assert.ok(settingsIssue(field('date', { format: 'datetime-local', min: '2027-03-04T10:00', initial: '2027-03-04T09:00' })))
})

test('enum defaults reference distinct API values, not translated labels', () => {
  const options = field('options', { pairs: [['Да', 'yes'], ['Нет', 'no']], initial: 'yes' })
  assert.equal(settingsIssue(options), '')
  assert.ok(settingsIssue({ ...options, initial: 'Да' }))
  assert.ok(settingsIssue({ ...options, pairs: [['Да', 'yes'], ['Точно', 'yes']] }))
  assert.equal(settingsIssue(field('flag', { required: true, initial: 'false' })), '')
})

test('media, multiplicity, points and JSON settings reject incompatible values', () => {
  assert.equal(settingsIssue(field('media', { mediaTypes: [] })), '')
  assert.ok(settingsIssue(field('media', { maxSizeMb: '0' })))
  assert.ok(settingsIssue(field('media', { maxSizeMb: '21' })))
  assert.ok(settingsIssue(field('media', { maxSizeMb: '3.5' })))
  assert.equal(settingsIssue(field('media', { maxSizeMb: '20' })), '')
  assert.ok(settingsIssue(field('media', { many: true, manyMin: '2', manyMax: '1' })))
  assert.equal(settingsIssue(field('point', { initial: '-180, 90' })), '')
  assert.ok(settingsIssue(field('point', { initial: '180, 91' })))
  assert.ok(settingsIssue(field('point', { precision: '9' })))
  assert.ok(settingsIssue(field('json', { jsonSchema: 'null' })))
  assert.ok(settingsIssue(field('json', { initial: '{"name":' })))
  assert.equal(settingsIssue(field('json', { initial: '{"name":"example"}', jsonSchema: '{"type":"object"}' })), '')
})

test('computed, reverse and generated fields only offer compatible sources', () => {
  assert.ok(acceptsSource(field('join'), field('relationship')))
  assert.ok(!acceptsSource(field('join'), field('text')))
  assert.ok(acceptsSource(field('slug'), field('text')))
  assert.ok(!acceptsSource(field('slug'), field('number')))
  const count = field('computed', { operation: 'count' })
  assert.ok(acceptsSource(count, field('list')))
  assert.ok(acceptsSource(count, field('media', { many: true })))
  assert.ok(!acceptsSource(count, field('media')))
  assert.ok(acceptsSource(field('computed', { operation: 'sum' }), field('number')))
  assert.ok(!acceptsSource(field('computed', { operation: 'upper' }), field('number')))
})
