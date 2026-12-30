import type { FieldDefinition, FieldTarget } from './contracts.ts'
import { slug } from './contracts.ts'
import { CloseIcon } from '../../../ui/icons.tsx'
import { versionedName } from './model.ts'
import { acceptsSource } from './settings.ts'
import { ValueInput } from './ValueCheck.tsx'

export { ValueCheck } from './ValueCheck.tsx'

interface SettingsProps {
  field: FieldDefinition
  change: (patch: Partial<FieldDefinition>) => void
  targets: FieldTarget[]
  highlight?: string
}

type Keys<T> = { [K in keyof FieldDefinition]-?: NonNullable<FieldDefinition[K]> extends T ? K : never }[keyof FieldDefinition]
type Choices = [string, string][]

function controls({ field, change, highlight }: SettingsProps) {
  function choose(key: Keys<string>, title: string, choices: Choices, reset?: Partial<FieldDefinition>) {
    return <label data-highlight={!!highlight && field[key] === highlight}>{title}
      <select name={key} value={field[key] ?? ''} onChange={event => change({ ...reset, [key]: event.target.value })}>
        {choices.map(([value, name]) => <option key={value} value={value}>{name}</option>)}
      </select>
    </label>
  }

  function check(key: Keys<boolean>, title: string) {
    return <label className="field-check">
      <input type="checkbox" name={key} checked={field[key] ?? false}
        onChange={event => change({ [key]: event.target.checked })} />
      {title}
    </label>
  }

  function input(key: Keys<string>, title: string, type = 'text', min?: number, max?: number, step?: string) {
    return <label>{title}
      <input name={key} type={type} min={min} max={max} step={step} autoComplete="off"
        value={field[key] ?? ''} onChange={event => change({ [key]: event.target.value })} />
    </label>
  }

  function checks(key: 'mediaTypes' | 'targets', title: string, options: Choices) {
    const current = field[key] ?? []
    return <fieldset className="field-checks">
      <legend>{title}</legend>
      {options.length ? options.map(([value, name]) => <label key={value} className="field-check" data-highlight={value === highlight}>
        <input type="checkbox" name={key} value={value} checked={current.includes(value)}
          disabled={current.length >= 128 && !current.includes(value)}
          onChange={event => change({ [key]: event.target.checked ? [...current, value] : current.filter(v => v !== value) })} />
        {name}
      </label>) : <span>Нет опубликованных типов</span>}
    </fieldset>
  }

  return { choose, check, input, checks }
}

function Multiple(props: SettingsProps) {
  const { field, change } = props
  const { input, check } = controls(props)
  const options = field.kind === 'options'
  return <>
    <label className="field-check">
      <input type="checkbox" name="many" checked={field.many ?? false} onChange={event => change({
        many: event.target.checked, sortable: false,
        ...(options ? { appearance: 'select' } : { manyMin: '', manyMax: '' }),
      })} />
      {options ? 'Несколько вариантов' : 'Несколько значений'}
    </label>
    {field.many && <>
      {!options && <div className="field-pair">
        {input('manyMin', 'Минимум значений', 'number', 0)}
        {input('manyMax', 'Максимум значений', 'number', 1)}
      </div>}
      {check('sortable', 'Изменять порядок')}
    </>}
  </>
}

export function FieldPairs(props: Pick<SettingsProps, 'field' | 'change'>) {
  const { field, change } = props
  const pairs = field.pairs ?? []
  function setPair(index: number, title: string, value: string) {
    const next = pairs.slice()
    next[index] = [title, value]
    const selected = field.initial && field.initial === pairs[index][1]
    change({ pairs: next, initial: selected ? value : field.initial })
  }
  function remove(index: number) {
    change({
      pairs: pairs.filter((_, i) => i !== index),
      initial: field.initial === pairs[index][1] ? '' : field.initial,
    })
  }
  return <div className="field-options">
    <div className="field-option"><span>Подпись</span><span>Значение API</span></div>
    {pairs.map(([title, code], i) => <div key={i} className="field-option">
      <input name="items" aria-label={'Подпись ' + (i + 1)} value={title} onChange={event => {
        const label = event.target.value
        setPair(i, label, !code || code === slug(title) ? slug(label) : code)
      }} />
      <input aria-label={'Значение API ' + (i + 1)} spellCheck={false} value={code}
        onChange={event => setPair(i, title, event.target.value)} />
      <button type="button" className="field-icon" aria-label={'Убрать вариант ' + (i + 1)} onClick={() => remove(i)}><CloseIcon /></button>
    </div>)}
    <button type="button" className="field-button" aria-label="Добавить вариант" disabled={pairs.length >= 128}
      onClick={() => change({ pairs: [...pairs, ['', '']] })}>Добавить</button>
  </div>
}

