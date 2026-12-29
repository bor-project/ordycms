import { useEffect, useState } from 'react'
import { slug } from './contracts.ts'
import type { FieldDefinition, FieldTarget } from './contracts.ts'
import { versionedName } from './model.ts'
import { validateValue } from './settings.ts'
import './settings.css'

interface ValueInputProps {
  field: FieldDefinition
  name: string
  value: string
  change: (value: string) => void
  attributes?: { id: string; disabled: boolean; className: string }
}

const flags: [string, string][] = [['Да', 'true'], ['Нет', 'false']]

export function ValueInput({ field, name, value, change, attributes }: ValueInputProps) {
  const { kind, format } = field
  const attrs = {
    ...attributes, name, value, autoComplete: field.autocomplete ?? 'off',
    placeholder: field.placeholder || (kind === 'point' ? '37.62, 55.75' : undefined),
    onChange: (event: React.ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) => change(event.target.value),
  }
  if (kind === 'flag' || kind === 'options') {
    const choices = kind === 'flag' ? flags : field.pairs ?? []
    if (attributes && (field.flagStyle === 'radio' || field.appearance === 'radio')) {
      return <div className="field-checks">
        {choices.map(([label, code], index) => <label key={code} className="content-boolean-control">
          <input type="radio" name={name} id={index ? undefined : attributes.id} disabled={attributes.disabled}
            checked={value === code} onChange={() => change(code)} />{label}
        </label>)}
      </div>
    }
    if (kind === 'flag' && attributes) {
      return <div className="content-boolean-control">
        <input {...attributes} className={undefined} role={field.flagStyle === 'switch' ? 'switch' : undefined}
          type="checkbox" checked={value === 'true'} onChange={event => change(String(event.target.checked))} />
        <span aria-hidden="true">{value === 'true' ? 'Да' : 'Нет'}</span>
      </div>
    }
    return <select {...attrs}>
      <option value="" disabled={!!attributes}>{attributes ? 'Выберите значение' : 'Не задано'}</option>
      {choices.map(([label, code], index) => code && <option key={index} value={code}>{label}</option>)}
    </select>
  }
  if (format === 'long' || ['rich', 'json', 'code'].includes(kind)) {
    const code = kind === 'code' || kind === 'json'
    return <textarea {...attrs} className={[attributes?.className, code && 'font-mono'].filter(Boolean).join(' ')} rows={4} spellCheck={!code}
      wrap={kind === 'code' && !field.wrapLines ? 'off' : 'soft'} />
  }
  if (kind === 'date') {
    const step = format === 'time' || format === 'datetime-local' ? Number(field.interval ?? 15) * 60 : undefined
    return <input {...attrs} type={format} step={step} />
  }
  if (kind === 'number') return <input {...attrs} type="number" step={field.step} />
  return <input {...attrs} type={kind === 'email' ? 'email' : 'text'} />
}

export function PatternResult({ pattern, value }: { pattern: string; value: string }) {
  const [problem, setProblem] = useState<string>()
  useEffect(() => {
    const worker = new Worker(new URL('./pattern.worker.ts', import.meta.url), { type: 'module' })
    const timer = setTimeout(() => {
      worker.terminate()
      setProblem('Проверка заняла слишком много времени. Упростите регулярное выражение.')
    }, 1000)
    worker.onmessage = ({ data }: MessageEvent<string>) => {
      clearTimeout(timer)
      worker.terminate()
      setProblem(data)
    }
    worker.postMessage({ pattern, value })
    return () => {
      clearTimeout(timer)
      worker.terminate()
    }
  }, [pattern, value])
  if (problem === undefined) return null
  return <span className={problem ? 'field-check-error' : ''}>{problem || 'Значение подходит'}</span>
}

export function PreviewOptions({ field, values, update }: {
  field: FieldDefinition
  values: string[]
  update: (values: string[]) => void
}) {
  const choices = field.kind === 'flag' ? flags : field.pairs ?? []
  if (field.appearance === 'select') {
    return <label>{field.name || 'Значение'}
      <select multiple value={values} onChange={event => update(Array.from(event.target.selectedOptions, opt => opt.value))}>
        {choices.map(([label, code], i) => <option key={i} value={code} disabled={!code}>{label}</option>)}
      </select>
    </label>
  }
  return <fieldset className="field-checks">
    <legend>{field.name || 'Значение'}</legend>
    {choices.map(([label, code], i) => <label key={i} className="field-check">
      <input type={field.many ? 'checkbox' : 'radio'} value={code} checked={values.includes(code)} disabled={!code}
        name="option-example" onChange={event => update(!field.many ? [code]
          : event.target.checked ? [...values, code] : values.filter(v => v !== code))} />
      {label}
    </label>)}
  </fieldset>
}

