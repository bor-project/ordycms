import { lazy, Suspense, useId, useState } from 'react'
import type { Blueprint } from '../builder/contracts.ts'
import { CloseIcon } from '../../../ui/icons.tsx'
import { slug } from '../fields/contracts.ts'
import type { FieldDefinition } from '../fields/contracts.ts'
import { ListCheck } from '../fields/ListCheck.tsx'
import type { TrialItem } from '../fields/model.ts'
import { validateValue } from '../fields/settings.ts'
import { useTargets } from '../fields/use-targets.ts'
import { MediaInput } from '../components/MediaInput.tsx'
import { PatternResult, PreviewOptions, ValueInput } from '../fields/ValueCheck.tsx'
import { isSupportedDecimal, parseExactNumber } from '../numeric.ts'
import type { WidgetMember } from './contracts.ts'
import './preview.css'

const WidgetListCheck = lazy(() => import('./WidgetListCheck.tsx'))

interface Props {
  blueprint?: Blueprint
  members: WidgetMember[]
}

function SampleList({ field, rows, change }: {
  field: FieldDefinition
  rows: TrialItem[]
  change: (rows: TrialItem[]) => void
}) {
  const { targets, loading, error, retry } = useTargets([], '', field)
  if (loading) return <p role="status">Загрузка типов…</p>
  if (error) return <p role="alert">Не удалось загрузить список. <button type="button" onClick={retry}>Повторить</button></p>
  return <ListCheck field={field} targets={targets} rows={rows} change={change} />
}

function SampleInput({ field, values, change }: {
  field: FieldDefinition
  values: string[]
  change: (values: string[]) => void
}) {
  const id = useId()
  const caption = field.name + (field.required ? ' *' : '')
  const first = values[0] ?? ''
  if (field.kind === 'media') {
    return <><legend>{caption}</legend><MediaInput field={field} disabled={field.readOnly} values={values} change={change} /></>
  }
  if (field.kind === 'options' && field.many) {
    return <PreviewOptions field={{ ...field, name: caption }} values={values} update={change} />
  }
  if (field.many) {
    return <fieldset className="widget-multiple">
      <legend>{caption}</legend>
      {values.map((value, i) => <div key={i}>
        <label>
          <span className="sr-only">{field.name} {i + 1}</span>
          <ValueInput field={field} name={id + i} value={value} change={next => change(values.toSpliced(i, 1, next))} />
        </label>
        <button type="button" className="field-icon" aria-label={'Удалить значение ' + (i + 1)}
          onClick={() => change(values.toSpliced(i, 1))}><CloseIcon /></button>
      </div>)}
      <button type="button" className="field-button" disabled={values.length >= Number(field.manyMax || Infinity)}
        aria-label={'Добавить значение в ' + field.name} onClick={() => change([...values, ''])}>Добавить</button>
    </fieldset>
  }
  const radio = field.flagStyle === 'radio' || field.appearance === 'radio'
  if (field.kind === 'flag' && !radio) {
    return <div className="widget-flag">
      <label htmlFor={id}>{caption}</label>
      <input id={id} type="checkbox" role={field.flagStyle === 'switch' && first ? 'switch' : undefined}
        ref={input => { if (input) input.indeterminate = !first }}
        checked={first === 'true'} onChange={event => change([String(event.target.checked)])} />
      {first ? <span>{first === 'true' ? 'Да' : 'Нет'}</span>
        : <button type="button" className="field-link" onClick={() => change(['false'])}>Выбрать «Нет»</button>}
    </div>
  }
  const control = <ValueInput field={field} name={id} attributes={{ id, disabled: !!field.readOnly, className: '' }}
    value={first} change={value => change([value])} />
  return radio ? <fieldset className="field-checks"><legend>{caption}</legend>{control}</fieldset>
    : <div className="widget-input"><label htmlFor={id}>{caption}</label>{control}</div>
}

function sampleIssue(field: FieldDefinition, values: string[]): string {
  if (!values.length) return field.required ? 'Заполните поле.' : ''
  if (field.many && values.length < Number(field.manyMin)) return 'Добавьте ещё ' + (Number(field.manyMin) - values.length) + '.'
  if (field.many && values.length > Number(field.manyMax || Infinity)) return 'Выберите не более ' + field.manyMax + '.'
  return values.map(value => validateValue(field, value)).find(Boolean) ?? ''
}

