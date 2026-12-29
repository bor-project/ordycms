import type { ModelSchemaDto, ScalarDraft, ScalarKind, ScalarValue, ValueKind } from '../contracts.ts'
import { getFields } from './designer.ts'
import { validateDesigner } from './validate-designer.ts'
import { draftEquals, validateDraft } from '../draft.ts'
import { compareExactNumbers, isInt64, isSupportedDecimal, parseExactNumber } from '../numeric.ts'
import type { SchemaCatalogDto, SchemaDraft, SchemaIssue, SchemaPropertyDraft, SchemaRuleDraft, SchemaTypeDraft, SchemaTypeInput } from './contracts.ts'

function newKey(): string {
  return crypto.randomUUID?.() ?? `new:${Array.from(crypto.getRandomValues(new Uint32Array(4)), value => value.toString(16).padStart(8, '0')).join('')}`
}

export function newSchemaDraft(): SchemaDraft {
  return { code: '', types: [] }
}

export function newType(kind: ValueKind = 'text'): SchemaTypeDraft {
  return { key: newKey(), code: '', kind, itemTypeKey: null, properties: [], constraints: [], enumeration: null }
}

export function newProperty(typeKey = ''): SchemaPropertyDraft {
  return { key: newKey(), code: '', typeKey, isRequired: false, constraints: [] }
}

export function newRule(code: string, kind: ScalarKind): SchemaRuleDraft {
  return { key: newKey(), code, value: defaultScalar(kind) }
}

export function defaultScalar(kind: ScalarKind): ScalarValue {
  return kind === 'boolean' ? false : kind === 'integer' || kind === 'decimal' ? '0' : ''
}

export function fromSchema(schema: ModelSchemaDto, code: string): SchemaDraft {
  const designer = schema.designer
  function ownProperties(type: ModelSchemaDto['types'][number]) {
    const form = designer?.types.find(item => item.code === type.code)
    if (!form) return type.properties
    const own = new Set(getFields(form).filter(field => !field.areaType).map(field => field.code))
    return type.properties.filter(property => own.has(property.code))
  }
  return {
    code, designer,
    types: schema.types.filter(type => !designer?.areas.length || type.code !== 'ordy_shared_area').map(type => ({
      key: type.id, code: type.code, kind: type.kind, itemTypeKey: type.itemTypeId,
      properties: ownProperties(type).map(property => ({
        key: property.id, code: property.code, typeKey: property.typeDefinitionId, isRequired: property.isRequired,
        constraints: property.constraints.map((rule, index) => ({ key: `${property.id}:${index}`, code: rule.code, value: rule.argument.value })),
      })),
      constraints: type.constraints.map((rule, index) => ({ key: `${type.id}:${index}`, code: rule.code, value: rule.argument.value })),
      enumeration: type.enumeration?.map(literal => literal.value) ?? null,
    })),
  }
}

export function toSchemaTypes(draft: SchemaDraft): SchemaTypeInput[] {
  const types = new Map(draft.types.map(type => [type.key, type]))
  const rules = (items: readonly SchemaRuleDraft[]) => items.map(({ code, value }) => ({ code, value }))
  return draft.types.map(type => ({
    code: type.code, kind: type.kind,
    itemTypeCode: type.kind === 'array' ? types.get(type.itemTypeKey ?? '')?.code ?? '' : null,
    properties: type.kind === 'object' ? type.properties.map(property => ({
      code: property.code, valueTypeCode: types.get(property.typeKey)?.code ?? '',
      isRequired: property.isRequired, constraints: rules(property.constraints),
    })) : [],
    constraints: rules(type.constraints),
    enumeration: isScalar(type.kind) ? type.enumeration : null,
  }))
}

export function isScalar(kind: ValueKind): kind is ScalarKind {
  return kind !== 'object' && kind !== 'array'
}