const fileFilters: Record<string, string> = {
  image: 'image/*', video: 'video/*', audio: 'audio/*', document: '.doc,.docx,.odt,.pdf,.txt,.rtf,.xls,.xlsx,.ods,.ppt,.pptx',
}

export function MediaExample({ field }: { field: FieldDefinition }) {
  const [files, setFiles] = useState<File[]>()
  const filters = field.mediaTypes?.flatMap(type => fileFilters[type].split(',')) ?? []
  const unsupported = files?.some(file => !filters.some(filter => filter.startsWith('.')
    ? file.name.toLowerCase().endsWith(filter) : file.type.startsWith(filter.slice(0, -1))))
  const min = Math.max(Number(field.manyMin || 0), field.required ? 1 : 0)
  const max = field.many ? Number(field.manyMax || Infinity) : 1
  const issue = !files ? '' : unsupported ? 'Выберите файл допустимого типа.'
    : files.length < min ? 'Минимальное количество файлов ' + min + '.'
      : files.length > max ? 'Максимальное количество файлов ' + max + '.' : ''
  return <>
    <label>{field.name || 'Файл'}
      <input type="file" multiple={field.many} accept={filters.join(',')}
        onChange={event => setFiles(Array.from(event.target.files ?? []))} />
    </label>
    <output className="field-check-result">
      {issue ? <span className="field-check-error">{issue}</span> : files?.length ? 'Значение подходит' : null}
    </output>
  </>
}

function Example({ field, targets }: { field: FieldDefinition; targets: FieldTarget[] }) {
  const [sample, setSample] = useState<string[]>()
  const values = sample ?? (field.initial ? [field.initial] : [])
  const value = values[0] ?? ''
  const caption = field.name || 'Значение'
  if (field.kind === 'slug') {
    const label = targets.find(t => t.id === field.source)?.name ?? 'Значение'
    const address = field.transliterate ? slug(value).replaceAll('_', '-') : value.trim().toLowerCase().replace(/\s+/g, '-')
    return <label>{label}
      <input type="text" value={value} onChange={event => setSample([event.target.value])} />
      <output>{address}</output>
    </label>
  }

  function control() {
    if (field.kind === 'flag' && field.flagStyle !== 'radio') {
      return <label className="field-check">
        <input type="checkbox" role={field.flagStyle === 'switch' ? 'switch' : undefined}
          checked={value === 'true'} onChange={event => setSample([String(event.target.checked)])} />
        {caption}
      </label>
    }
    if (field.flagStyle === 'radio' || (field.kind === 'options' && (field.many || field.appearance !== 'select'))) {
      return <PreviewOptions field={field} values={values} update={setSample} />
    }
    return <label>{caption}{field.required && ' *'}
      <ValueInput field={field} name="example" value={value} change={next => setSample([next])} />
    </label>
  }

  const issue = values.length ? values.map(item => validateValue(field, item)).find(Boolean) : validateValue(field, '')
  return <>
    {control()}
    <output className="field-check-result">
      {(sample || value) && (issue ? <span className="field-check-error">{issue}</span>
        : value && (field.pattern ? <PatternResult key={JSON.stringify([field.pattern, value])} pattern={field.pattern} value={value} />
          : field.kind === 'json' ? 'Синтаксис JSON верный' : 'Значение подходит'))}
    </output>
  </>
}

export function ValueCheck({ field, targets }: {
  field: FieldDefinition
  targets: FieldTarget[]
  change?: (patch: Partial<FieldDefinition>) => void
}) {
  if (['join', 'computed', 'list'].includes(field.kind)) return null
  if (field.kind === 'relationship') {
    const choices = targets.filter(t => field.targets?.includes(t.id))
    return choices.length > 0 ? <div className="field-stack">
      <h2>Допустимые типы</h2>
      <ul>{choices.map(t => <li key={t.id}>{versionedName(t)}</li>)}</ul>
    </div> : null
  }
  return <div className="field-stack">
    <h2>Проверка значения</h2>
    {field.kind === 'media' ? <MediaExample field={field} />
      : <Example key={field.kind + field.format} field={field} targets={targets} />}
  </div>
}
