import { useQuery } from '@tanstack/react-query'
import { CloseIcon } from '../../../ui/icons.tsx'
import { MediaInput } from '../components/MediaInput.tsx'
import { staticItems } from './api.ts'
import type { FieldDefinition, FieldTarget } from './contracts.ts'
import { atLimit, countIssue } from './model.ts'
import type { TrialItem } from './model.ts'
import { validateValue } from './settings.ts'
import { ValueInput } from './ValueCheck.tsx'

interface Props {
  field: FieldDefinition
  targets: FieldTarget[]
  rows: TrialItem[]
  change: (rows: TrialItem[]) => void
  editing?: boolean
  remaining?: number
}

function StaticChoice({ id, value, change }: { id: string; value: string; change: (id: string) => void }) {
  const items = useQuery(staticItems(id))
  if (items.isError) return <p role="alert">Не удалось загрузить экземпляры. <button type="button" onClick={() => items.refetch()}>Повторить</button></p>
  return <label>Статический экземпляр
    <select value={value} onChange={event => change(event.target.value)}>
      <option value="">{items.isPending ? 'Загрузка…' : items.data.length ? 'Выберите экземпляр' : 'Нет статических экземпляров'}</option>
      {items.data?.map(item => <option key={item.publicId} value={item.publicId}>{item.name || item.publicId}</option>)}
    </select>
  </label>
}

function trialIssue({ rows, field, targets, remaining = Number(field.depth ?? 5) }: Props): string {
  const count = countIssue(field, rows, targets)
  if (count) return count
  for (const [index, row] of rows.entries()) {
    if (row.ref !== undefined) continue
    const child = targets.find(t => t.id === row.id)?.definition
    if (!child) continue
    const problem = child.kind === 'list'
      ? !field.nested || remaining < 2 ? 'Проверьте глубину списка.'
        : trialIssue({ field: child, targets, rows: row.children ?? [], remaining: Math.min(Number(child.depth ?? 5), remaining - 1), change: () => {} })
      : validateValue(child, row.value, true)
    if (problem) return 'Элемент ' + (index + 1) + '. ' + problem
  }
  return ''
}

export function ListCheck(props: Props) {
  const { field, targets, rows, change, editing, remaining = Number(field.depth ?? 5) } = props
  const problem = trialIssue(props)
  const target = (id: string) => targets.find(t => t.id === id)
  function add(id: string) {
    const key = rows.reduce((max, row) => Math.max(max, row.key), 0) + 1
    const definition = target(id)?.definition
    const row: TrialItem = { key, id, value: definition?.initial ?? '' }
    if (definition?.kind === 'list') row.children = []
    change([...rows, row])
  }
  function move(from: number, to: number) {
    change(rows.toSpliced(from, 1).toSpliced(to, 0, rows[from]))
  }
  return <div className="field-stack">
    <div className="field-line">
      <h2>Элементы</h2>
      {!!rows.length && <button className="field-link" type="button" onClick={() => change([])}>Очистить</button>}
    </div>
    <div className="field-actions">
      {field.rules?.map(rule => <button type="button" className="field-button" key={rule.id}
        disabled={atLimit(field, rule, rows) || (target(rule.id)?.definition?.kind === 'list' && (!field.nested || remaining < 2))} onClick={() => add(rule.id)}>+ {target(rule.id)?.name}</button>)}
    </div>
    {rows.map((row, i) => {
      const t = target(row.id)
      const def = t?.definition
      const update = (patch: Partial<TrialItem>) => change(rows.map(item => item === row ? { ...row, ...patch } : item))
      return <div className="field-trial" key={row.key}>
        <div className="field-line">
          <strong>{i + 1}. {t?.name}</strong>
          <div className="field-actions">
            {field.sortable && <>
              <button type="button" className="field-icon" aria-label="Переместить вверх" disabled={!i} onClick={() => move(i, i - 1)}>↑</button>
              <button type="button" className="field-icon" aria-label="Переместить вниз" disabled={i === rows.length - 1} onClick={() => move(i, i + 1)}>↓</button>
            </>}
            <button type="button" className="field-icon" aria-label="Убрать элемент" onClick={() => change(rows.toSpliced(i, 1))}><CloseIcon /></button>
          </div>
        </div>
        {field.staticItems && t && t.level !== 3 && <label className="field-check">
          <input type="checkbox" checked={row.ref !== undefined}
            onChange={e => update({ ref: e.target.checked ? '' : undefined, value: '' })} />Статический элемент
        </label>}
        {row.ref !== undefined ? <StaticChoice id={row.id} value={row.ref} change={ref => update({ ref })} />
          : editing && !def ? <label>Значение<input type="text" value={row.value}
            onChange={event => update({ value: event.target.value })} /></label>
          : def?.kind === 'list' ? remaining > 1 && <ListCheck editing={editing} field={def} targets={targets} rows={row.children ?? []}
            remaining={Math.min(Number(def.depth ?? 5), remaining - 1)} change={children => update({ children })} />
          : def?.kind === 'media' ? <MediaInput field={{ ...def, many: false, manyMin: '', manyMax: '' }}
            values={row.value ? [row.value] : []} change={values => update({ value: values[0] ?? '' })} />
          : def && <label>Значение<ValueInput field={def} name={'sample_' + row.key} value={row.value}
            change={value => update({ value })} /></label>}
      </div>
    })}
    {(problem || !editing) && <p aria-live="polite" className={problem ? 'field-error' : 'field-success'}>
      {problem || 'Список соответствует правилам'}
    </p>}
  </div>
}