export function scalarSchema(kind: ScalarKind, rules: readonly SchemaRuleDraft[] = [], catalog?: SchemaCatalogDto): ModelSchemaDto {
  return { id: 'scalar', modelPublicId: '', version: '0', types: [{
    id: 'scalar', code: 'Значение', kind, properties: [], itemTypeId: null, enumeration: null,
    constraints: rules.flatMap(rule => {
      const definition = catalog?.constraints.find(item => item.code === rule.code)
      return definition ? [{ code: rule.code, argument: { kind: definition.argumentKind, value: rule.value } }] : []
    }),
  }] }
}

function scalarEqual(kind: ScalarKind, a: ScalarValue, b: ScalarValue) {
  return draftEquals({ typeId: 'scalar', kind, value: a }, { typeId: 'scalar', kind, value: b })
}

export function schemaDraftEquals(a: SchemaDraft, b: SchemaDraft): boolean {
  if (a.code !== b.code || a.types.length !== b.types.length) return false
  if (JSON.stringify(a.designer ?? null) !== JSON.stringify(b.designer ?? null)) return false
  const left = toSchemaTypes(a)
  const right = new Map(toSchemaTypes(b).map(type => [type.code, type]))
  function sameRules(x: SchemaTypeInput['constraints'], y: SchemaTypeInput['constraints']) {
    return x?.length === y?.length && x?.every(rule => y?.some(other => other.code === rule.code
      && (rule.code === 'pattern' ? rule.value === other.value
        : typeof rule.value === 'string' && typeof other.value === 'string' ? compareExactNumbers(rule.value, other.value) === 0 : rule.value === other.value))) === true
  }
  return left.every(type => {
    const other = right.get(type.code)
    return other !== undefined && type.kind === other.kind && type.itemTypeCode === other.itemTypeCode
      && sameRules(type.constraints, other.constraints)
      && type.properties?.length === other.properties?.length
      && type.properties?.every(property => other.properties?.some(candidate => property.code === candidate.code
        && property.valueTypeCode === candidate.valueTypeCode && property.isRequired === candidate.isRequired
        && sameRules(property.constraints, candidate.constraints)))
      && (type.enumeration === null ? other.enumeration === null
        : isScalar(type.kind) && type.enumeration?.length === other.enumeration?.length
          && type.enumeration?.every((value, index) => scalarEqual(type.kind as ScalarKind, value, other.enumeration![index])))
  })
}

