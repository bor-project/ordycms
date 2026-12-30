import type {
  ContentReplacement, ContentValueDto, ContentValueInput, ConstraintDto, DraftIssue,
  DraftNode, Id, LiteralDto, ModelSchemaDto, ObjectDraft, ScalarKind, ScalarValue, StaticInstanceDto, TypeSchemaDto,
} from './contracts.ts'
import type { FieldDefinition } from './fields/contracts.ts'
import { blueprintIndex, regionsOf } from './builder/structure.ts'
import { validateRegions } from './builder/validate-regions.ts'
import { sitePropertyIssue } from './components/site-metadata.ts'
import { validateValue } from './fields/settings.ts'
import { hasWidgetValue, pageSlotAt, pageSlots, sitePageAt, widgetFieldStates } from './widgets/runtime.ts'
import { compareExactNumbers, isExactMultiple, isInt64, isSupportedDecimal } from './numeric.ts'

const maxDepth = 64
const maxNodes = 5_000

function schemaTypes(schema: ModelSchemaDto): Map<Id, TypeSchemaDto> {
  return new Map(schema.types.map(type => [type.id, type]))
}

function findType(types: ReadonlyMap<Id, TypeSchemaDto>, id: Id): TypeSchemaDto {
  const type = types.get(id)
  if (!type) throw new Error('Тип значения отсутствует в выбранной схеме.')
  return type
}

function depthGuard(depth: number) {
  if (depth > maxDepth) throw new Error('Превышена допустимая глубина объекта.')
}

export function createDraft(schema: ModelSchemaDto, typeId: Id, depth = 0, field?: FieldDefinition): DraftNode {
  const types = schemaTypes(schema)
  const index = blueprintIndex(schema)
  let count = 0
  function build(id: Id, level: number, definition?: FieldDefinition): DraftNode {
    depthGuard(level)
    if (++count > maxNodes) throw new Error('Объект превышает допустимый размер редактора.')
    const type = findType(types, id)
    if (type.kind === 'object') {
      const entries = type.properties.filter(property => property.isRequired || property.field?.initial)
        .map(property => [property.code, build(property.typeDefinitionId, level + 1, property.field)] as const)
      const properties: Record<string, DraftNode> = Object.fromEntries(entries)
      const blueprint = index.get(type.code)
      const layout = properties.skeleton
      if (blueprint && layout?.kind === 'array') {
        const itemType = findType(types, layout.typeId).itemTypeId!
        properties.skeleton = { ...layout, items: regionsOf(blueprint).map(region => {
          const row = build(itemType, level + 2)
          if (row.kind !== 'object' || row.properties.key?.kind !== 'text' || row.properties.width?.kind !== 'integer') {
            throw new Error('В схеме отсутствует описание разметки.')
          }
          return { ...row, properties: {
            key: { ...row.properties.key, value: region.code }, width: { ...row.properties.width, value: String(region.width) },
          } }
        }) }
      }
      return { typeId: id, kind: 'object', properties }
    }
    if (type.kind === 'array') {
      const items = definition?.many && definition.initial && type.itemTypeId
        ? [build(type.itemTypeId, level + 1, definition)] : []
      return { typeId: id, kind: 'array', items }
    }
    const fallback = type.enumeration?.[0]?.value ?? (type.kind === 'boolean' ? false : type.kind === 'integer' || type.kind === 'decimal' ? '0' : '')
    const initial = definition?.initial ? type.kind === 'boolean' ? definition.initial === 'true' : definition.initial : fallback
    return { typeId: id, kind: type.kind, value: initial }
  }
  return build(typeId, depth, field)
}