function Sources(props: SettingsProps) {
  const { field, targets } = props
  const { choose, check, checks, input } = controls(props)
  const reverse = field.kind === 'join'
  const sourceKey = reverse ? 'reverseField' : 'source'
  const sources = targets.filter(t => t.definition && acceptsSource(field, t.definition)
    && (!t.inactive || t.id === field[sourceKey]))
  function source(title: string) {
    const choices: Choices = sources.map(t => [t.id, versionedName(t)])
    return choose(sourceKey, title, [['', sources.length ? 'Выберите поле' : 'Нет подходящих полей'], ...choices])
  }
  if (field.kind === 'slug') return <>
    {source('Поле для генерации адреса')}
    {check('transliterate', 'Транслитерация')}
    {check('allowManual', 'Разрешить ручное изменение')}
  </>
  if (field.kind === 'computed') return <>
    {choose('operation', 'Вычисление', [
      ['length', 'Длина текста'], ['count', 'Количество элементов'], ['sum', 'Сумма значений'],
      ['lower', 'Нижний регистр'], ['upper', 'Верхний регистр'],
    ], { source: '' })}
    {source('Исходное поле')}
  </>
  const selected = new Set(field.targets?.map(id => id.replace(/@\d+/, '')))
  const allowed = targets.filter(t => t.level !== 3 && (field.targets?.includes(t.id)
    || (!t.inactive && !selected.has(t.id.replace(/@\d+/, '')))))
  return <>
    {reverse && source('Поле связи')}
    {checks('targets', reverse ? 'Типы со ссылкой на объект' : 'Допустимые типы', allowed.map(t => [
      t.id, (t.level === 1 ? 'Страница ' : 'Виджет ') + versionedName(t),
    ]))}
    {choose('filter', 'Показывать', [
      ['all', 'Все доступные'], ['static', 'Только статические'], ['current', 'Только с текущего сайта'],
    ])}
    {input('maxDepth', 'Глубина раскрытия в API', 'number', 0, 12)}
    {reverse
      ? choose('sort', 'Сортировка', [['name', 'По названию'], ['newest', 'Сначала новые'], ['oldest', 'Сначала старые']])
      : choose('versionMode', 'Версия объекта', [['active', 'Опубликованная'], ['pinned', 'Закреплённая']])}
  </>
}

export function KindSettings(props: SettingsProps) {
  const { field, change } = props
  const { choose, check, checks, input } = controls(props)
  switch (field.kind) {
    case 'text':
    case 'email': {
      const common: Choices = [['off', 'Отключено'], ['on', 'По выбору браузера']]
      const options: Choices = field.kind === 'email'
        ? [['email', 'Электронная почта']]
        : [['name', 'Имя'], ['organization', 'Организация'], ['tel', 'Телефон'], ['url', 'Адрес сайта']]
      return choose('autocomplete', 'Автозаполнение', [...common, ...options])
    }
    case 'number':
      return <>
        {choose('format', 'Формат числа', [['int', 'Целое'], ['decimal', 'Десятичное']])}
        {input('step', 'Шаг изменения', 'number', field.format === 'int' ? 1 : 0, undefined, field.format === 'int' ? '1' : 'any')}
      </>
    case 'flag':
      return choose('flagStyle', 'Способ ввода', [
        ['switch', 'Переключатель'], ['checkbox', 'Флажок'], ['radio', 'Кнопки «Да» и «Нет»'],
      ])
    case 'date':
      return <>
        {choose('format', 'Формат даты и времени', [
          ['date', 'Дата'], ['time', 'Время'], ['datetime-local', 'Дата и время'], ['month', 'Месяц'],
        ], { min: '', max: '', initial: '' })}
        {(field.format === 'time' || field.format === 'datetime-local') && <>
          {choose('timezone', 'Часовой пояс', [
            ['site', 'Часовой пояс сайта'], ['user', 'Часовой пояс редактора'], ['UTC', 'UTC'], ['select', 'Выбор при вводе'],
          ])}
          {choose('interval', 'Интервал времени', [
            ['1', '1 минута'], ['5', '5 минут'], ['15', '15 минут'], ['30', '30 минут'], ['60', '1 час'],
          ])}
        </>}
      </>
    case 'options':
      return <>
        <FieldPairs {...props} />
        {choose('appearance', 'Вид', [['select', 'Список'], field.many ? ['checks', 'Флажки'] : ['radio', 'Радиокнопки']])}
      </>
    case 'rich':
      return <>
        {choose('headings', 'Заголовки', [
          ['none', 'Без заголовков'], ['h2-h4', 'H2 - H4'], ['h2-h6', 'H2 - H6'], ['h1-h6', 'H1 - H6'],
        ])}
        <div className="field-checks">
          {check('bold', 'Полужирный')}
          {check('italic', 'Курсив')}
          {check('links', 'Ссылки')}
          {check('lists', 'Списки')}
          {check('quotes', 'Цитаты')}
          {check('images', 'Изображения')}
        </div>
      </>
    case 'media':
      return <>
        {checks('mediaTypes', 'Допустимые файлы', [
          ['image', 'Изображения'], ['video', 'Видео'], ['audio', 'Аудио'], ['document', 'Документы'],
        ])}
        {check('displayPreview', 'Предпросмотр')}
      </>
    case 'point':
      return <>
        {choose('coordFormat', 'Координаты', [['decimal', 'Десятичные градусы'], ['dms', 'Градусы, минуты, секунды']])}
        {input('precision', 'Знаков после запятой', 'number', 0, 8)}
      </>
    case 'code':
      return <>
        {choose('language', 'Язык', ['JavaScript', 'TypeScript', 'HTML', 'CSS', 'SQL', 'C#', 'Python', 'Markdown']
          .map(name => [name.toLowerCase(), name]))}
        {check('lineNumbers', 'Номера строк')}
        {check('wrapLines', 'Перенос длинных строк')}
      </>
    case 'json':
      return <label>JSON Schema
        <textarea name="jsonSchema" rows={5} spellCheck={false} value={field.jsonSchema ?? ''}
          placeholder='{"type":"object"}' onChange={event => change({ jsonSchema: event.target.value })} />
      </label>
    case 'list':
      return null
    default:
      return <Sources {...props} />
  }
}