export function validateSchemaDraft(draft: SchemaDraft, catalog: SchemaCatalogDto, creating = false): SchemaIssue[] {
  const issues: SchemaIssue[] = []
  const add = (path: string, message: string) => issues.push({ path, message })
  const types = new Map(draft.types.map(type => [type.key, type]))
  const code = (value: string, path: string) => {
    if (!/^[a-z][a-z0-9_]*$/.test(value) || value.length > catalog.limits.maxCodeLength) {
      add(path, `Код: латинская буква, затем строчные буквы, цифры и _; до ${catalog.limits.maxCodeLength} символов.`)
    }
  }
  if (creating) code(draft.code, '/code')
  if (draft.types.length === 0) add('/types', 'Добавьте хотя бы один тип.')
  if (draft.types.length > catalog.limits.maxTypes) add('/types', `Максимум типов: ${catalog.limits.maxTypes}.`)
  let elements = draft.types.length
  const typeCodes = new Set<string>()
  function rules(items: readonly SchemaRuleDraft[], kind: ValueKind, path: string) {
    const used = new Set<string>()
    for (const rule of items) {
      const rulePath = `${path}/${rule.key}`
      const definition = catalog.constraints.find(item => item.code === rule.code)
      if (!definition || !definition.applicableKinds.includes(kind)) add(rulePath, 'Ограничение не применяется к этому типу.')
      if (used.has(rule.code)) add(rulePath, 'Ограничение повторяется.')
      used.add(rule.code)
      if (!definition) continue
      const value = rule.value
      if (definition.argumentKind === 'integer') {
        if (typeof value !== 'string' || !isInt64(value) || compareExactNumbers(value, '0') === -1) add(rulePath, 'Требуется неотрицательное целое число Int64.')
      } else if (definition.argumentKind === 'decimal') {
        if (typeof value !== 'string' || !isSupportedDecimal(value)) add(rulePath, 'Требуется точное десятичное число допустимого диапазона.')
        else if (rule.code === 'multiple_of' && compareExactNumbers(value, '0') !== 1) add(rulePath, 'Кратность должна быть больше нуля.')
      } else if (definition.argumentKind === 'text') {
        if (typeof value !== 'string' || value.length > catalog.limits.maxPatternLength) add(rulePath, `Максимальная длина выражения: ${catalog.limits.maxPatternLength}.`)
      }
    }
    for (const [minimum, maximum] of [['min_length', 'max_length'], ['min_items', 'max_items'], ['minimum', 'maximum']]) {
      const lower = items.find(rule => rule.code === minimum)?.value
      const upper = items.find(rule => rule.code === maximum)?.value
      if (typeof lower === 'string' && typeof upper === 'string' && compareExactNumbers(lower, upper) === 1) add(path, 'Минимум превышает максимум.')
    }
  }
  for (const type of draft.types) {
    const path = `/types/${type.key}`
    code(type.code, `${path}/code`)
    if (typeCodes.has(type.code)) add(`${path}/code`, 'Код типа повторяется.')
    typeCodes.add(type.code)
    if (!catalog.kinds.some(kind => kind.code === type.kind)) add(`${path}/kind`, 'Неизвестный вид типа.')
    elements += type.constraints.length
    rules(type.constraints, type.kind, `${path}/constraints`)
    if (type.kind === 'array' && !types.has(type.itemTypeKey ?? '')) add(`${path}/itemTypeKey`, 'Выберите существующий тип элемента.')
    if (type.kind === 'object') {
      elements += type.properties.length
      if (type.properties.length > catalog.limits.maxPropertiesPerType) add(`${path}/properties`, `Максимум свойств: ${catalog.limits.maxPropertiesPerType}.`)
      const names = new Set<string>()
      for (const property of type.properties) {
        const propertyPath = `${path}/properties/${property.key}`
        code(property.code, `${propertyPath}/code`)
        if (names.has(property.code)) add(`${propertyPath}/code`, 'Код свойства повторяется.')
        names.add(property.code)
        const target = types.get(property.typeKey)
        if (!target) add(`${propertyPath}/typeKey`, 'Выберите существующий тип свойства.')
        elements += property.constraints.length
        if (target) rules(property.constraints, target.kind, `${propertyPath}/constraints`)
      }
    }
    if (isScalar(type.kind) && type.enumeration !== null) {
      elements += type.enumeration.length
      if (!type.enumeration.length) add(`${path}/enumeration`, 'Добавьте значение перечисления.')
      if (type.enumeration.length > catalog.limits.maxEnumerationItems) add(`${path}/enumeration`, `Максимум значений: ${catalog.limits.maxEnumerationItems}.`)
      const validRules = type.constraints.flatMap(rule => {
        const definition = catalog.constraints.find(item => item.code === rule.code && item.applicableKinds.includes(type.kind))
        if (!definition) return []
        if (definition.argumentKind !== 'integer') return [rule]
        if (typeof rule.value !== 'string' || !isInt64(rule.value)) return []
        const parsed = parseExactNumber(rule.value)!
        return [{ ...rule, value: `${parsed.negative ? '-' : ''}${parsed.digits}${'0'.repeat(Number(parsed.power))}` }]
      })
      const schema = scalarSchema(type.kind, validRules, catalog)
      type.enumeration.forEach((value, index) => {
        const literal: ScalarDraft = { typeId: 'scalar', kind: type.kind as ScalarKind, value }
        for (const issue of validateDraft(literal, schema)) add(`${path}/enumeration/${index}`, issue.message)
        if (type.enumeration!.slice(0, index).some(other => scalarEqual(type.kind as ScalarKind, value, other))) add(`${path}/enumeration/${index}`, 'Значение перечисления повторяется.')
      })
    }
  }
  if (elements > catalog.limits.maxElements) add('/types', `Максимум элементов схемы: ${catalog.limits.maxElements}.`)
  return [...issues, ...validateDesigner(draft, catalog.limits.maxCodeLength)]
}