export function draftFromGraph(rootId: Id, values: ReadonlyMap<Id, ContentValueDto>, schema: ModelSchemaDto): DraftNode {
  const types = schemaTypes(schema)
  inspectGraph(rootId, values, types)
  const cache = new Map<Id, DraftNode>()
  const active = new Set<Id>()
  function build(id: Id, depth: number): DraftNode {
    depthGuard(depth)
    if (active.has(id)) throw new Error('Обнаружена циклическая ссылка в объекте.')
    const cached = cache.get(id)
    if (cached) return cached
    if (cache.size + active.size >= maxNodes) throw new Error('Объект превышает допустимый размер редактора.')
    const value = values.get(id)
    if (!value) throw new Error('Не найдена часть значений объекта.')
    const type = findType(types, value.typeDefinitionId)
    active.add(id)
    const base = { typeId: type.id, sourceId: value.id }
    const result = makeNode()
    active.delete(id)
    cache.set(id, result)
    return result

    function makeNode(): DraftNode {
      if (value!.instancePublicId || value!.instance) {
        const publicId = value!.instancePublicId
        const published = value!.instance ?? null
        if (!publicId || (published && published.publicId !== publicId) || type.kind !== 'object'
          || value!.properties.length || value!.items.length || value!.literal) {
          throw new Error('Ссылка на статический экземпляр повреждена. Откройте другую версию объекта.')
        }
        return { ...base, kind: 'object', properties: {}, instanceRef: { publicId, published } }
      }
      if (type.kind === 'object') {
        const properties = value!.properties.map(member => {
          const property = type.properties.find(definition => definition.id === member.propertyDefinitionId && definition.code === member.code)
          if (!property) throw new Error('Свойство объекта отсутствует в выбранной схеме.')
          const child = build(member.valueId, depth + 1)
          if (child.typeId !== property.typeDefinitionId) throw new Error('Тип свойства не соответствует схеме.')
          return [member.code, child] as const
        })
        return { ...base, kind: 'object', properties: Object.fromEntries(properties) }
      }
      if (type.kind === 'array') {
        const items = [...value!.items].sort((a, b) => a.position - b.position).map((item, index) => {
          if (item.position !== index) throw new Error('Нарушен порядок элементов массива.')
          const child = build(item.valueId, depth + 1)
          if (child.typeId !== type.itemTypeId) throw new Error('Тип элемента массива не соответствует схеме.')
          return child
        })
        return { ...base, kind: 'array', items }
      }
      if (!value!.literal || value!.literal.kind !== type.kind) throw new Error('Не найдено значение примитива.')
      return { ...base, kind: type.kind, value: value!.literal.value }
    }
  }
  return build(rootId, 0)
}

function inspectGraph(rootId: Id, values: ReadonlyMap<Id, ContentValueDto>, types: ReadonlyMap<Id, TypeSchemaDto>) {
  const memo = new Map<Id, { occurrences: number; height: number }>()
  const active = new Set<Id>()
  function inspect(id: Id, depth: number): { occurrences: number; height: number } {
    depthGuard(depth)
    if (active.has(id)) throw new Error('Обнаружена циклическая ссылка в объекте.')
    const cached = memo.get(id)
    if (cached) {
      depthGuard(depth + cached.height)
      return cached
    }
    if (memo.size + active.size >= maxNodes) throw new Error('Объект превышает допустимый размер редактора.')
    const value = values.get(id)
    if (!value) throw new Error('Не найдена часть значений объекта.')
    const type = findType(types, value.typeDefinitionId)
    const children = type.kind === 'object' ? value.properties.map(member => member.valueId)
      : type.kind === 'array' ? value.items.map(item => item.valueId) : []
    active.add(id)
    let occurrences = 1
    let height = 0
    for (const child of children) {
      const branch = inspect(child, depth + 1)
      occurrences = Math.min(maxNodes + 1, occurrences + branch.occurrences)
      height = Math.max(height, branch.height + 1)
    }
    active.delete(id)
    if (occurrences > maxNodes) throw new Error('Объект превышает допустимый размер редактора.')
    depthGuard(depth + height)
    const result = { occurrences, height }
    memo.set(id, result)
    return result
  }
  inspect(rootId, 0)
}

export function withDraftChanges<T extends DraftNode>(previous: T, next: T): T {
  return { ...next, sourceId: previous.sourceId, origin: previous.origin ?? previous }
}

export function linkInstance(node: ObjectDraft, published: StaticInstanceDto): ObjectDraft {
  const local = node.instanceRef ? node.instanceRef.local : node
  return withDraftChanges(node, {
    typeId: node.typeId, kind: 'object', properties: {},
    instanceRef: { publicId: published.publicId, published, local },
  })
}

export function unlinkInstance(node: ObjectDraft, schema: ModelSchemaDto, depth: number): DraftNode {
  if (!node.instanceRef) return node
  return node.instanceRef.local ?? withDraftChanges(node, createDraft(schema, node.typeId, depth))
}