export function TextMode(props: SettingsProps) {
  const { choose } = controls(props)
  return choose('format', 'Режим ввода', [['short', 'Одна строка'], ['long', 'Несколько строк']])
}

export function Settings(props: SettingsProps) {
  return <>
    {props.field.kind === 'text' && <TextMode {...props} />}
    <KindSettings {...props} />
    <ValueSettings {...props} />
  </>
}

export function ValueSettings(props: SettingsProps) {
  const { field, change } = props
  return <>
    {['text', 'number', 'relationship', 'media', 'options'].includes(field.kind) && <Multiple {...props} />}
    {!['join', 'computed', 'slug', 'media', 'relationship', 'list'].includes(field.kind) && <label>Значение по умолчанию
      <ValueInput field={field} name="initial" value={field.initial ?? ''} change={initial => change({ initial })} />
    </label>}
  </>
}

export function Advanced(props: SettingsProps) {
  const { kind, format } = props.field
  const { choose, check, input } = controls(props)
  const text = kind === 'text' || kind === 'email'
  const virtual = kind === 'computed' || kind === 'join'
  const roles: Choices = [['all', 'Все'], ['editor', 'Редакторы и администраторы'], ['admin', 'Администраторы']]
  const suffix = text ? ' символов' : ''
  const type = kind === 'date' ? format : 'number'
  const step = format === 'decimal' ? 'any' : undefined
  return <>
    {(text || kind === 'number' || kind === 'date') && <div className="field-pair">
      {input('min', 'Минимум' + suffix, type, text ? 0 : undefined, undefined, step)}
      {input('max', 'Максимум' + suffix, type, text ? 0 : undefined, undefined, step)}
    </div>}
    {kind === 'text' && input('pattern', 'Регулярное выражение')}
    {!virtual && kind !== 'list' && check('required', 'Обязательное поле')}
    {!virtual && !['list', 'options', 'flag'].includes(kind) && check('unique', 'Уникальное значение')}
    {check('hidden', 'Скрыть из публичного API')}
    <details className="field-details">
      <summary>Отображение</summary>
      <div className="field-stack">
        {!virtual && input('placeholder', 'Подсказка при вводе')}
        {!virtual && check('readOnly', 'Только для чтения')}
        {check('hideEditor', 'Скрыть в редакторе')}
        {check('hideColumn', 'Скрыть в списке')}
        {check('hideFilter', 'Убрать из фильтров')}
      </div>
    </details>
    <details className="field-details">
      <summary>Права доступа</summary>
      <div className="field-stack">
        {choose('readRole', 'Чтение', roles)}
        {!virtual && choose('createRole', 'Заполнение при создании', roles.slice(1))}
        {!virtual && choose('editRole', 'Редактирование', roles.slice(1))}
      </div>
    </details>
    {!virtual && <details className="field-details">
      <summary>Обработка данных</summary>
      <div className="field-stack">
        {check('localized', 'Отдельное значение для каждого языка')}
        {check('indexed', 'Индексировать')}
        {check('disableDuplicate', 'Не копировать значение')}
        {input('validator', 'Код валидатора плагина')}
      </div>
    </details>}
  </>
}