function sum(values: string[]) {
  let total = 0n
  for (const value of values) {
    if (!isSupportedDecimal(value)) return ''
    const number = parseExactNumber(value)!
    const amount = BigInt(number.digits) * 10n ** (number.power + 28n)
    total += number.negative ? -amount : amount
  }
  const digits = (total < 0n ? -total : total).toString().padStart(29, '0')
  return ((total < 0n ? '-' : '') + digits.slice(0, -28) + '.' + digits.slice(-28)).replace(/\.?0+$/, '')
}

function generatedValue(field: FieldDefinition, values: string[], rows?: TrialItem[]) {
  const first = values[0] ?? ''
  if (field.kind === 'slug') return field.transliterate ? slug(first).replaceAll('_', '-') : first.trim().toLowerCase().replace(/\s+/g, '-')
  switch (field.operation) {
    case 'lower': return first.toLowerCase()
    case 'upper': return first.toUpperCase()
    case 'count': return String(rows?.length ?? values.length)
    case 'sum': return sum(values)
    default: return String([...first].length)
  }
}

function Samples({ members }: Props) {
  const [inputs, setInputs] = useState(new Map<string, string[]>())
  const [lists, setLists] = useState(new Map<string, TrialItem[]>())
  const values = new Map<string, string[]>()
  for (const { definition: field } of members) {
    const initial = field.initial || (field.kind === 'flag' && field.required ? 'false' : '')
    values.set(field.code, inputs.get(field.code) ?? (initial ? [initial] : []))
  }
  const visible = members.filter(({ definition }) => !definition.hideEditor)
  if (!visible.length) return <p>Нет видимых полей</p>

  const sources = new Map(members.map(item => [item.publicId + '@' + item.version, item.definition.code]))
  for (const { definition: field } of members) {
    if (field.kind !== 'slug' || (field.allowManual && inputs.has(field.code))) continue
    const source = sources.get(field.source ?? '')
    if (source) values.set(field.code, [generatedValue(field, values.get(source) ?? [])])
  }

  return <div className="field-stack widget-samples">
    {visible.map(({ definition: field }) => {
      const { code, kind, required } = field
      const caption = field.name + (required ? ' *' : '')
      if (kind === 'list') return <fieldset className="widget-list" key={code} disabled={field.readOnly}>
        <legend>{caption}</legend>
        <SampleList field={field} rows={lists.get(code) ?? []} change={rows => setLists(new Map(lists).set(code, rows))} />
      </fieldset>

      const sample = values.get(code)!
      if (kind === 'computed' || kind === 'join' || (kind === 'slug' && !field.allowManual)) {
        const source = sources.get(field.source ?? '')
        const value = kind === 'computed' && source
          ? generatedValue(field, values.get(source) ?? [], lists.get(source))
          : sample[0] ?? ''
        return <label key={code}>{caption}<input readOnly value={value} placeholder="Нет значения" /></label>
      }

      const issue = sampleIssue(field, sample)
      return <fieldset key={code} disabled={field.readOnly} className="widget-input">
        <SampleInput field={field} values={sample} change={next => setInputs(new Map(inputs).set(code, next))} />
        {issue ? <p className="field-error" aria-live="polite">{issue}</p>
          : field.pattern && sample.map((value, i) => value && <PatternResult key={JSON.stringify([field.pattern, value, i])}
            pattern={field.pattern!} value={value} />)}
      </fieldset>
    })}
  </div>
}

export function WidgetPreview({ members, blueprint }: Props) {
  const [revision, setRevision] = useState(0)
  const lists = blueprint?.kind === 'widget' ? blueprint.regions ?? [] : []
  if (!members.length && !lists.length) return <p>В виджете пока нет полей.</p>
  const key = members.map(item => item.publicId + '@' + item.version).join('/') + ':' + revision
  return <div className="field-stack" key={key}>
    {!!members.length && <Samples members={members} />}
    {lists.map(region => <Suspense key={region.code} fallback={<p role="status">Загрузка…</p>}>
      <WidgetListCheck region={region} />
    </Suspense>)}
    <button type="button" className="field-button" onClick={() => setRevision(revision + 1)}>Очистить пробные значения</button>
  </div>
}