function timestampKey(value: string): bigint | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.(\d{1,7}))?(Z|[+-]\d{2}:\d{2})$/.exec(value)
  if (!match || (match[7]?.length === 7 && match[7][6] !== '0')) return null
  const year = parseInt(match[1], 10)
  const month = parseInt(match[2], 10)
  const day = parseInt(match[3], 10)
  const hour = parseInt(match[4], 10)
  const minute = parseInt(match[5], 10)
  const second = parseInt(match[6], 10)
  const leap = year % 4 === 0 && (year % 100 !== 0 || year % 400 === 0)
  const days = [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31]
  if (year < 1 || month < 1 || month > 12 || day < 1 || day > days[month - 1]
    || hour > 23 || minute > 59 || second > 59) return null
  if (match[8] !== 'Z') {
    const offsetHour = parseInt(match[8].slice(1, 3), 10)
    const offsetMinute = parseInt(match[8].slice(4, 6), 10)
    if (offsetHour > 14 || offsetMinute > 59 || (offsetHour === 14 && offsetMinute !== 0)) return null
  }
  const milliseconds = Date.parse(value)
  if (!Number.isFinite(milliseconds)) return null
  const subMillisecond = (match[7] ?? '').padEnd(6, '0').slice(3, 6)
  const key = BigInt(milliseconds) * 1_000n + BigInt(subMillisecond || '0')
  if (key <= -62135596800000000n || key > 253402300799999999n) return null
  return key
}

function scalarEqual(kind: ScalarKind, a: ScalarValue, b: ScalarValue): boolean {
  if (typeof a !== typeof b) return false
  if (a === b) return true
  if (typeof a !== 'string' || typeof b !== 'string') return false
  if (kind === 'integer' || kind === 'decimal') return compareExactNumbers(a, b) === 0
  if (kind === 'timestamp') {
    const left = timestampKey(a)
    const right = timestampKey(b)
    return left !== null && right !== null && left === right
  }
  if (kind === 'uuid') return a.toLowerCase() === b.toLowerCase()
  if (kind === 'binary') {
    try { return atob(a) === atob(b) } catch { return false }
  }
  return false
}

export function draftEquals(a: DraftNode, b: DraftNode): boolean {
  if (a === b) return true
  if (a.typeId !== b.typeId || a.kind !== b.kind) return false
  if (a.kind === 'object' && b.kind === 'object') {
    if (!!a.makeStatic !== !!b.makeStatic) return false
    if (a.instanceRef || b.instanceRef) return a.instanceRef?.publicId === b.instanceRef?.publicId
    const keys = Object.keys(a.properties)
    return keys.length === Object.keys(b.properties).length
      && keys.every(key => Object.hasOwn(b.properties, key) && draftEquals(a.properties[key], b.properties[key]))
  }
  if (a.kind === 'array' && b.kind === 'array') return a.items.length === b.items.length && a.items.every((child, index) => draftEquals(child, b.items[index]))
  if (a.kind !== 'object' && a.kind !== 'array' && b.kind !== 'object' && b.kind !== 'array') return scalarEqual(a.kind, a.value, b.value)
  return false
}

function canReuse(node: DraftNode): boolean {
  return node.sourceId !== undefined && (node.origin === undefined || draftEquals(node, node.origin))
}

export function toValueInput(draft: DraftNode): ContentValueInput {
  return serialize(draft, true)
}

function serialize(draft: DraftNode, reuse: boolean): ContentValueInput {
  if (draft.kind === 'object' && draft.makeStatic) reuse = false
  if (reuse && canReuse(draft)) return { reuseValueId: draft.sourceId }
  if (draft.kind === 'object') {
    if (draft.instanceRef) return { instancePublicId: draft.instanceRef.publicId }
    const properties = Object.fromEntries(Object.entries(draft.properties)
      .map(([key, value]) => [key, serialize(value, reuse)]))
    return draft.makeStatic ? { properties, makeStatic: true } : { properties }
  }
  if (draft.kind === 'array') return { items: draft.items.map(item => serialize(item, reuse)) }
  return { value: draft.value }
}

function pointer(path: readonly string[]): string {
  return path.map(token => `/${token.replaceAll('~', '~0').replaceAll('/', '~1')}`).join('')
}

