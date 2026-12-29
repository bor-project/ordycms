import assert from 'node:assert/strict'
import test from 'node:test'
import type { FieldDefinition } from '../src/modules/content/fields/contracts.ts'
import { conditionIssue, evaluateConditions } from '../src/modules/content/widgets/conditions.ts'
import type { WidgetCondition, WidgetMember } from '../src/modules/content/widgets/contracts.ts'

function member(code: string, field: Partial<FieldDefinition>): WidgetMember {
  return { publicId: 'id-' + code, version: '1', definition: { name: code, code, kind: 'text', ...field } }
}

const members = [
  member('notify', { kind: 'flag' }),
  member('private', { kind: 'flag' }),
  member('channels', { kind: 'options', many: true, pairs: [['Почта', 'mail'], ['Телефон', 'phone']] }),
  member('address', { kind: 'email' }),
  member('count', { kind: 'computed' }),
]
const show: WidgetCondition = { source: 'notify', value: 'true', field: 'address', effect: 'show' }
const requireMail: WidgetCondition = { source: 'channels', value: 'mail', field: 'address', effect: 'require' }

test('conditions use pinned option codes, not labels, and guard against missing and invalid references', () => {
  assert.equal(conditionIssue(members, [show, requireMail]), '')
  for (const patch of [{ source: 'missing' }, { field: 'missing' }, { source: 'address', field: 'private' },
    { field: 'notify' }, { value: 'yes' }, { source: 'channels', value: 'Почта' }]) {
    assert.ok(conditionIssue(members, [{ ...show, ...patch }]))
  }
  assert.ok(conditionIssue(members, [{ ...requireMail, field: 'count' }]))
  assert.ok(conditionIssue(members, Array(129).fill(show)))
})

test('rules can show and require together, but cannot repeat or contradict one another', () => {
  assert.equal(conditionIssue(members, [show, { ...show, effect: 'require' }]), '')
  assert.ok(conditionIssue(members, [show, show]))
  assert.ok(conditionIssue(members, [show, { ...show, effect: 'hide' }]))
  assert.ok(conditionIssue(members, [{ ...requireMail, effect: 'hide' }, requireMail]))
})

test('both visibility and requirement edges participate in indirect cycle detection', () => {
  const conditions: WidgetCondition[] = [
    { ...show, field: 'private' },
    { ...show, source: 'private', field: 'channels', effect: 'hide' },
    { ...requireMail, field: 'notify' },
  ]
  assert.ok(conditionIssue(members, conditions))
  assert.equal(evaluateConditions(conditions, new Map()).size, 0)
})

test('matching show alternatives combine, matching hide wins, and required follows visible multiple choices', () => {
  const conditions: WidgetCondition[] = [show, { ...requireMail, value: 'phone', effect: 'show' },
    { ...show, source: 'private', effect: 'hide' }, requireMail]
  const state = (values: [string, string[]][]) => evaluateConditions(conditions, new Map(values)).get('address')
  assert.deepEqual(state([]), { visible: false, required: false })
  assert.deepEqual(state([['notify', ['true']]]), { visible: true, required: false })
  assert.deepEqual(state([['channels', ['phone', 'mail']]]), { visible: true, required: true })
  assert.deepEqual(state([['notify', ['true']], ['channels', ['mail']], ['private', ['true']]]),
    { visible: false, required: false })
})

test('missing differs from false and a hidden source cannot drive later conditions in any order', () => {
  const showFalse = { ...show, value: 'false' }
  const hideNotify = { ...show, source: 'private', field: 'notify', effect: 'hide' as const }
  for (const rules of [[showFalse, hideNotify], [hideNotify, showFalse]]) {
    assert.equal(evaluateConditions(rules, new Map()).get('address')?.visible, false)
    const values = new Map([['notify', ['false']]])
    assert.equal(evaluateConditions(rules, values).get('address')?.visible, true)
    values.set('private', ['true'])
    const states = evaluateConditions(rules, values)
    assert.equal(states.get('notify')?.visible, false)
    assert.equal(states.get('address')?.visible, false)
  }
})