export function getReplacements(original: DraftNode, draft: DraftNode): ContentReplacement[] {
  const replacements: ContentReplacement[] = []
  function compare(before: DraftNode, after: DraftNode, path: string[]) {
    if (draftEquals(before, after)) return
    if (after.kind === 'object' && after.makeStatic) {
      replacements.push({ path: pointer(path), value: toValueInput(after) })
      return
    }
    if (before.typeId === after.typeId && before.kind === 'object' && after.kind === 'object' && !before.instanceRef && !after.instanceRef) {
      const beforeKeys = Object.keys(before.properties)
      const afterKeys = Object.keys(after.properties)
      if (beforeKeys.length === afterKeys.length && beforeKeys.every(key => Object.hasOwn(after.properties, key))) {
        for (const key of beforeKeys) compare(before.properties[key], after.properties[key], [...path, key])
        return
      }
    }
    if (before.typeId === after.typeId && before.kind === 'array' && after.kind === 'array'
      && before.items.length === after.items.length) {
      const reordered = before.items.some((item, index) => item.sourceId !== after.items[index].sourceId
        && item.sourceId !== undefined && after.items.some(candidate => candidate.sourceId === item.sourceId))
      if (!reordered) {
        before.items.forEach((item, index) => compare(item, after.items[index], [...path, index.toString()]))
        return
      }
    }
    replacements.push({ path: pointer(path), value: toValueInput(withDraftChanges(before, after)) })
  }
  compare(original, draft, [])
  return replacements
}

function literalEqual(kind: ScalarKind, value: ScalarValue, literal: LiteralDto): boolean {
  return literal.kind === kind && scalarEqual(kind, value, literal.value)
}

export function validateDraft(draft: DraftNode, schema: ModelSchemaDto): DraftIssue[] {
  const types = schemaTypes(schema)
  const index = blueprintIndex(schema)
  const issues: DraftIssue[] = []
  let visited = 0
  function add(path: string[], message: string) { issues.push({ path: pointer(path), message }) }
  function constraints(node: DraftNode, rules: ConstraintDto[], path: string[]) {
    for (const rule of rules) {
      const argument = rule.argument.value
      if ((rule.code === 'min_length' || rule.code === 'max_length') && node.kind === 'text' && typeof node.value === 'string') {
        const length = BigInt(Array.from(node.value).length)
        const bound = typeof argument === 'string' ? BigInt(argument) : null
        if (bound !== null && (rule.code === 'min_length' ? length < bound : length > bound)) add(path, rule.code === 'min_length' ? `Минимум символов: ${argument}.` : `Максимум символов: ${argument}.`)
      }
      if ((rule.code === 'min_items' || rule.code === 'max_items') && node.kind === 'array') {
        const bound = typeof argument === 'string' ? BigInt(argument) : null
        const count = BigInt(node.items.length)
        if (bound !== null && (rule.code === 'min_items' ? count < bound : count > bound)) add(path, rule.code === 'min_items' ? `Минимум элементов: ${argument}.` : `Максимум элементов: ${argument}.`)
      }
      if ((node.kind === 'integer' || node.kind === 'decimal') && typeof node.value === 'string' && typeof argument === 'string') {
        const comparison = compareExactNumbers(node.value, argument)
        if (rule.code === 'minimum' && comparison === -1) add(path, `Минимальное значение: ${argument}.`)
        if (rule.code === 'maximum' && comparison === 1) add(path, `Максимальное значение: ${argument}.`)
        if (rule.code === 'multiple_of' && comparison !== null && !isExactMultiple(node.value, argument)) add(path, `Значение должно быть кратно ${argument}.`)
      }
    }
  }
  function visit(node: DraftNode, expectedType: Id, path: string[], depth: number, field?: FieldDefinition, recheck = false) {
    if (depth > maxDepth || ++visited > maxNodes) { add(path, 'Превышен допустимый размер объекта.'); return }
    const type = types.get(expectedType)
    if (!type || node.typeId !== expectedType || node.kind !== type.kind) { add(path, 'Тип значения не соответствует схеме.'); return }
    if (node.kind === 'object' && node.instanceRef) {
      if (!index.has(type.code) && !pageSlotAt(schema, type, path) && !sitePageAt(schema, type, path)) {
        add(path, 'Для этого поля нельзя выбрать статический экземпляр.')
      } else if (!node.instanceRef.published?.isPublished) {
        add(path, 'Экземпляр не опубликован. Выберите другой или отвяжите его.')
      }
      return
    }
    const blueprint = index.get(type.code)
    if (blueprint && node.kind === 'object') validateRegions(blueprint, node, path, add)
    const containsSlots = !!blueprint || (depth === 0 && schema.designer?.site) || pageSlots(schema, type, path)
    if (!recheck && !containsSlots && canReuse(node)) return
    if (node.kind === 'object') {
      const states = widgetFieldStates(schema, type, node, path)
      const definitions = new Map(type.properties.map(property => [property.code, property]))
      for (const property of type.properties) {
        if (Object.hasOwn(node.properties, property.code)) continue
        const state = states?.get(property.code)
        if (state?.required) add([...path, property.code], 'Добавьте обязательное поле.')
        else if (!state && property.isRequired) add([...path, property.code], 'Обязательное свойство отсутствует.')
      }
      for (const [code, child] of Object.entries(node.properties)) {
        const property = definitions.get(code)
        if (!property) { add([...path, code], 'Свойство отсутствует в схеме.'); continue }
        if (depth === 0 && (schema.designer?.site?.code === type.code || blueprint?.kind === 'site') && child.kind === 'text') {
          const message = sitePropertyIssue(code, String(child.value))
          if (message) {
            add([code], message)
            continue
          }
        }
        const state = states?.get(code)
        const blank = state?.required && !hasWidgetValue(child)
        if (blank) add([...path, code], child.kind === 'array' ? 'Добавьте хотя бы один элемент.' : 'Заполните поле.')
        const binding = state?.visible === false || blank ? undefined : property.field
        visit(child, property.typeDefinitionId, [...path, code], depth + 1, binding, state?.visible)
        constraints(child, property.constraints, [...path, code])
      }
    } else if (node.kind === 'array') {
      if (field?.kind === 'media' && field.required && !node.items.length) add(path, 'Выберите хотя бы один файл.')
      if (type.itemTypeId === null) add(path, 'Тип элемента массива отсутствует.')
      else node.items.forEach((child, index) => visit(child, type.itemTypeId!, [...path, index.toString()], depth + 1, field?.many ? field : undefined, recheck && field?.many))
    } else {
      const value = node.value
      if (field && (field.required && !String(value).trim() || ['date', 'point', 'email', 'json'].includes(field.kind))) {
        const problem = validateValue(field, String(value))
        if (problem) add(path, problem)
      }
      if (node.kind === 'boolean') {
        if (typeof value !== 'boolean') add(path, 'Требуется логическое значение.')
      } else if (typeof value !== 'string') add(path, 'Требуется строковое значение.')
      else if (node.kind === 'text' && value.length > 1_048_576) add(path, 'Превышена допустимая длина текста.')
      else if (node.kind === 'integer' && !isInt64(value)) add(path, 'Требуется целое число Int64 без потери точности.')
      else if (node.kind === 'decimal' && !isSupportedDecimal(value)) add(path, 'Требуется точное десятичное число допустимого диапазона.')
      else if (node.kind === 'uuid' && !/^[\da-f]{8}-[\da-f]{4}-[\da-f]{4}-[\da-f]{4}-[\da-f]{12}$/i.test(value)) add(path, 'Некорректный UUID.')
      else if (node.kind === 'timestamp' && timestampKey(value) === null) add(path, 'Требуется дата ISO 8601 с часовым поясом и точностью до микросекунды.')
      else if (node.kind === 'binary') {
        if (!/^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?$/.test(value)) add(path, 'Некорректное значение Base64.')
        else if ((value.length / 4 * 3 - (value.endsWith('==') ? 2 : value.endsWith('=') ? 1 : 0)) > 1_048_576) add(path, 'Размер файла превышает 1 МиБ.')
      }
      if (type.enumeration && !type.enumeration.some(option => literalEqual(node.kind, value, option))) add(path, 'Выберите значение из перечисления.')
    }
    constraints(node, type.constraints, path)
  }
  visit(draft, draft.typeId, [], 0)
  return issues
}
